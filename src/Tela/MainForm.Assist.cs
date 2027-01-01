// ============================================================
//  NOAH PLAY - menu rapido: barra de troca de jogos (Start + Y)
//  Janela com transparencia propria por cima do jogo aberto.
//  Fundo, textos fixos e cartoes ficam prontos em memoria; cada
//  quadro so cola as pecas no lugar. Parada, a barra nao gasta nada.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        class AssistForm : Form
        {
            const int Slots = 6;               // cartoes inteiros na tela (grandes, para ler da TV)
            const float TileU = 0.9f;          // letras e selos do cartao, em relacao a biblioteca
            const float Zoom = 1.16f;          // tamanho do cartao selecionado
            const float PanelW = 1380f, PanelH = 336f, Shadow = 26f, Side = 30f, Gap = 14f;
            const float CardsY = 122f, TrackY = 210f, TitleY = 222f, HintsY = 290f;
            const float OpenSeconds = 0.24f, CloseSeconds = 0.13f, TitleSeconds = 0.18f;
            const float Speed = 15f;           // rapidez da selecao e da rolagem
            const int MaxCards = 80;           // cartoes prontos guardados ao mesmo tempo

            readonly MainForm owner;
            readonly List<Game> games;
            readonly float scale;
            readonly RectangleF panel;
            readonly Bitmap headerMark;
            int index;

            // ---------- movimento ----------
            readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
            readonly Stopwatch clock = Stopwatch.StartNew();
            double lastTick, openedAt = -1, closingAt = -1, titleAt = -10, lastNav = -10;
            float scroll, scrollTarget, bump, closingFrom = 1f, opacity;
            readonly float[] emphasis;         // 0 = cartao normal, 1 = selecionado

            // ---------- pecas prontas ----------
            class Card { public Bitmap Rest, Focus; public Image Banner, Icon; }
            readonly Dictionary<int, Card> ready = new Dictionary<int, Card>();
            readonly List<KeyValuePair<int, RectangleF>> hits = new List<KeyValuePair<int, RectangleF>>();
            Canvas canvas, backdrop;
            Bitmap leftFade, rightFade;
            string drawnNote;
            bool drawnPad;

            public AssistForm(MainForm main)
            {
                owner = main;
                games = main.allGames.FindAll(delegate(Game g)
                {
                    // a barra e usada com o controle: jogo de mouse e teclado fica de fora
                    return !main.IsMouseOnly(g) && (main.launching == null ||
                        (g != main.launching && g.Id != main.launching.Id));
                });
                emphasis = new float[games.Count];
                if (games.Count > 0) emphasis[0] = 1f;

                Rectangle screen = Screen.FromHandle(main.gameWindow != IntPtr.Zero ? main.gameWindow : main.Handle).Bounds;
                scale = Math.Max(0.45f, Math.Min(screen.Width / 1500f, screen.Height / 900f));
                headerMark = owner.CreateSmallLogo(Math.Max(16, (int)Math.Ceiling(56 * scale)), Math.Max(12, (int)Math.Ceiling(36 * scale)));
                int margin = (int)Math.Ceiling(Shadow * scale);
                panel = new RectangleF(margin, margin, (int)(PanelW * scale), (int)(PanelH * scale));

                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                TopMost = true;
                KeyPreview = true;
                BackColor = Color.FromArgb(13, 20, 34);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
                Size = new Size((int)panel.Width + margin * 2, (int)panel.Height + margin * 2);
                Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Bottom - Height + margin - (int)(18 * scale));

                motion.Interval = ActiveInterval;
                motion.Tick += delegate { Tick(); };
                FormClosed += delegate { ReleaseAll(); };
            }

            // ================= janela com transparencia =================

            [StructLayout(LayoutKind.Sequential)] struct PointI { public int X, Y; }
            [StructLayout(LayoutKind.Sequential)] struct SizeI { public int W, H; }
            [DllImport("user32.dll", SetLastError = true)]
            static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screenDc, ref PointI pos, ref SizeI size, IntPtr src, ref PointI srcPos, int key, ref int blend, int flags);

            bool layered = true;

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    if (layered) cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                    return cp;
                }
            }

            void Present(float drop)
            {
                if (layered)
                {
                    var pos = new PointI { X = Left, Y = Top + (int)Math.Round(drop) };
                    var size = new SizeI { W = canvas.Width, H = canvas.Height };
                    var from = new PointI();
                    int blend = ((int)Math.Round(255f * Clamp01(opacity)) << 16) | 0x01000000; // AC_SRC_ALPHA
                    if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, canvas.Dc, ref from, 0, ref blend, 2 /* ULW_ALPHA */)) return;
                    // este Windows nao aceitou: segue como janela comum, com os cantos recortados
                    Log.WriteLine("menu rapido: sem transparencia (erro " + Marshal.GetLastWin32Error() + ")");
                    layered = false;
                    UpdateStyles();
                    using (var path = Round(panel, 22f * scale)) Region = new Region(path);
                }
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (!layered && canvas != null) e.Graphics.DrawImageUnscaled(canvas.Bmp, 0, 0);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                Wake();
            }

            // desaparece aos poucos; o foco ja pode ir para o jogo enquanto isso
            public void FadeAndClose()
            {
                if (closingAt >= 0) return;
                if (!layered || openedAt < 0) { Close(); Dispose(); return; }
                closingFrom = opacity;
                closingAt = clock.Elapsed.TotalSeconds;
                Wake();
            }

            // algo mudou (selecao, aviso...): volta a desenhar ate tudo parar no lugar
            public void Wake()
            {
                if (motion.Enabled || IsDisposed) return;
                lastTick = clock.Elapsed.TotalSeconds;
                motion.Start();
                if (openedAt < 0 && closingAt < 0) Tick(); // primeiro quadro na hora
            }

            void Tick()
            {
                double now = clock.Elapsed.TotalSeconds;
                if (closingAt >= 0)
                {
                    float t = Clamp01((float)(now - closingAt) / CloseSeconds);
                    if (t >= 1f) { Close(); Dispose(); return; }
                    opacity = closingFrom * (1f - t);
                    Present(12f * scale * t * t);
                    return;
                }

                // tempo real entre quadros: a velocidade e a mesma em qualquer computador
                float dt = Math.Min(0.05f, (float)(now - lastTick));
                lastTick = now;
                float step = 1f - (float)Math.Exp(-dt * Speed);
                // segurando o direcional, a rolagem acelera para o selecionado nao sair da tela
                float hurry = 1f + 0.8f * Math.Max(0f, Math.Abs(scrollTarget - scroll) - 0.4f);
                bool moving = Approach(ref scroll, scrollTarget, 1f - (float)Math.Exp(-dt * Speed * hurry));
                for (int i = 0; i < emphasis.Length; i++)
                    moving |= Approach(ref emphasis[i], i == index ? 1f : 0f, step);
                moving |= Approach(ref bump, 0f, step);
                moving |= now - titleAt < TitleSeconds;

                if (openedAt < 0)
                {
                    PrepareVisible();
                    now = openedAt = lastTick = clock.Elapsed.TotalSeconds;
                }
                float open = (float)(now - openedAt);
                moving |= open < OpenSeconds * 2f;
                opacity = EaseOut(open / (OpenSeconds * 0.7f));

                Render(now, open);
                Present(26f * scale * (1f - EaseOut(open / OpenSeconds)));
                // depois que tudo parou, deixa prontos os cartoes vizinhos, um por vez
                if (!moving && !WarmNext()) motion.Stop();
            }

            static bool Approach(ref float value, float target, float step)
            {
                float d = target - value;
                if (Math.Abs(d) < 0.002f) { value = target; return false; }
                value += d * step;
                return true;
            }

            static float EaseOut(float t)
            {
                t = 1f - Clamp01(t);
                return 1f - t * t * t;
            }

            // ================= escolha =================

            void SelectGame()
            {
                if (games.Count == 0) return;
                Game next = games[index];
                if (owner.launching == null) { owner.CloseAssist(); owner.StartGame(next); return; }
                owner.pendingGame = next;
                owner.ChooseOtherGame();
            }

            public void Navigate(Pad.Btn b)
            {
                if (b == Pad.Btn.B || b == Pad.Btn.Back || b == Pad.Btn.Assistant) { owner.ReturnToCurrentGame(); return; }
                if (b == Pad.Btn.A) { SelectGame(); return; }
                if (b == Pad.Btn.X && owner.launching != null)
                {
                    owner.pendingGame = null;
                    owner.ChooseOtherGame();
                    return;
                }
                int move = b == Pad.Btn.Left ? -1 : b == Pad.Btn.Right ? 1 : b == Pad.Btn.LB ? -Slots : b == Pad.Btn.RB ? Slots : 0;
                if (move == 0 || games.Count == 0) return;
                double now = clock.Elapsed.TotalSeconds;
                int next = Math.Max(0, Math.Min(games.Count - 1, index + move));
                if (next != index) MoveTo(next);
                else if (now - lastNav > 0.25) { bump = move < 0 ? 1f : -1f; Wake(); } // fim da lista: leve empurrao
                lastNav = now;
            }

            void MoveTo(int next)
            {
                index = next;
                titleAt = clock.Elapsed.TotalSeconds;
                if (index < scrollTarget) scrollTarget = index;
                if (index > scrollTarget + Slots - 1) scrollTarget = index - Slots + 1;
                owner.Sfx("mover");
                Wake();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                e.Handled = true;
                if (closingAt >= 0) return;
                if (RealKey(e.KeyCode)) owner.UsedKeyboard(true);
                switch (e.KeyCode)
                {
                    case Keys.Left: case Keys.A: Navigate(Pad.Btn.Left); break;
                    case Keys.Right: case Keys.D: Navigate(Pad.Btn.Right); break;
                    case Keys.Enter: case Keys.Space: Navigate(Pad.Btn.A); break;
                    case Keys.X: case Keys.Delete: Navigate(Pad.Btn.X); break;
                    case Keys.Y: Navigate(Pad.Btn.Y); break;
                    case Keys.Escape: case Keys.F2: case Keys.Back: Navigate(Pad.Btn.B); break;
                    case Keys.PageUp: Navigate(Pad.Btn.LB); break;
                    case Keys.PageDown: Navigate(Pad.Btn.RB); break;
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (closingAt >= 0) return;
                foreach (var hit in hits)
                    if (hit.Value.Contains(e.Location))
                    {
                        if (index == hit.Key) SelectGame();
                        else MoveTo(hit.Key);
                        return;
                    }
            }

            // ================= cartoes prontos =================

            float CardW { get { return (panel.Width / scale - Side * 2f - Gap * (Slots - 1)) / (Slots - 1 + Zoom); } }
            float CardH { get { return CardW * CoverRatio; } }

            // o mesmo cartao da biblioteca, desenhado uma vez em cada tamanho
            Bitmap DrawCardBitmap(Game game, float zoom)
            {
                int w = (int)Math.Round(CardW * scale * zoom), h = (int)Math.Round(CardH * scale * zoom);
                var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                float old = owner.uOverride;
                owner.uOverride = scale * zoom * TileU;
                try
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        Quality(g);
                        owner.DrawTile(g, game, new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), false);
                    }
                }
                finally { owner.uOverride = old; }
                return bmp;
            }

            Card CardAt(int i)
            {
                Card c;
                Game game = games[i];
                if (ready.TryGetValue(i, out c) && c.Banner == game.Banner && c.Icon == game.Icon) return c;
                if (c != null) DropCard(i);
                if (ready.Count >= MaxCards)
                {
                    int far = -1;
                    foreach (int k in ready.Keys) if (far < 0 || Math.Abs(k - index) > Math.Abs(far - index)) far = k;
                    DropCard(far);
                }
                c = new Card { Banner = game.Banner, Icon = game.Icon };
                ready[i] = c;
                return c;
            }

            Bitmap CardBitmap(int i, bool focus)
            {
                Card c = CardAt(i);
                if (focus) return c.Focus ?? (c.Focus = DrawCardBitmap(games[i], Zoom));
                return c.Rest ?? (c.Rest = DrawCardBitmap(games[i], 1f));
            }

            void DropCard(int i)
            {
                Card c = ready[i];
                if (c.Rest != null) c.Rest.Dispose();
                if (c.Focus != null) c.Focus.Dispose();
                ready.Remove(i);
            }

            void PrepareVisible()
            {
                for (int i = (int)scroll; i < games.Count && i <= scroll + Slots; i++) CardBitmap(i, i == index);
            }

            bool WarmNext()
            {
                for (int d = 0; d <= Slots * 2; d++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int i = index + d * side;
                        if (i < 0 || i >= games.Count) continue;
                        Card c = CardAt(i);
                        if (c.Rest == null) { CardBitmap(i, false); return true; }
                        if (c.Focus == null) { CardBitmap(i, true); return true; }
                    }
                return false;
            }

            // ================= desenho =================

            static void Quality(Graphics g)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            }

            // retangulo em medidas da barra (a partir do canto do painel) -> pontos da janela
            RectangleF Area(float x, float y, float w, float h)
            {
                return new RectangleF(panel.X + x * scale, panel.Y + y * scale, w * scale, h * scale);
            }

            void BuildBackdrop()
            {
                string note = owner.assistNote ?? "";
                if (backdrop != null && note == drawnNote && drawnPad == owner.PadHints) return;
                if (backdrop == null) backdrop = new Canvas(Width, Height);
                drawnNote = note;
                drawnPad = owner.PadHints;
                float u = scale, right = panel.Width / u - Side;
                float old = owner.uOverride;
                owner.uOverride = scale;
                try
                {
                    using (Graphics g = Graphics.FromImage(backdrop.Bmp))
                    {
                        g.Clear(Color.Transparent);
                        Quality(g);
                        // sombra macia em volta
                        for (int k = 7; k >= 1; k--)
                        {
                            float grow = Shadow * u * k / 8f;
                            FillRound(g, RectangleF.Inflate(panel, grow, grow), 22f * u + grow, Color.FromArgb(13, 0, 0, 0));
                        }
                        owner.DrawPanelBox(g, panel, 22f * u, Accent1);
                        // fio de luz no topo
                        RectangleF shine = Area(PanelW * 0.2f, 1f, PanelW * 0.6f, 1.4f);
                        using (var line = new LinearGradientBrush(RectangleF.Inflate(shine, 2f, 2f), Color.Transparent, Color.Transparent, 0f))
                        {
                            line.InterpolationColors = new ColorBlend(3)
                            {
                                Colors = new Color[] { A(Accent1, 0), A(Mix(Accent1, Color.White, 0.35f), 210), A(Accent2, 0) },
                                Positions = new float[] { 0f, 0.5f, 1f }
                            };
                            g.FillRectangle(line, shine);
                        }

                        // cabecalho: marca no meio, jogo aberto a esquerda
                        Font head = owner.F("Segoe UI", 17f * u, FontStyle.Bold);
                        float label = TextW(g, "Biblioteca", head) / u;
                        float x = (panel.Width / u - headerMark.Width / u - 9f - label) / 2f;
                        g.DrawImageUnscaled(headerMark, (int)Math.Round(panel.X + x * u), (int)Math.Round(panel.Y + 5f * u));
                        DrawText(g, "Biblioteca", head, TextMain, Area(x + headerMark.Width / u + 9f, 3f, label + 6f, 36f), StringAlignment.Near, StringAlignment.Center, true);
                        if (owner.launching != null)
                        {
                            Font small = owner.F("Segoe UI", 13f * u, FontStyle.Bold);
                            string now = "Jogo atual: " + owner.launching.Title;
                            float w = Math.Min(x - Side - 60f, TextW(g, now, small) / u + 4f);
                            RectangleF chip = Area(Side, 9f, w + 40f, 27f);
                            FillRound(g, chip, chip.Height / 2f, Color.FromArgb(18, 255, 255, 255));
                            StrokeRound(g, chip, chip.Height / 2f, Color.FromArgb(42, 255, 255, 255), 1.1f * u);
                            using (var dot = new SolidBrush(Good)) g.FillEllipse(dot, Area(Side + 13f, 18.5f, 8f, 8f));
                            DrawText(g, now, small, TextSub, Area(Side + 28f, 9f, w, 27f), StringAlignment.Near, StringAlignment.Center, true);
                        }

                        // rodape: os mesmos botoes da biblioteca
                        var hints = new List<KeyHint>();
                        hints.Add(new KeyHint("A", "Enter", "Abrir"));
                        if (owner.launching != null) hints.Add(new KeyHint("X", "X", "Encerrar jogo"));
                        hints.Add(new KeyHint("Dpad", "← →", "Navegar"));
                        hints.Add(new KeyHint("LB RB", "PgUp PgDn", "Percorrer jogos"));
                        hints.Add(new KeyHint("B", "Esc", "Voltar"));
                        x = panel.X + Side * u;
                        foreach (KeyHint hint in hints) x = owner.DrawKeyHint(g, hint, x, panel.Y + (HintsY + 14f) * u, u);

                        // o atalho que abre a barra, do aparelho em uso
                        string keys = (owner.PadHints ? "Start + Y" : "Ctrl+Shift+Y") + " abre este menu";
                        DrawFooterText(g, keys, owner.FooterFont(14.5f * u), FooterColor,
                            Area(right - 480f, 9f, 480f, 27f), StringAlignment.Far);

                        // aviso a direita: discreto, ou em destaque quando algo deu errado
                        bool warn = note.Length > 0;
                        if (!warn && owner.launching != null) note = "Ao trocar, o jogo atual será fechado.";
                        DrawFooterText(g, note, owner.FooterFont(15.5f * u), warn ? Warn : FooterColor,
                            Area(right - 700f, TitleY + 35f, 700f, 24f), StringAlignment.Far);
                    }
                }
                finally { owner.uOverride = old; }
                if (leftFade == null)
                {
                    leftFade = EdgeFade(true);
                    rightFade = EdgeFade(false);
                }
            }

            // pedaco da borda do painel que vai sumindo: os cartoes entram e saem sem corte seco
            Bitmap EdgeFade(bool left)
            {
                int w = Math.Max(2, (int)(Side * scale)), h = (int)((TrackY - 44f) * scale);
                int x = left ? (int)panel.X + 2 : (int)panel.Right - 2 - w, y = (int)(panel.Y + 44f * scale);
                var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                for (int cx = 0; cx < w; cx++)
                    using (Graphics g = Graphics.FromImage(bmp))
                    using (var fade = new ImageAttributes())
                    {
                        float far = (cx + 0.5f) / w;
                        fade.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Min(1f, 1.5f * (left ? 1f - far : far)) });
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(backdrop.Bmp, new Rectangle(cx, 0, 1, h), x + cx, y, 1, h, GraphicsUnit.Pixel, fade);
                    }
                return bmp;
            }

            void Render(double now, float open)
            {
                BuildBackdrop();
                if (canvas == null) canvas = new Canvas(Width, Height);
                float u = scale;
                canvas.CopyFrom(backdrop);
                using (Graphics g = Graphics.FromImage(canvas.Bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

                    DrawText(g, games.Count > 0 ? (index + 1) + " / " + games.Count : "Biblioteca vazia",
                        owner.F("Segoe UI", 15f * u, FontStyle.Bold), TextSub,
                        Area(panel.Width / u - Side - 200f, 9f, 200f, 27f), StringAlignment.Far, StringAlignment.Center, true);
                    DrawCards(g, open);
                    if (games.Count > 0) { DrawTrack(g); DrawTitle(g, now); }
                }
            }

            void DrawCards(Graphics g, float open)
            {
                hits.Clear();
                float u = scale, cw = CardW, ch = CardH, pitch = cw + Gap, grow = cw * (Zoom - 1f);
                // poucos jogos: a fileira fica no meio
                float x = Side + Math.Max(0, Slots - games.Count) * pitch / 2f - scroll * pitch + bump * 12f;
                GraphicsState state = g.Save();
                g.SetClip(RectangleF.FromLTRB(panel.X + 2f, panel.Y + 40f * u, panel.Right - 2f, panel.Y + TrackY * u));
                RectangleF top = RectangleF.Empty;
                for (int i = 0; i < games.Count; i++)
                {
                    // o selecionado cresce e empurra os vizinhos, sem cobrir ninguem
                    float w = cw + grow * emphasis[i];
                    float left = x;
                    x += w + Gap;
                    if (left + w < 0f || left > panel.Width / u) continue;
                    // na abertura, cada cartao sobe um instante depois do anterior
                    float rise = 1f - EaseOut((open - 0.022f * Math.Max(0f, i - scroll)) / OpenSeconds);
                    float h = ch * (1f + (Zoom - 1f) * emphasis[i]);
                    RectangleF r = Area(left, CardsY - h / 2f + 26f * rise, w, h);
                    hits.Add(new KeyValuePair<int, RectangleF>(i, r));
                    if (i == index) { top = r; continue; }
                    DrawOne(g, i, r);
                }
                if (top.Width > 0f) DrawOne(g, index, top);
                DrawEdge(g, leftFade, panel.X + 2f, Clamp01(scroll));
                DrawEdge(g, rightFade, (int)panel.Right - 2 - rightFade.Width, Clamp01(games.Count - Slots - scroll));
                g.Restore(state);
            }

            void DrawOne(Graphics g, int i, RectangleF r)
            {
                float e = emphasis[i], u = scale, rad = 16f * TileU * (1f + (Zoom - 1f) * e) * u;
                if (e > 0f)
                    for (int k = 4; k >= 1; k--)
                    {
                        float halo = (1.5f + k * 2.4f) * u;
                        FillRound(g, RectangleF.Inflate(r, halo, halo), rad + halo, A(Accent1, (int)(20 * e)));
                    }
                // parado: colado sem redimensionar, para a capa ficar nitida
                if (e == 0f || e == 1f) g.DrawImageUnscaled(CardBitmap(i, e == 1f), (int)Math.Round(r.X), (int)Math.Round(r.Y));
                else g.DrawImage(CardBitmap(i, true), r);
                if (e <= 0f) return;
                using (var path = Round(RectangleF.Inflate(r, 1.2f * u, 1.2f * u), rad + 1.2f * u))
                using (var brush = new LinearGradientBrush(RectangleF.Inflate(r, 4f * u, 4f * u), A(Mix(Accent1, Color.White, 0.25f), (int)(255 * e)), A(Accent2, (int)(255 * e)), 25f))
                using (var pen = new Pen(brush, 2.6f * u)) g.DrawPath(pen, path);
            }

            void DrawEdge(Graphics g, Bitmap fade, float x, float strength)
            {
                if (strength <= 0.01f) return;
                using (var alpha = new ImageAttributes())
                {
                    alpha.SetColorMatrix(new ColorMatrix { Matrix33 = strength });
                    g.DrawImage(fade, new Rectangle((int)x, (int)(panel.Y + 44f * scale), fade.Width, fade.Height), 0, 0, fade.Width, fade.Height, GraphicsUnit.Pixel, alpha);
                }
            }

            // linha fina que mostra em que parte da biblioteca voce esta
            void DrawTrack(Graphics g)
            {
                if (games.Count <= Slots) return;
                float w = PanelW - Side * 2f, part = Math.Max(60f, w * Slots / games.Count);
                RectangleF track = Area(Side, TrackY, w, 3f);
                FillRound(g, track, track.Height / 2f, Color.FromArgb(22, 255, 255, 255));
                RectangleF thumb = Area(Side + (w - part) * Clamp01(scroll / (games.Count - Slots)), TrackY, part, 3f);
                FillRound(g, thumb, thumb.Height / 2f, A(Accent1, 175));
            }

            void DrawTitle(Graphics g, double now)
            {
                Game game = games[index];
                float u = scale, t = EaseOut((float)(now - titleAt) / TitleSeconds);
                float x = Side + 8f * (1f - t), w = PanelW - Side * 2f;
                int alpha = (int)(255 * (0.25f + 0.75f * t));
                DrawText(g, game.Title, owner.F("Segoe UI", 26f * u, FontStyle.Bold), A(TextMain, alpha),
                    Area(x, TitleY, w, 36f), StringAlignment.Near, StringAlignment.Center, true);
                string info = string.IsNullOrEmpty(game.Badge) ? game.Source : game.Badge;
                if (game.LastPlayed > 0) info += "  ·  Última vez: " + FormatLastPlayed(game.LastPlayed);
                if (game.PlayCount > 0) info += "  ·  " + (game.PlayCount == 1 ? "Jogado 1 vez" : "Jogado " + game.PlayCount + " vezes");
                using (var dot = new SolidBrush(A(SourceColor(game.Source), alpha))) g.FillEllipse(dot, Area(x + 1f, TitleY + 43.5f, 8f, 8f));
                DrawText(g, info, owner.F("Segoe UI", 15f * u, FontStyle.Regular), A(TextSub, alpha),
                    Area(x + 17f, TitleY + 36f, w - 17f, 22f), StringAlignment.Near, StringAlignment.Center, true);
            }

            void ReleaseAll()
            {
                motion.Stop();
                motion.Dispose();
                headerMark.Dispose();
                foreach (int i in new List<int>(ready.Keys)) DropCard(i);
                if (leftFade != null) { leftFade.Dispose(); rightFade.Dispose(); }
                if (backdrop != null) backdrop.Dispose();
                if (canvas != null) canvas.Dispose();
                canvas = backdrop = null;
                if (owner.assist == this) owner.assist = null;
            }

            // imagem na memoria que o GDI+ desenha e o Windows mostra direto, com transparencia
            // (o menu inicial usa a mesma peca)
            internal sealed class Canvas : IDisposable
            {
                [StructLayout(LayoutKind.Sequential)]
                struct Header
                {
                    public int Size, Width, Height;
                    public short Planes, BitCount;
                    public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
                }
                [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref Header info, int usage, out IntPtr bits, IntPtr section, int offset);

                [DllImport("gdi32.dll")] static extern bool GdiFlush();
                [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
                [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
                [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
                [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
                [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

                public readonly int Width, Height;
                public readonly Bitmap Bmp;
                public readonly IntPtr Dc;
                readonly IntPtr section, before;

                public Canvas(int width, int height)
                {
                    Width = width;
                    Height = height;
                    var info = new Header { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
                    IntPtr bits;
                    Dc = CreateCompatibleDC(IntPtr.Zero);
                    section = CreateDIBSection(Dc, ref info, 0, out bits, IntPtr.Zero, 0);
                    if (section == IntPtr.Zero) { DeleteDC(Dc); throw new OutOfMemoryException("menu rapido: sem memoria para a tela"); }
                    before = SelectObject(Dc, section);
                    Bmp = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits);
                }

                public void CopyFrom(Canvas other)
                {
                    BitBlt(Dc, 0, 0, Width, Height, other.Dc, 0, 0, 0x00CC0020 /* SRCCOPY */);
                    GdiFlush(); // o GDI+ vai desenhar na mesma memoria em seguida
                }

                [DllImport("gdi32.dll")] static extern bool GdiAlphaBlend(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int blend);

                // cola um pedaco de outra imagem, so dentro de clip; opaque = copia direta, sem misturar
                public void Put(Canvas src, Rectangle from, int x, int y, float alpha, Rectangle clip, bool opaque)
                {
                    from.Intersect(new Rectangle(0, 0, src.Width, src.Height));
                    var to = new Rectangle(x, y, from.Width, from.Height);
                    var seen = Rectangle.Intersect(Rectangle.Intersect(to, clip), new Rectangle(0, 0, Width, Height));
                    int a = (int)Math.Round(255f * Clamp01(alpha));
                    if (seen.Width <= 0 || seen.Height <= 0 || a == 0) return;
                    int sx = from.X + seen.X - x, sy = from.Y + seen.Y - y;
                    if (opaque && a == 255) BitBlt(Dc, seen.X, seen.Y, seen.Width, seen.Height, src.Dc, sx, sy, 0x00CC0020);
                    else GdiAlphaBlend(Dc, seen.X, seen.Y, seen.Width, seen.Height, src.Dc, sx, sy, seen.Width, seen.Height, (a << 16) | (opaque ? 0 : 0x01000000));
                    GdiFlush();
                }

                public void ShowOn(Graphics target, Rectangle part)
                {
                    IntPtr dst = target.GetHdc();
                    try { BitBlt(dst, part.X, part.Y, part.Width, part.Height, Dc, part.X, part.Y, 0x00CC0020); }
                    finally { target.ReleaseHdc(dst); }
                }

                public void Dispose()
                {
                    Bmp.Dispose();
                    SelectObject(Dc, before);
                    DeleteObject(section);
                    DeleteDC(Dc);
                }
            }
        }
    }
}
