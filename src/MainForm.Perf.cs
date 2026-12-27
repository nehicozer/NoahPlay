// ============================================================
//  NOAH PLAY - desempenho: cache da cena parada e relogio
//  A tela inteira (fundo + biblioteca) e montada uma unica vez
//  em um bitmap opaco. Enquanto nada muda, cada quadro e so uma
//  copia rapida + as estrelas que aparecem nos espacos vazios.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        // intervalos do timer de desenho (ms)
        const int ActiveInterval = 15;   // animacoes (abertura, abrindo jogo, rolagem, avisos, chat)
        const int IdleInterval = 100;    // parado: estrelas e relogio a 10 quadros por segundo
        const int PadFast = 15;          // leitura do controle na biblioteca
        const int PadSlow = 50;          // leitura do controle com um jogo aberto
        string chromeKey = "";
        const int HiddenInterval = 250;  // minimizado / sem foco: quase nao acorda

        Bitmap sceneCache;      // camada da biblioteca com fundo transparente
        Bitmap fullCache;       // cena completa opaca (fundo + biblioteca, sem estrelas)
        int sceneCacheW, sceneCacheH;
        string sceneKey = "";
        int sceneArtEpoch = 0;
        readonly List<int> sceneStars = new List<int>();   // estrelas visiveis nos espacos vazios
        readonly List<Color> sceneStarBg = new List<Color>(); // cor do fundo atras de cada estrela visivel

        readonly Stopwatch frameClock = Stopwatch.StartNew();
        double lastFrameMs = 0;

        // qualquer Invalidate() dado pela logica tambem acorda o timer para 30 fps
        // (o OnTick usa base.Invalidate() para nao forcar quadros quando esta parado)
        new void Invalidate()
        {
            idleOnlyFrame = false;
            chatOnlyFrame = false;
            if (timer != null && timer.Interval > ActiveInterval) timer.Interval = ActiveInterval;
            base.Invalidate();
        }

        void ClearSceneCache()
        {
            ReleaseFullGdi();
            if (sceneCache != null) { try { sceneCache.Dispose(); } catch { } sceneCache = null; }
            if (fullCache != null) { try { fullCache.Dispose(); } catch { } fullCache = null; }
            sceneCacheW = 0;
            sceneCacheH = 0;
            sceneKey = "";
            chromeKey = "";
            sceneStars.Clear();
            sceneStarBg.Clear();
        }

        string SceneKey()
        {
            DateTime now = DateTime.Now;
            Game c = Current;
            int sw = (int)Math.Round(scrollY * 3f);
            int minute = now.Hour * 60 + now.Minute;
            return ((int)Math.Round(W)) + "x" + ((int)Math.Round(H)) + "|" + selected + "|" + viewGames.Count + "|" + allGames.Count +
                "|" + (scanning ? 1 : 0) + (artLoading ? 2 : 0) + (showHelp ? 4 : 0) + (exitConfirm ? 8 : 0) +
                (pad.Connected ? 16 : 0) + (sunshineOn ? 32 : 0) + (launching != null ? 64 : 0) +
                "|" + sw + "|" + minute + "|" + category + "|" + categories.Count + "|" + config.Favorites.Count +
                "|" + (c != null ? c.Id : "") + "|" + (c != null && c.Favorite ? 1 : 0) + "|" +
                (c != null ? c.PlayCount + ":" + c.LastPlayed : "") + "|" + sceneArtEpoch;
        }

        // redesenha a cena parada quando algo mudou (troca de jogo, categoria, rolagem, aviso...)
        void EnsureSceneCache()
        {
            string key = SceneKey();
            int pw = Math.Max(1, (int)Math.Round(W)), ph = Math.Max(1, (int)Math.Round(H));
            if (fullCache != null && sceneKey == key && sceneCacheW == pw && sceneCacheH == ph) return;

            if (sceneCache == null || sceneCacheW != pw || sceneCacheH != ph)
            {
                ClearSceneCache();
                sceneCache = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                fullCache = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                sceneCacheW = pw;
                sceneCacheH = ph;
            }
            LayoutInfo l = GetLayout();
            // se so a selecao ou a rolagem mudou, redesenha apenas a grade e o painel de detalhes
            string chrome = pw + "x" + ph + "|" + allGames.Count + "|" + (scanning ? 1 : 0) + (artLoading ? 2 : 0) +
                (pad.Connected ? 4 : 0) + (sunshineOn ? 8 : 0) + (launching != null ? 16 : 0) + "|" +
                DateTime.Now.Minute + "|" + category + "|" + categories.Count + "|" + config.Favorites.Count + "|" + sceneArtEpoch;
            bool partial = chrome == chromeKey && !showHelp && !exitConfirm && !scanning;
            chromeKey = (showHelp || exitConfirm) ? "" : chrome;
            Rectangle area = partial
                ? Rectangle.FromLTRB((int)l.Grid.X - 2, (int)l.Grid.Y - 2, (int)(l.Detail.Right + 4f * U), (int)(l.Grid.Bottom + 3f * U))
                : new Rectangle(0, 0, pw, ph);

            using (Graphics cg = Graphics.FromImage(sceneCache))
            {
                cg.SetClip(area);
                cg.Clear(Color.FromArgb(0, 0, 0, 0));
                cg.SmoothingMode = SmoothingMode.AntiAlias;
                cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                cg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                if (!partial)
                {
                    DrawHeader(cg, l);
                    DrawTabs(cg, l);
                    if (launching == null) DrawAiBar(cg, l);
                }
                DrawGrid(cg, l);
                DrawDetail(cg, l);
                if (!partial && launching == null)
                {
                    if (exitConfirm) DrawExitConfirm(cg);
                    else if (showHelp) DrawHelp(cg);
                    DrawHints(cg, l);
                }
            }

            // fundo (sem estrelas) + camada da biblioteca = cena opaca
            if (bgCache == null || bgCacheW != pw || bgCacheH != ph || bgCache.Width != pw || bgCache.Height != ph)
                BuildBgCache(pw, ph);
            using (Graphics fg = Graphics.FromImage(fullCache))
            {
                fg.SetClip(area);
                fg.Clear(Color.FromArgb(255, 10, 16, 29));
                if (bgCache != null) fg.DrawImageUnscaled(bgCache, 0, 0);
                fg.DrawImageUnscaled(sceneCache, 0, 0);
            }

            // so as estrelas que cairiam em cima do fundo (fora dos paineis) precisam ser animadas
            sceneStars.Clear();
            sceneStarBg.Clear();
            float u = U;
            float cw = W, ch = H;
            for (int i = 0; i < stars.Length; i++)
            {
                Star s = stars[i];
                float x = s.X * cw, y = s.Y * ch, r = s.R * u;
                int x0 = (int)Math.Round(x - r), x1 = (int)Math.Round(x + r);
                int y0 = (int)Math.Round(y - r), y1 = (int)Math.Round(y + r);
                if (x0 < 0 || y0 < 0 || x1 >= pw || y1 >= ph) continue;
                if (sceneCache.GetPixel(x0, y0).A != 0 || sceneCache.GetPixel(x1, y0).A != 0 ||
                    sceneCache.GetPixel(x0, y1).A != 0 || sceneCache.GetPixel(x1, y1).A != 0 ||
                    sceneCache.GetPixel((int)Math.Round(x), (int)Math.Round(y)).A != 0) continue;
                sceneStars.Add(i);
                Color bg = Color.FromArgb(10, 16, 29);
                try { bg = fullCache.GetPixel((int)Math.Round(x), (int)Math.Round(y)); } catch { }
                sceneStarBg.Add(bg);
            }
            sceneKey = key;
            BuildFullGdi();
        }

        // redesenho economico enquanto a tela esta parada:
        // repinta so os retangulos das estrelas animadas; quando o minuto muda (relogio no topo),
        // um unico quadro inteiro e refeito.
        int lastIdleMinute = -1;
        bool idleOnlyFrame = false;   // o proximo OnPaint e so a atualizacao das estrelas
        bool chatOnlyFrame = false;   // o proximo OnPaint e so o painel do chat (por cima da cena)

        // copia GDI da cena em cache: deixa repor os retangulos das estrelas com BitBlt rapido
        // (sem recriar o buffer de tela inteira a cada quadro parado)
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        IntPtr fullGdiDc = IntPtr.Zero, fullGdiBmp = IntPtr.Zero, fullGdiOld = IntPtr.Zero;

        void ReleaseFullGdi()
        {
            try { if (fullGdiDc != IntPtr.Zero && fullGdiOld != IntPtr.Zero) SelectObject(fullGdiDc, fullGdiOld); } catch { }
            try { if (fullGdiBmp != IntPtr.Zero) DeleteObject(fullGdiBmp); } catch { }
            try { if (fullGdiDc != IntPtr.Zero) DeleteDC(fullGdiDc); } catch { }
            fullGdiDc = IntPtr.Zero;
            fullGdiBmp = IntPtr.Zero;
            fullGdiOld = IntPtr.Zero;
        }

        void BuildFullGdi()
        {
            ReleaseFullGdi();
            if (fullCache == null) return;
            try
            {
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return;
                IntPtr bmp = fullCache.GetHbitmap();
                if (bmp == IntPtr.Zero) { DeleteDC(dc); return; }
                IntPtr old = SelectObject(dc, bmp);
                fullGdiDc = dc; fullGdiBmp = bmp; fullGdiOld = old;
            }
            catch { ReleaseFullGdi(); }
        }

        Rectangle StarRect(Star s, float cw, float ch, float u)
        {
            // um pouco maior que o circulo desenhado, para o antialias nao deixar rastro
            float r = s.R * u + 2.5f;
            float x = s.X * cw, y = s.Y * ch;
            int x0 = (int)Math.Floor(x - r), y0 = (int)Math.Floor(y - r);
            int x1 = (int)Math.Ceiling(x + r), y1 = (int)Math.Ceiling(y + r);
            Rectangle rc = Rectangle.FromLTRB(x0, y0, x1, y1);
            rc.Intersect(ClientRectangle);
            return rc;
        }

        void TickIdleRedraw()
        {
            int minute = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
            if (minute != lastIdleMinute || fullCache == null || sceneStars.Count == 0)
            {
                lastIdleMinute = minute;
                idleOnlyFrame = false;
                base.Invalidate();
                return;
            }
            idleOnlyFrame = true;
            float u = U, cw = W, ch = H;
            for (int k = 0; k < sceneStars.Count; k++)
            {
                Rectangle rc = StarRect(stars[sceneStars[k]], cw, ch, u);
                if (rc.Width > 0 && rc.Height > 0) base.Invalidate(rc);
            }
        }

        // atualizacao barata do quadro parado: repoe somente os retangulos das
        // estrelas a partir da cena em cache e redesenha as estrelas por cima
        // com GDI (rapido); o desenho normal continua usando GDI+ com antialias
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int colorRef);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool Ellipse(IntPtr hdc, int left, int top, int right, int bottom);

        static int BlendStarChannel(int bg, int fg, float f)
        {
            int v = (int)(bg + (fg - bg) * f + 0.5f);
            return v < 0 ? 0 : (v > 255 ? 255 : v);
        }

        static int StarColorRef(Color bg, float f)
        {
            if (f < 0f) f = 0f;
            if (f > 1f) f = 1f;
            // COLORREF = 0x00BBGGRR
            return BlendStarChannel(bg.R, 214, f) | (BlendStarChannel(bg.G, 228, f) << 8) | (BlendStarChannel(bg.B, 255, f) << 16);
        }

        static void FillGdiEllipse(IntPtr hdc, int left, int top, int right, int bottom, int colorRef)
        {
            IntPtr brush = CreateSolidBrush(colorRef);
            if (brush == IntPtr.Zero) return;
            IntPtr old = SelectObject(hdc, brush);
            Ellipse(hdc, left, top, right, bottom);
            SelectObject(hdc, old);
            DeleteObject(brush);
        }

        void PaintIdleStars(Graphics g)
        {
            if (fullCache == null) return;
            float u = U, cw = W, ch = H;
            if (fullGdiDc == IntPtr.Zero || fullGdiBmp == IntPtr.Zero)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawSceneStars(g);
                return;
            }
            IntPtr dst = IntPtr.Zero;
            try
            {
                dst = g.GetHdc();
                for (int k = 0; k < sceneStars.Count; k++)
                {
                    Rectangle rc = StarRect(stars[sceneStars[k]], cw, ch, u);
                    if (rc.Width > 0 && rc.Height > 0)
                        BitBlt(dst, rc.X, rc.Y, rc.Width, rc.Height, fullGdiDc, rc.X, rc.Y, 0x00CC0020 /* SRCCOPY */);
                }
                // estrelas: halo suave + nucleo, com a cor ja misturada ao fundo local
                for (int k = 0; k < sceneStars.Count; k++)
                {
                    Star s = stars[sceneStars[k]];
                    float a = s.A * (0.5f + 0.5f * (float)Math.Sin(time * s.Sp + s.Ph));
                    if (a <= 3f) continue;
                    Color bg = k < sceneStarBg.Count ? sceneStarBg[k] : Color.FromArgb(10, 16, 29);
                    float r = s.R * u, cx = s.X * cw, cy = s.Y * ch;
                    float f = a / 255f;
                    int x0 = (int)Math.Round(cx - r), y0 = (int)Math.Round(cy - r);
                    int x1 = (int)Math.Round(cx + r), y1 = (int)Math.Round(cy + r);
                    if (x1 <= x0) x1 = x0 + 1;
                    if (y1 <= y0) y1 = y0 + 1;
                    FillGdiEllipse(dst, x0, y0, x1, y1, StarColorRef(bg, f * 0.42f));
                    int ir = (int)Math.Round((x1 - x0) * 0.27f);
                    if (ir < 1) ir = 1;
                    int icx = (x0 + x1) / 2, icy = (y0 + y1) / 2;
                    FillGdiEllipse(dst, icx - ir, icy - ir, icx + ir, icy + ir, StarColorRef(bg, f * 0.88f));
                }
            }
            catch { }
            finally
            {
                if (dst != IntPtr.Zero) { try { g.ReleaseHdc(dst); } catch { } }
            }
        }

        // desenha as estrelas visiveis por cima do fundo livre da cena em cache
        void DrawSceneStars(Graphics g)
        {
            if (sceneStars.Count == 0) return;
            float w = W, h = H, u = U;
            using (var sb = new SolidBrush(Color.White))
            {
                for (int k = 0; k < sceneStars.Count; k++)
                {
                    Star s = stars[sceneStars[k]];
                    float a = s.A * (0.5f + 0.5f * (float)Math.Sin(time * s.Sp + s.Ph));
                    if (a <= 3f) continue;
                    sb.Color = Color.FromArgb((int)a, 214, 228, 255);
                    float r = s.R * u;
                    g.FillEllipse(sb, s.X * w - r, s.Y * h - r, r * 2f, r * 2f);
                }
            }
        }

        internal void DrawAssist(Graphics g, RectangleF p)
        {
            float u = U, pw = p.Width;
            DrawPanelBox(g, p, 22f * u, Accent1);
            DrawText(g, "NOAH ASSIST", F("Segoe UI", 13f * u, FontStyle.Bold), Accent1,
                new RectangleF(p.X + 26f * u, p.Y + 18f * u, pw - 52f * u, 22f * u), StringAlignment.Near, StringAlignment.Center, true);
            string state = launching != null ? "Jogo aberto: " + launching.Title : "Nenhum jogo aberto";
            DrawText(g, state, F("Segoe UI", 19f * u, FontStyle.Bold), TextMain,
                new RectangleF(p.X + 26f * u, p.Y + 46f * u, pw - 52f * u, 32f * u), StringAlignment.Near, StringAlignment.Center, true);
            float rowY = p.Y + 94f * u;
            DrawAssistantAction(g, p.X + 26f * u, rowY, pw - 52f * u, "A", "VOLTAR AO JOGO", "Fecha este menu");
            DrawAssistantAction(g, p.X + 26f * u, rowY + 42f * u, pw - 52f * u, "Y", "FALAR COM O ASSISTENTE", "Abre o chat aqui dentro do app");
            DrawAssistantAction(g, p.X + 26f * u, rowY + 84f * u, pw - 52f * u, "X", "ESCOLHER OUTRO JOGO", "Fecha o jogo atual. Salve antes!");
            DrawText(g, assistNote, F("Segoe UI", 11f * u, FontStyle.Bold), Warn,
                new RectangleF(p.X + 26f * u, rowY + 128f * u, pw - 52f * u, 22f * u), StringAlignment.Near, StringAlignment.Center, true);
        }

        // Seletor de jogos em uma janela independente sobre o jogo atual.
        class AssistForm : Form
        {
            readonly MainForm owner;
            readonly List<Game> games;
            readonly float scale;
            int index;
            readonly List<RectangleF> cards = new List<RectangleF>();
            const int Slots = 7;
            float scroll, scrollTarget;
            readonly float[] emphasisLevels;
            readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
            readonly List<int> cardIndices = new List<int>();
            readonly Bitmap headerMark;

            static Bitmap CreateHeaderMark(float u)
            {
                int width = Math.Max(16, (int)Math.Ceiling(56*u));
                int height = Math.Max(12, (int)Math.Ceiling(36*u));
                var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    RectangleF bounds = new RectangleF(3*u, 3*u, width-6*u, height-6*u);
                    using (var path = MakeNPath(bounds))
                    using (var fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds,
                        Accent1, Accent2, 65f))
                    using (var rim = new Pen(Color.FromArgb(205, 232, 255), Math.Max(0.7f, u)))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(rim, path);
                    }
                }
                return bmp;
            }
            readonly Dictionary<Game, Bitmap> thumbnails = new Dictionary<Game, Bitmap>();

            Image Thumbnail(Game game, float maxWidth, float maxHeight)
            {
                Bitmap cached;
                if (thumbnails.TryGetValue(game, out cached)) return cached;
                Image source = game.Banner ?? (Image)game.Icon;
                if (source == null) return null;
                float ratio = Math.Min(maxWidth / source.Width, maxHeight / source.Height);
                int w = Math.Max(1, (int)Math.Ceiling(source.Width * ratio));
                int h = Math.Max(1, (int)Math.Ceiling(source.Height * ratio));
                cached = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics cg = Graphics.FromImage(cached))
                {
                    cg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    cg.DrawImage(source, 0, 0, w, h);
                }
                thumbnails[game] = cached;
                return cached;
            }

            public AssistForm(MainForm main)
            {
                owner = main;
                games = main.allGames.FindAll(delegate(Game g)
                {
                    return main.launching == null ||
                        (g != main.launching && g.Id != main.launching.Id);
                });
                index = games.FindIndex(delegate(Game g) { return g == main.launching; });
                if (index < 0) index = 0;
                scroll = Math.Max(0, Math.Min(index - Slots / 2, Math.Max(0, games.Count - Slots)));
                scrollTarget = scroll;
                emphasisLevels = new float[games.Count];
                if (games.Count > 0) emphasisLevels[index] = 1f;
                motion.Interval = 16;
                motion.Tick += delegate
                {
                    float target = scrollTarget;
                    float dx = target - scroll;
                    bool moving = Math.Abs(dx) >= 0.002f;
                    for (int i = 0; i < emphasisLevels.Length; i++)
                    {
                        float delta = (i == index ? 1f : 0f) - emphasisLevels[i];
                        if (Math.Abs(delta) < 0.002f) emphasisLevels[i] = i == index ? 1f : 0f;
                        else { emphasisLevels[i] += delta * 0.18f; moving = true; }
                    }
                    scroll = Math.Abs(dx) < 0.002f ? target : scroll + dx * 0.18f;
                    if (!moving) motion.Stop();
                    Invalidate();
                };
                Rectangle screen = Screen.FromHandle(main.gameWindow != IntPtr.Zero ? main.gameWindow : main.Handle).Bounds;
                scale = Math.Max(0.45f, Math.Min(screen.Width / 1500f, screen.Height / 900f));
                headerMark = CreateHeaderMark(scale);
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                KeyPreview = true;
                DoubleBuffered = true;
                BackColor = Color.FromArgb(13, 20, 34);
                Size = new Size((int)(1380 * scale), (int)(330 * scale));
                Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Bottom - Height - (int)(12 * scale));
                using (var path = Round(new RectangleF(0, 0, Width, Height), 22f * scale)) Region = new Region(path);
                FormClosed += delegate
                {
                    motion.Stop(); motion.Dispose();
                    headerMark.Dispose();
                    foreach (Bitmap bmp in thumbnails.Values) bmp.Dispose();
                    thumbnails.Clear();
                    if (owner.assist == this) owner.assist = null;
                };
            }

            void SelectGame()
            {
                if (games.Count == 0) return;
                Game next = games[index];
                if (next == owner.launching) { owner.ReturnToCurrentGame(); return; }
                if (owner.launching == null) { owner.CloseAssist(); owner.StartGame(next); return; }
                owner.pendingGame = next;
                owner.ChooseOtherGame();
            }

            public void Navigate(Pad.Btn b)
            {
                if (b == Pad.Btn.B || b == Pad.Btn.Back || b == Pad.Btn.Assistant) { owner.ReturnToCurrentGame(); return; }
                if (b == Pad.Btn.Y || b == Pad.Btn.Ai) { owner.OpenChatFromAssistant(); return; }
                if (b == Pad.Btn.A) { SelectGame(); return; }
                if (b == Pad.Btn.X && owner.launching != null)
                {
                    owner.pendingGame = null;
                    owner.ChooseOtherGame();
                    return;
                }
                if (games.Count == 0) return;
                int previousIndex = index;
                if (b == Pad.Btn.Left) index = Math.Max(0, index - 1);
                if (b == Pad.Btn.Right) index = Math.Min(games.Count - 1, index + 1);
                if (b == Pad.Btn.LB) index = Math.Max(0, index - Slots);
                if (b == Pad.Btn.RB) index = Math.Min(games.Count - 1, index + Slots);
                if (index != previousIndex) Sounds.Play("selecionar");
                UpdateScrollTarget();
                motion.Start();
                Invalidate();
            }

            void UpdateScrollTarget()
            {
                if (index < scrollTarget) scrollTarget = index;
                if (index > scrollTarget + Slots - 1) scrollTarget = index - Slots + 1;
                scrollTarget = Math.Max(0, Math.Min(scrollTarget, Math.Max(0, games.Count - Slots)));
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                switch (e.KeyCode)
                {
                    case Keys.Left: case Keys.A: Navigate(Pad.Btn.Left); break;
                    case Keys.Right: case Keys.D: Navigate(Pad.Btn.Right); break;
                    case Keys.Enter: case Keys.Space: Navigate(Pad.Btn.A); break;
                    case Keys.X: Navigate(Pad.Btn.X); break;
                    case Keys.Y: Navigate(Pad.Btn.Y); break;
                    case Keys.Escape: case Keys.F2: Navigate(Pad.Btn.B); break;
                    case Keys.PageUp: Navigate(Pad.Btn.LB); break;
                    case Keys.PageDown: Navigate(Pad.Btn.RB); break;
                }
                e.Handled = true;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                for (int i = 0; i < cards.Count; i++)
                    if (cards[i].Contains(e.Location))
                    {
                        int chosen = cardIndices[i];
                        if (index == chosen) SelectGame();
                        else { index = chosen; Sounds.Play("selecionar"); UpdateScrollTarget(); motion.Start(); Invalidate(); }
                        return;
                    }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                float old = owner.uOverride;
                owner.uOverride = scale;
                try
                {
                    float u = scale;
                    owner.DrawPanelBox(g, new RectangleF(1, 1, Width - 2, Height - 2), 22f*u, Accent1);
                    Font headerFont = owner.F("Segoe UI", 17f*u, FontStyle.Bold);
                    float labelWidth = TextW(g, "Biblioteca", headerFont);
                    float groupWidth = headerMark.Width + 9*u + labelWidth;
                    float headerX = (Width - groupWidth) / 2f;
                    g.DrawImageUnscaled(headerMark, (int)Math.Round(headerX), (int)Math.Round(5*u));
                    MainForm.DrawText(g, "Biblioteca", owner.F("Segoe UI", 17f*u, FontStyle.Bold), TextMain,
                        new RectangleF(headerX + headerMark.Width + 9*u, 3*u, labelWidth + 4*u, 32*u), StringAlignment.Near, StringAlignment.Center, true);
                    MainForm.DrawText(g, games.Count > 0 ? (index+1) + " / " + games.Count : "Biblioteca vazia",
                        owner.F("Segoe UI", 15f*u, FontStyle.Regular), TextSub,
                        new RectangleF(Width-200*u, 12*u, 170*u, 28*u), StringAlignment.Far, StringAlignment.Center, true);
                    cards.Clear();
                    cardIndices.Clear();
                    float gap = 12*u, cw = (Width - 56*u - gap*(Slots-1))/Slots;
                    var clipState = g.Save();
                    g.SetClip(new RectangleF(4*u, 38*u, Width-8*u, 158*u));
                    for (int j=Math.Max(0, (int)Math.Floor(scroll)-1); j<games.Count && j<scroll+Slots+1; j++)
                    {
                        Game game = games[j];
                        float emphasis = emphasisLevels[j];
                        float zoom = 1f + 0.16f * emphasis;
                        float rw = cw*zoom, rh = 132*u*zoom;
                        RectangleF r = new RectangleF(28*u+(j-scroll)*(cw+gap)+(cw-rw)/2, 115*u-rh/2, rw, rh);
                        cards.Add(r);
                        cardIndices.Add(j);
                        using (var path = Round(r, 12*u))
                        {
                            var state = g.Save();
                            g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
                            using (var bg = new SolidBrush(Color.FromArgb(26, 36, 57))) g.FillRectangle(bg, r);
                            Image art = Thumbnail(game, cw * 1.16f, 132*u * 1.16f);
                            if (art != null)
                            {
                                float ratio = Math.Min(r.Width / art.Width, r.Height / art.Height);
                                float w = art.Width*ratio, h = art.Height*ratio;
                                g.DrawImage(art, r.X+(r.Width-w)/2, r.Y+(r.Height-h)/2, w, h);
                            }
                            else MainForm.DrawText(g, game.Title, owner.F("Segoe UI", 17*u, FontStyle.Bold), TextMain, r,
                                StringAlignment.Center, StringAlignment.Center, true);
                            if (art != null)
                            {
                                float captionH = 34*u;
                                RectangleF caption = new RectangleF(r.X, r.Bottom-captionH, r.Width, captionH);
                                using (var fade = new System.Drawing.Drawing2D.LinearGradientBrush(caption,
                                    Color.FromArgb(0, 9, 15, 27), Color.FromArgb(235, 9, 15, 27), 90f))
                                    g.FillRectangle(fade, caption);
                                MainForm.DrawText(g, game.Title, owner.F("Segoe UI", 14*u, FontStyle.Bold), TextMain,
                                    new RectangleF(r.X+9*u, r.Bottom-25*u, r.Width-18*u, 22*u),
                                    StringAlignment.Near, StringAlignment.Center, true);
                            }
                            g.Restore(state);
                        }
                    }
                    g.Restore(clipState);
                    if (games.Count > 0)
                    {
                        string title = games[index].Title + (games[index] == owner.launching ? "  ·  Jogo atual" : "");
                        MainForm.DrawText(g, title, owner.F("Segoe UI", 24*u, FontStyle.Bold), TextMain,
                            new RectangleF(28*u, 198*u, Width-56*u, 38*u), StringAlignment.Near, StringAlignment.Center, true);
                    }
                    MainForm.DrawText(g, "← →  Navegar     ·     A / Enter  Abrir     ·     Y  Assistente     ·     X  Encerrar jogo     ·     B / Esc  Voltar",
                        owner.F("Segoe UI", 16*u, FontStyle.Regular), TextSub,
                        new RectangleF(28*u, 250*u, Width-56*u, 36*u), StringAlignment.Near, StringAlignment.Center, true);
                    MainForm.DrawText(g, "LB / RB  Percorrer jogos     ·     Ao trocar, o jogo atual será fechado.", owner.F("Segoe UI", 14*u, FontStyle.Regular), TextMuted,
                        new RectangleF(28*u, 285*u, Width-56*u, 28*u), StringAlignment.Near, StringAlignment.Center, true);
                }
                finally { owner.uOverride = old; }
            }
        }
        void DrawAssistantAction(Graphics g, float x, float y, float w, string key, string title, string help)
        {
            float u = U;
            var row = new RectangleF(x, y, w, 36f * u);
            FillRound(g, row, 9f * u, Color.FromArgb(25, 255, 255, 255));
            StrokeRound(g, row, 9f * u, Color.FromArgb(38, 180, 200, 255), Math.Max(1f, u));
            var keyR = new RectangleF(x + 8f * u, y + 5f * u, 28f * u, 26f * u);
            FillRound(g, keyR, 7f * u, Color.FromArgb(255, 110, 210, 250));
            DrawText(g, key, F("Segoe UI", 12f * u, FontStyle.Bold), Color.FromArgb(255, 8, 15, 38), keyR, StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, title, F("Segoe UI", 11f * u, FontStyle.Bold), TextMain,
                new RectangleF(x + 47f * u, y + 2f * u, w * 0.43f, 32f * u), StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, help, F("Segoe UI", 10f * u, FontStyle.Regular), TextSub,
                new RectangleF(x + w * 0.51f, y + 2f * u, w * 0.47f, 32f * u), StringAlignment.Near, StringAlignment.Center, false);
        }

    }
}
