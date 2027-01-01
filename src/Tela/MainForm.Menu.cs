// ============================================================
//  NOAH PLAY - menu inicial: estado, movimento e desenho
//  Aparece depois da abertura, antes da biblioteca. O fundo, as
//  colunas de capas e os cartoes ficam prontos em memoria; cada
//  quadro so cola as pecas. Parado, so as capas e a logo andam, e
//  depois de 30 segundos sem uso tudo descansa.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        enum HomeView { Menu, Settings, Profile }

        const string ItemPlay = "jogar", ItemLibrary = "biblioteca", ItemProfile = "perfil",
            ItemSettings = "config", ItemFeedback = "feedback", ItemExit = "sair";
        const float EnterSeconds = 0.95f, GlideSeconds = 0.6f, LeaveSeconds = 0.42f, PanelSeconds = 0.3f, StageSeconds = 0.34f;
        const float DriftSpeed = 24f;      // capas do fundo: pontos por segundo
        static readonly float RestAfter = WeakPc ? 12f : 30f; // sem uso por este tempo, o menu descansa
        const float WallStart = 0.405f;    // onde comecam as capas, na largura da tela

        // ---------- estado ----------
        bool homeActive;                   // o menu responde aos botoes
        float homeAt = -10f, otherAt = -10f, homeLeaveAt = -1f, homeInputAt;
        string homeItem = ItemLibrary, stageBefore = "";
        float stageAt = -10f, markerY = -1f;
        readonly Dictionary<string, float> itemGlow = new Dictionary<string, float>();
        readonly List<KeyValuePair<string, RectangleF>> itemHits = new List<KeyValuePair<string, RectangleF>>();
        RectangleF homePlateRect = RectangleF.Empty, profilePlateRect = RectangleF.Empty;
        bool homeFromSplash;
        float wallOffset, wallSpeed = 1f, wallDim = 1f;
        int homeMinute = -1;
        double idleCost;                   // quanto custa um quadro parado (ms)
        bool homeTurn, homeBusy;

        // ---------- pecas prontas ----------
        AssistForm.Canvas homeCanvas, homeBack, wallVeil, homeTop, homeOther, bigLogo, smallLogo;
        AssistForm.Canvas[] wallColumns;
        bool[] wallReady;
        int wallRows, tilePitch, wallTileW, wallTileH, warmTick;
        Frame homeBackFrom;
        string homeTopKey = "";
        class StageCard { public string Look; public AssistForm.Canvas Image; }
        readonly Dictionary<string, StageCard> stageCards = new Dictionary<string, StageCard>();

        bool HomeOn { get { return homeActive && launching == null && !splashActive; } }
        bool HomeOnScreen { get { return !splashActive && launching == null && (homeActive || homeLeaveAt >= 0f); } }

        // ================= abrir e sair =================

        void OpenHome()
        {
            panelFromLibrary = false;
            homeFromSplash = splashFadeAt == time;
            splashFadeAt = -1f;
            homeActive = true;
            homeLeaveAt = -1f;
            homeView = HomeView.Menu;
            panelT = 0f;
            homeAt = homeInputAt = time;
            homeItem = ItemLibrary;
            stageBefore = "";
            stageAt = time;
            markerY = -1f;
            wallDim = 1f;
            itemGlow.Clear();
            itemGlow[homeItem] = 1f;
            screenBuffered = true; // a biblioteca nao redesenha nada enquanto o menu esta aberto
            DisposeCanvas(ref homeOther);
            EnsureHome();
            if (homeFromSplash) PrepareGlide();
            Invalidate();
        }

        void BackToHome()
        {
            Sfx("voltar");
            var library = RenderLibrary();
            OpenHome();
            homeOther = library;
            otherAt = time;
        }

        void LeaveHome()
        {
            EndGlide();
            homeActive = false;
            homeLeaveAt = time;
            homeInputAt = time;
            DisposeCanvas(ref homeOther);
            homeOther = RenderLibrary();
            Invalidate();
        }

        // devolve a tela para a biblioteca (ou para a abertura de um jogo) e libera a memoria.
        // Indo para a biblioteca, as colunas de capas ficam: voltar ao menu e na hora.
        void CloseHome(bool keepWall = false)
        {
            homeActive = false;
            homeLeaveAt = -1f;
            homeView = HomeView.Menu;
            nickEdit = null;
            DisposeHome(keepWall);
            Invalidate();
        }

        AssistForm.Canvas RenderLibrary()
        {
            var picture = new AssistForm.Canvas(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
            EnsureSceneCache();
            using (Graphics g = Graphics.FromImage(picture.Bmp)) { Blit(g, fullCache.Bmp, 0, 0); PaintScene(g); }
            return picture;
        }

        static void DisposeCanvas(ref AssistForm.Canvas c)
        {
            if (c != null) c.Dispose();
            c = null;
        }

        void DisposeHome(bool keepWall = false)
        {
            EndGlide();
            focusSnap = true;
            DisposeCanvas(ref homeCanvas); DisposeCanvas(ref homeBack); DisposeCanvas(ref wallVeil);
            DisposeCanvas(ref homeTop); DisposeCanvas(ref homeOther); DisposeCanvas(ref panelCanvas);
            if (!keepWall)
            {
                if (wallColumns != null) foreach (var c in wallColumns) c.Dispose();
                wallColumns = null;
            }
            homeBackFrom = null;
            homeTopKey = "";
            foreach (StageCard card in stageCards.Values) card.Image.Dispose();
            stageCards.Clear();
        }

        // ================= itens =================

        Game LastGame()
        {
            Game last = null;
            foreach (Game g in allGames) if (g.LastPlayed > 0 && (last == null || g.LastPlayed > last.LastPlayed)) last = g;
            return last;
        }

        List<string> HomeItems()
        {
            var list = new List<string>();
            if (LastGame() != null) list.Add(ItemPlay);
            list.AddRange(new string[] { ItemLibrary, ItemProfile, ItemSettings, ItemFeedback, ItemExit });
            return list;
        }

        static string ItemTitle(string item)
        {
            switch (item)
            {
                case ItemPlay: return "Continuar";
                case ItemLibrary: return "Biblioteca";
                case ItemProfile: return "Perfil";
                case ItemSettings: return "Configurações";
                case ItemFeedback: return "Feedback";
                default: return "Sair";
            }
        }

        string ItemHint(string item)
        {
            switch (item)
            {
                case ItemPlay: { Game g = LastGame(); return g != null ? g.Title : ""; }
                case ItemLibrary:
                    if (allGames.Count == 0) return scanning ? "Procurando seus jogos..." : "Nenhum jogo encontrado ainda";
                    return allGames.Count == 1 ? "1 jogo neste PC" : allGames.Count + " jogos neste PC";
                case ItemProfile: return config.Nick.Length > 0 ? config.Nick : "Escolha sua foto e seu nick";
                case ItemSettings: return "Som, aparência, tela e TV";
                case ItemFeedback: return "Conte o que achou do Noah";
                default: return "Fechar o Noah Play";
            }
        }

        void SelectItem(string item, bool sound)
        {
            homeInputAt = time;
            if (item == homeItem) return;
            stageBefore = homeItem;
            homeItem = item;
            stageAt = time;
            if (sound) Sfx("mover");
            Invalidate();
        }

        void PressItem()
        {
            homeInputAt = time;
            switch (homeItem)
            {
                case ItemPlay:
                    Game last = LastGame();
                    if (last == null) return;
                    CloseHome();
                    StartGame(last);
                    break;
                case ItemLibrary: Sfx("confirmar"); LeaveHome(); break;
                case ItemProfile: OpenPanel(HomeView.Profile); break;
                case ItemSettings: OpenPanel(HomeView.Settings); break;
                case ItemFeedback: OpenFeedback(); break;
                default: exitConfirm = true; Sfx("aviso"); break;
            }
            Invalidate();
        }

        // ================= botoes, teclado e mouse =================

        void HomeButton(Pad.Btn b)
        {
            homeInputAt = time;
            if (homeView != HomeView.Menu) { PanelButton(b); return; }
            var items = HomeItems();
            int at = Math.Max(0, items.IndexOf(homeItem));
            switch (b)
            {
                case Pad.Btn.Up: SelectItem(items[(at + items.Count - 1) % items.Count], true); break;
                case Pad.Btn.Down: SelectItem(items[(at + 1) % items.Count], true); break;
                case Pad.Btn.A: PressItem(); break;
                case Pad.Btn.B: case Pad.Btn.Back: exitConfirm = true; Sfx("aviso"); break;
                case Pad.Btn.Start: sunshineOn = DetectSunshine(); manualPage = -1; showHelp = true; Sfx("confirmar"); break;
            }
        }

        // Teclas que o menu trata antes das demais. Devolve true quando ja resolveu.
        bool HomeKey(KeyEventArgs e)
        {
            homeInputAt = time;
            if (NickEditing) return NickKey(e);
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.F3) OpenSettings(TabLook);
            else if (e.KeyCode == Keys.F4) OpenSettings(TabScreen);
            else if (e.KeyCode != Keys.F6) { e.SuppressKeyPress = false; return false; }
            return true;
        }

        void HomeMouseMove(Point p)
        {
            homeInputAt = time;
            if (homeView != HomeView.Menu) { PanelMouseMove(p); return; }
            foreach (var hit in itemHits) if (hit.Value.Contains(p)) { SelectItem(hit.Key, true); return; }
        }

        void HomeMouseDown(MouseEventArgs e)
        {
            homeInputAt = time;
            if (e.Button != MouseButtons.Left) return;
            if (homeView != HomeView.Menu && PanelMouseDown(e.Location)) return;
            foreach (var hit in itemHits)
                if (hit.Value.Contains(e.Location))
                {
                    if (homeView != HomeView.Menu)
                    {
                        panelFromLibrary = false;
                        // com o painel aberto, clicar em outro item fecha o painel e mostra o item
                        ClosePanel(true);
                        SelectItem(hit.Key, false);
                        return;
                    }
                    SelectItem(hit.Key, false);
                    PressItem();
                    return;
                }
            if (homePlateRect.Contains(e.Location)) { SelectItem(ItemProfile, false); OpenPanel(HomeView.Profile); return; }
            if (homeView == HomeView.Menu && StageRect().Contains(e.Location) && homeItem != ItemExit) PressItem();
        }

        void HomeWheel(int dir)
        {
            homeInputAt = time;
            if (homeView != HomeView.Menu) PanelWheel(dir);
            else HomeButton(dir < 0 ? Pad.Btn.Up : Pad.Btn.Down);
            Invalidate();
        }

        // ================= movimento =================

        static bool Near(ref float value, float target, float step, float close = 0.003f)
        {
            float d = target - value;
            if (Math.Abs(d) < close) { value = target; return false; }
            value += d * step;
            return true;
        }

        static float Ease(float t)
        {
            t = 1f - Clamp01(t);
            return 1f - t * t * t;
        }

        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

        void TickHome(float dt)
        {
            screenBuffered = true;
            if (homeLeaveAt >= 0f && time - homeLeaveAt >= LeaveSeconds) { CloseHome(true); return; }
            EnsureHome();
            float step = 1f - (float)Math.Exp(-dt * 14f);
            bool leaving = homeLeaveAt >= 0f, covered = showHelp || exitConfirm || UpdateOnScreen;
            bool moving = leaving || time - homeAt < EnterSeconds || time - stageAt < StageSeconds;
            if (homeFromSplash && time - homeAt >= GlideSeconds) EndGlide();
            moving |= homeOther != null || updateRunning; // a barra da atualizacao anda o tempo todo
            if (homeOther != null && !leaving && time - otherAt >= LeaveSeconds) DisposeCanvas(ref homeOther);

            foreach (string item in HomeItems())
            {
                float glow;
                itemGlow.TryGetValue(item, out glow);
                if (Near(ref glow, item == homeItem ? 1f : 0f, step)) moving = true;
                itemGlow[item] = glow;
            }
            float dim = homeView != HomeView.Menu ? 0.9f : homeItem == ItemLibrary ? 0f : homeItem == ItemExit || homeItem == ItemPlay ? 0.84f : 0.72f;
            moving |= Near(ref wallDim, dim, 1f - (float)Math.Exp(-dt * 7f));

            bool rest = covered || homeView != HomeView.Menu || !Focused || time - homeInputAt > RestAfter;
            if (!homeFromSplash && !rest) HoldLogo(false);
            Near(ref wallSpeed, leaving ? 26f : rest ? 0f : 1f, 1f - (float)Math.Exp(-dt * (leaving ? 9f : 3f)));
            wallOffset += dt * DriftSpeed * U * wallSpeed;

            bool panelMoving = StepPanel(dt, step);
            bool news = !moving && WarmStep();   // capas que chegaram agora
            bool toast = toastText.Length > 0;
            int minute = DateTime.Now.Minute;
            bool busy = moving || toast || minute != homeMinute || (panelMoving && panelT < 1f);
            // um quadro a mais no fim, para nada ficar pela metade (ex.: aviso sumindo)
            if (busy || homeBusy)
            {
                homeBusy = busy;
                homeMinute = minute;
                timer.Interval = ActiveInterval;
                base.Invalidate();
                return;
            }
            if (panelMoving) { timer.Interval = ActiveInterval; base.Invalidate(Rectangle.Round(PanelRect())); return; }
            if (!Focused) { timer.Interval = HiddenInterval; return; }
            // sem uso: tudo para e o menu nao gasta nada, ate o proximo botao ou o mouse
            bool asleep = time - homeInputAt > RestAfter + 1f;
            HoldLogo(asleep);
            timer.Interval = asleep ? IdleInterval : LogoInterval;
            if (asleep) { if (news) base.Invalidate(); return; }
            if (covered) { if (news) base.Invalidate(); return; }
            // dois pedacos separados: o texto no meio deles nao precisa ser refeito
            // e, em PC mais fraco, um de cada vez, para o menu nunca pesar
            bool walls = wallSpeed > 0f || news, turns = walls && (WeakPc || idleCost > 9.0);
            homeTurn = !homeTurn;
            double began = frameClock.Elapsed.TotalMilliseconds;
            if (walls && (!turns || homeTurn)) { base.Invalidate(WallRect()); Update(); }
            if (NickEditing && CaretOn != caretShown) { base.Invalidate(Rectangle.Round(PanelRect())); Update(); }
            if (!turns || !homeTurn) { base.Invalidate(HomeLogoArea()); Update(); }
            double cost = frameClock.Elapsed.TotalMilliseconds - began;
            idleCost += ((turns ? cost * 2.0 : cost) - idleCost) * 0.1;
        }

        // ================= preparo das pecas =================

        // durante a abertura, monta uma peca por vez, para o menu surgir pronto
        void WarmHome()
        {
            if (!config.HomeMenu || ++warmTick % 2 != 0) return;
            try { WarmStep(); } catch (Exception ex) { Log.Error("preparar menu inicial", ex); }
        }

        Rectangle WallRect()
        {
            int x = (int)(W * WallStart);
            return new Rectangle(x, 0, ClientSize.Width - x, ClientSize.Height);
        }

        // Prepara no maximo uma peca. Devolve true quando preparou alguma.
        bool WarmStep()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 8 || h < 8) return false;
            if (homeBack == null || homeBack.Width != w || homeBack.Height != h || homeBackFrom == null || homeBackFrom != bgCache)
            {
                BuildHomeBack(w, h);
                return true;
            }
            if (wallColumns == null) { BuildWall(h); return true; }
            for (int i = 0; i < wallReady.Length; i++) if (!wallReady[i] && DrawWallTile(i)) return true;
            return WarmAvatar();
        }

        void EnsureHome()
        {
            int w = Math.Max(8, ClientSize.Width), h = Math.Max(8, ClientSize.Height);
            if (homeCanvas != null && (homeCanvas.Width != w || homeCanvas.Height != h)) DisposeHome();
            if (homeCanvas == null) homeCanvas = new AssistForm.Canvas(w, h);
            if (homeBack == null || homeBackFrom == null || homeBackFrom != bgCache) BuildHomeBack(w, h);
            if (wallColumns == null) BuildWall(h);
        }

        void BuildHomeBack(int w, int h)
        {
            EnsureBgCache(w, h);
            if (homeBack != null && (homeBack.Width != w || homeBack.Height != h)) DisposeHome();
            if (homeBack == null) homeBack = new AssistForm.Canvas(w, h);
            using (Graphics g = Graphics.FromImage(homeBack.Bmp))
            {
                g.Clear(Color.FromArgb(10, 16, 29));
                Blit(g, bgCache.Bmp, 0, 0);
                if (visitorUnder != null) g.DrawImageUnscaled(visitorUnder, visitorAt.X, visitorAt.Y);
            }
            homeBackFrom = bgCache;
            BuildVeil();
        }

        // o proprio fundo, que vai ficando transparente para a direita: as capas surgem dele sem corte
        void BuildVeil()
        {
            Rectangle r = WallRect();
            DisposeCanvas(ref wallVeil);
            wallVeil = new AssistForm.Canvas(r.Width, r.Height);
            var from = homeBack.Bmp.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            var to = wallVeil.Bmp.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var line = new byte[r.Width * 4];
            var across = new float[r.Width];
            for (int x = 0; x < r.Width; x++) across[x] = Smooth(x / (r.Width * 0.62f));
            for (int y = 0; y < r.Height; y++)
            {
                Marshal.Copy(new IntPtr(from.Scan0.ToInt64() + (long)y * from.Stride), line, 0, line.Length);
                float down = Math.Min(0.22f + 0.78f * Smooth(y / (r.Height * 0.24f)), Smooth((r.Height - y) / (r.Height * 0.26f)));
                for (int x = 0; x < r.Width; x++)
                {
                    int a = 256 - (int)(236f * across[x] * down), i = x * 4;
                    line[i] = (byte)(line[i] * a >> 8);
                    line[i + 1] = (byte)(line[i + 1] * a >> 8);
                    line[i + 2] = (byte)(line[i + 2] * a >> 8);
                    line[i + 3] = (byte)Math.Min(255, a);
                }
                Marshal.Copy(line, 0, new IntPtr(to.Scan0.ToInt64() + (long)y * to.Stride), line.Length);
            }
            homeBack.Bmp.UnlockBits(from);
            wallVeil.Bmp.UnlockBits(to);
        }

        static float Smooth(float t)
        {
            t = Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        void BuildWall(int h)
        {
            int gap = Math.Max(4, (int)(18f * U));
            wallTileW = Math.Max(24, WallRect().Width / 3 - gap);
            wallTileH = (int)(wallTileW * CoverRatio);
            tilePitch = wallTileH + gap;
            wallRows = h / tilePitch + 2;
            wallColumns = new AssistForm.Canvas[3];
            for (int c = 0; c < 3; c++) wallColumns[c] = new AssistForm.Canvas(wallTileW, wallRows * tilePitch);
            wallReady = new bool[3 * wallRows];
        }

        // Uma capa de uma coluna. Devolve false se a capa ainda nao chegou.
        bool DrawWallTile(int slot)
        {
            int count = allGames.Count;
            if (count == 0) return false;
            int col = slot % 3, row = slot / 3;
            Bitmap art = null;
            for (int k = 0; k < count && art == null; k++)
            {
                art = allGames[(row + col * Math.Max(wallRows, count / 3) + k) % count].Banner as Bitmap;
                if (art == null && artLoading) return false;
            }
            if (art == null) return false;
            try
            {
                using (Bitmap tile = RoundedArt(art, wallTileW, wallTileH, 14f * U))
                using (Graphics g = Graphics.FromImage(wallColumns[col].Bmp)) g.DrawImageUnscaled(tile, 0, row * tilePitch);
            }
            catch { return false; } // capa sendo lida por outra parte do app: tenta no proximo quadro
            wallReady[slot] = true;
            return true;
        }

        static void HomeQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        }

        // imagem preenchendo o retangulo, com os cantos lisos
        static Bitmap RoundedArt(Bitmap art, int w, int h, float rad)
        {
            var result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var plain = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(plain)) { HomeQuality(g); Cover(g, art, new RectangleF(-1f, -1f, w + 2f, h + 2f)); }
                using (Graphics g = Graphics.FromImage(result))
                using (var paint = new TextureBrush(plain, WrapMode.Clamp))
                using (var shape = Round(new RectangleF(0f, 0f, w, h), rad))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(paint, shape);
                }
            }
            return result;
        }

        // ================= logo =================

        RectangleF HomeLogoRect()
        {
            float u = U, h = 318f * u;
            return new RectangleF(100f * u, 62f * u, h * LogoW / LogoH, h);
        }

        // linha da esquerda do menu: onde comeca o N da palavra NOAH (a imagem tem uma sobra ao lado)
        float HomeLine()
        {
            RectangleF logo = HomeLogoRect();
            return logo.X + logo.Width * 30f / 1908f;
        }

        Rectangle HomeLogoArea() { return Rectangle.Round(RectangleF.Inflate(HomeLogoRect(), 16f * U, 16f * U)); }

        RectangleF SplashLogoRect()
        {
            float k = SceneScale(), h = Math.Min(H * 0.72f, W * 0.90f * LogoH / LogoW), w = h * LogoW / LogoH;
            return new RectangleF(W / 2f - w / 2f, Math.Max(12f * k, H / 2f - h / 2f - 58f * k), w, h);
        }

        // da abertura para o menu, a logo encolhe e vai para o canto. Duas fotos dela bastam:
        // refazer a logo em cada tamanho seria pesado
        void PrepareGlide()
        {
            HoldLogo(true);
            bigLogo = LogoPicture(SplashLogoRect());
            smallLogo = LogoPicture(HomeLogoRect());
        }

        AssistForm.Canvas LogoPicture(RectangleF r)
        {
            float room = r.Height * 0.05f;
            var c = new AssistForm.Canvas((int)Math.Ceiling(r.Width + room * 2f), (int)Math.Ceiling(r.Height + room * 2f));
            using (Graphics g = Graphics.FromImage(c.Bmp)) { HomeQuality(g); DrawNoahLogo(g, room + r.Width / 2f, room, r.Height); }
            return c;
        }

        void EndGlide()
        {
            homeFromSplash = false;
            HoldLogo(false);
            DisposeCanvas(ref bigLogo);
            DisposeCanvas(ref smallLogo);
        }

        void DrawHomeLogo(Graphics g)
        {
            RectangleF to = HomeLogoRect();
            if (bigLogo == null) { DrawNoahLogo(g, to.X + to.Width / 2f, to.Y, to.Height); return; }
            RectangleF from = SplashLogoRect();
            float t = Smooth((time - homeAt) / GlideSeconds), h = Lerp(from.Height, to.Height, t);
            float room = h * 0.05f, w = h * LogoW / LogoH;
            var r = new RectangleF(Lerp(from.X, to.X, t) - room, Lerp(from.Y, to.Y, t) - room, w + room * 2f, h + room * 2f);
            GraphicsState state = g.Save();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(t < 0.6f ? bigLogo.Bmp : smallLogo.Bmp, r);
            g.Restore(state);
        }

        // ================= desenho =================

        void PaintHome(Graphics target, Rectangle clip)
        {
            EnsureHome();
            AssistForm.Canvas c = homeCanvas;
            clip.Intersect(new Rectangle(0, 0, c.Width, c.Height));
            if (clip.Width <= 0 || clip.Height <= 0) return;
            float shown = Ease((time - homeAt - 0.1f) / 0.7f);
            float gone = homeLeaveAt >= 0f ? Clamp01((time - homeLeaveAt) / LeaveSeconds) : 0f;
            bool covered = showHelp || exitConfirm;

            c.Put(homeBack, new Rectangle(0, 0, c.Width, c.Height), 0, 0, 1f, clip, true);
            Rectangle wall = WallRect();
            Rectangle wallClip = Rectangle.Intersect(wall, clip);
            float hidden = Math.Max(wallDim, 1f - shown) * (1f - gone);
            if (wallClip.Width > 0 && hidden < 0.995f) DrawWall(c, wall, wallClip, hidden);

            using (Graphics g = Graphics.FromImage(c.Bmp))
            {
                HomeQuality(g);
                g.SetClip(clip);
                if (clip.X < wall.X) DrawHomeItems(g, gone);
                if (HomeLogoArea().IntersectsWith(clip) || bigLogo != null) DrawHomeLogo(g);
                g.Flush(FlushIntention.Sync);

                if (gone < 0.6f)
                {
                    float fade = 1f - Clamp01(gone / 0.4f);
                    DrawTop(c, clip, shown * fade);
                    if (panelT <= 0f) DrawStage(c, clip, fade);
                }
                if (panelT > 0f) DrawPanel(g, c, clip);
                if (covered)
                {
                    if (exitConfirm) DrawExitConfirm(g); else DrawHelp(g);
                    DrawHints(g, GetLayout());
                }
                if (toastText.Length > 0) DrawToast(g, GetLayout());
                DrawUpdate(g);
            }
            if (homeOther != null)
            {
                float alpha = homeLeaveAt >= 0f ? Smooth((gone - 0.35f) / 0.65f) : 1f - Smooth((time - otherAt) / 0.28f);
                c.Put(homeOther, new Rectangle(0, 0, c.Width, c.Height), 0, 0, alpha, clip, true);
            }
            c.ShowOn(target, clip);
        }

        void DrawWall(AssistForm.Canvas c, Rectangle wall, Rectangle clip, float hidden)
        {
            int length = wallRows * tilePitch;
            for (int k = 0; k < 3; k++)
            {
                float travel = (k % 2 == 0 ? wallOffset : -wallOffset) + k * tilePitch * 0.42f;
                int y = (int)Math.Round(travel - (float)Math.Floor(travel / length) * length) - length;
                int x = wall.X + k * wall.Width / 3 + (wall.Width / 3 - wallTileW) / 2;
                for (; y < c.Height; y += length) c.Put(wallColumns[k], new Rectangle(0, 0, wallTileW, length), x, y, 1f, clip, false);
            }
            c.Put(wallVeil, new Rectangle(0, 0, wall.Width, wall.Height), wall.X, wall.Y, 1f, clip, false);
            if (hidden > 0f) c.Put(homeBack, wall, wall.X, wall.Y, hidden, clip, true);
        }

        void DrawHomeItems(Graphics g, float gone)
        {
            float u = U, left = HomeLine(), y = 432f * u, width = W * WallStart - left - 20f * u;
            var items = HomeItems();
            // telas mais baixas que o normal: aperta as linhas para caber
            float room = H - 110f * u - y, squeeze = Math.Min(1f, room / (items.Count * 62f * u + 32f * u));
            float quiet = 1f - 0.62f * Ease(panelT);
            itemHits.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                float glow;
                itemGlow.TryGetValue(items[i], out glow);
                float enter = Ease((time - homeAt - 0.16f - i * 0.05f) / 0.4f), exit = Ease((gone - i * 0.04f) / 0.5f);
                float seen = enter * (1f - exit) * quiet;
                float high = (62f + 32f * glow) * u * squeeze, x = left - 70f * u * (1f - enter) - 90f * u * exit;
                itemHits.Add(new KeyValuePair<string, RectangleF>(items[i], new RectangleF(left - 40f * u, y, width + 40f * u, high)));
                if (glow > 0.01f)
                {
                    // faixa de luz que nasce na borda da tela
                    var band = new RectangleF(0f, y, W * WallStart * 0.92f, high);
                    using (var light = new LinearGradientBrush(new RectangleF(-1f, y, band.Width + 2f, high), A(Accent1, (int)(58 * glow * seen)), A(Accent1, 0), 0f))
                        g.FillRectangle(light, band);
                }
                float size = (float)Math.Round((31f + 9f * glow) * u * squeeze * 2f) / 2f;
                Color ink = Mix(Color.FromArgb(196, 206, 228), Color.White, glow);
                // cada letra tem uma folga propria a esquerda: descontada, todas comecam na mesma linha
                Font title = F("Segoe UI Semibold", size, FontStyle.Regular), hint = FooterFont(19f * u * squeeze);
                DrawText(g, ItemTitle(items[i]), title, A(ink, (int)(255 * seen)),
                    new RectangleF(x - InkLeft(ItemTitle(items[i]), title), y - 7f * u * squeeze, width - 22f * u, 76f * u * squeeze), StringAlignment.Near, StringAlignment.Center, true);
                if (glow > 0.3f)
                    DrawFooterText(g, ItemHint(items[i]), hint, A(Mix(Accent1, Color.White, 0.55f), (int)(255 * seen * (glow - 0.3f) / 0.7f)),
                        new RectangleF(x - InkLeft(ItemHint(items[i]), hint), y + 54f * u * squeeze, width - 24f * u, 28f * u * squeeze), StringAlignment.Near);
                if (items[i] == homeItem)
                {
                    // marcador: desliza de um item para o outro
                    float at = y + high / 2f;
                    markerY = markerY < 0f ? at : markerY + (at - markerY) * 0.34f;
                    if (Math.Abs(at - markerY) < 0.6f) markerY = at;
                    float half = 30f * u * squeeze;
                    using (var bar = new GraphicsPath())
                    {
                        bar.AddLine(left - 24f * u, markerY - half, left - 24f * u, markerY + half);
                        if (seen > 0.05f && quiet > 0.9f && exit < 0.05f) PaintNeonTube(g, bar, RectangleF.Empty, 1.5f * u, Accent1);
                        else StrokeNeon(g, bar, A(Accent1, (int)(255 * seen)), 3f * u);
                    }
                }
                y += high;
            }
            if (showHelp || exitConfirm || gone > 0.05f) return;
            KeyHint[] hints = homeView == HomeView.Menu
                ? new KeyHint[] { new KeyHint("A", "Enter", "Escolher"), new KeyHint("B", "Esc", "Sair"), new KeyHint("Start", "H", "Ajuda") }
                : PanelHints();
            float total = -HintGap * u;
            foreach (KeyHint h in hints) total += KeyHintWidth(g, h, u) + HintGap * u;
            float s = u * Math.Min(1f, (W * WallStart - left - 10f * u) / total), hx = left;
            foreach (KeyHint h in hints) hx = DrawKeyHint(g, h, hx, H - 50f * u, s);
        }

        // perfil e relogio, no alto a direita
        void DrawTop(AssistForm.Canvas c, Rectangle clip, float alpha)
        {
            Rectangle wall = WallRect();
            var area = new Rectangle(wall.X, 0, wall.Width, (int)(124f * U));
            if (!area.IntersectsWith(clip)) return;
            string key = area + "|" + DateTime.Now.ToString("ddHHmm") + "|" + config.Nick + "|" + config.Avatar + "|" + Accent1.ToArgb() + "|" + batteryShown;
            if (homeTop == null || key != homeTopKey)
            {
                DisposeCanvas(ref homeTop);
                homeTop = new AssistForm.Canvas(area.Width, area.Height);
                homeTopKey = key;
                using (Graphics g = Graphics.FromImage(homeTop.Bmp))
                {
                    HomeQuality(g);
                    float left = DrawClock(g, area.Width - 56f * U, 40f * U);
                    homePlateRect = DrawProfilePlate(g, left - 28f * U, 40f * U, true);
                    if (pad.Connected && batteryShown >= 0)
                        DrawBatteryChip(g, F("Segoe UI", 12.5f * U, FontStyle.Bold), homePlateRect.X - 28f * U, 56f * U, 30f * U);
                    homePlateRect.Offset(area.X, area.Y);
                }
            }
            c.Put(homeTop, new Rectangle(0, 0, area.Width, area.Height), area.X, area.Y, alpha, clip, false);
        }

        // ================= cartao do item selecionado =================

        RectangleF StageRect()
        {
            float u = U, w = 900f * u, h = 640f * u, x = W - 56f * u - w;
            return new RectangleF(x, 138f * u + (H - 216f * u - h) / 2f, w, h);
        }

        // a placa de onde o painel cresce
        RectangleF PlateRect()
        {
            float u = U;
            RectangleF s = StageRect();
            return new RectangleF(s.X + (s.Width - 640f * u) / 2f, s.Y + (s.Height - 440f * u) / 2f, 640f * u, 440f * u);
        }

        void DrawStage(AssistForm.Canvas c, Rectangle clip, float fade)
        {
            float t = time - Math.Max(stageAt, homeAt + 0.25f);
            Rectangle at = Rectangle.Round(StageRect());
            var all = new Rectangle(0, 0, at.Width, at.Height);
            AssistForm.Canvas before = StageImage(stageBefore), now = StageImage(homeItem);
            if (before != null && t < 0.13f) c.Put(before, all, at.X, at.Y, fade * (1f - t / 0.13f), clip, false);
            float e = Ease((t - 0.05f) / (StageSeconds - 0.06f));
            if (now != null && t > 0.05f) c.Put(now, all, at.X + (int)Math.Round(56f * U * (1f - e)), at.Y, fade * e, clip, false);
        }

        string StageLook(string item)
        {
            string look = StageRect() + "|" + Accent1.ToArgb() + "|";
            if (item == ItemPlay)
            {
                Game g = LastGame();
                return g == null ? "" : look + g.Id + "|" + g.LastPlayed + "|" + (g.Banner == null ? 0 : g.Banner.GetHashCode());
            }
            if (item == ItemProfile) return look + config.Nick + "|" + config.Avatar;
            if (item == ItemSettings) return look + Summary();
            return item == ItemFeedback ? look : "";
        }

        AssistForm.Canvas StageImage(string item)
        {
            string look = StageLook(item);
            StageCard card;
            stageCards.TryGetValue(item, out card);
            if (card != null && card.Look == look) return card.Image;
            if (card != null) { card.Image.Dispose(); stageCards.Remove(item); }
            if (look.Length == 0) return null;
            Rectangle r = Rectangle.Round(StageRect());
            card = new StageCard { Look = look, Image = new AssistForm.Canvas(r.Width, r.Height) };
            using (Graphics g = Graphics.FromImage(card.Image.Bmp))
            {
                HomeQuality(g);
                g.TranslateTransform(-r.X, -r.Y);
                if (item == ItemPlay) DrawStagePlay(g, LastGame());
                else
                {
                    DrawPanelBox(g, PlateRect(), 28f * U, Accent1);
                    if (item == ItemProfile) DrawStageProfile(g, PlateRect());
                    else if (item == ItemSettings) DrawStageSettings(g, PlateRect());
                    else DrawStageFeedback(g, PlateRect());
                }
            }
            stageCards[item] = card;
            return card.Image;
        }

        void DrawStagePlay(Graphics g, Game game)
        {
            float u = U;
            RectangleF s = StageRect();
            float w = 820f * u, h = w * CoverRatio;
            var r = new RectangleF(s.X + (s.Width - w) / 2f, s.Y + 30f * u, w, h);
            for (int k = 8; k >= 1; k--) FillRound(g, new RectangleF(r.X - k * 2.4f * u, r.Y - k * 2.4f * u + 8f * u, r.Width + k * 4.8f * u, r.Height + k * 4.8f * u), (22f + k * 2.4f) * u, Color.FromArgb(17, 0, 0, 0));
            for (int k = 6; k >= 1; k--) FillRound(g, RectangleF.Inflate(r, k * 2f * u, k * 2f * u), (22f + k * 2f) * u, A(Accent1, 13));
            if (game.Banner is Bitmap)
            {
                try { using (Bitmap art = RoundedArt((Bitmap)game.Banner, (int)r.Width, (int)r.Height, 22f * u)) g.DrawImageUnscaled(art, (int)r.X, (int)r.Y); }
                catch { FillRound(g, r, 22f * u, Color.FromArgb(24, 34, 54)); }
            }
            else FillRound(g, r, 22f * u, Color.FromArgb(24, 34, 54));
            using (var path = Round(r, 22f * u))
            using (var light = new LinearGradientBrush(RectangleF.Inflate(r, 3f, 3f), Mix(Accent1, Color.White, 0.5f), A(Accent1, 90), 90f))
            using (var pen = new Pen(light, 2.4f * u)) g.DrawPath(pen, path);
            string when = FormatLastPlayed(game.LastPlayed);
            string info = game.Source + "    Última vez: " + when + (game.PlayCount > 1 ? "    Aberto " + game.PlayCount + " vezes" : "");
            DrawText(g, game.Title, F("Segoe UI", 34f * u, FontStyle.Bold), TextMain, new RectangleF(r.X + 4f * u, r.Bottom + 17f * u, r.Width - 8f * u, 60f * u), StringAlignment.Near, StringAlignment.Center, true);
            DrawFooterText(g, info, FooterFont(19f * u), FooterColor, new RectangleF(r.X + 5f * u, r.Bottom + 72f * u, r.Width - 10f * u, 30f * u), StringAlignment.Near);
        }

        void DrawStageProfile(Graphics g, RectangleF p)
        {
            float u = U, d = 216f * u, cx = p.X + p.Width / 2f;
            DrawAvatar(g, config.Avatar, new RectangleF(cx - d / 2f, p.Y + 44f * u, d, d), true);
            DrawText(g, config.Nick.Length > 0 ? config.Nick : "Seu nick aqui", F("Segoe UI", 38f * u, FontStyle.Bold), TextMain,
                new RectangleF(p.X + 24f * u, p.Y + 278f * u, p.Width - 48f * u, 64f * u), StringAlignment.Center, StringAlignment.Center, true);
            DrawFooterText(g, config.Nick.Length > 0 ? "Trocar foto ou nick" : "Escolha sua foto e seu nick", FooterFont(19f * u), FooterColor,
                new RectangleF(p.X + 24f * u, p.Y + 344f * u, p.Width - 48f * u, 30f * u), StringAlignment.Center);
        }

        void DrawStageSettings(Graphics g, RectangleF p)
        {
            float u = U, y = p.Y + 42f * u;
            foreach (string line in Summary().Split('\n'))
            {
                string[] part = line.Split('\t');
                DrawText(g, part[0], F("Segoe UI", 23f * u, FontStyle.Regular), TextSub, new RectangleF(p.X + 52f * u, y, 220f * u, 60f * u), StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, part[1], F("Segoe UI Semibold", 25f * u, FontStyle.Regular), TextMain, new RectangleF(p.X + 262f * u, y, p.Width - 314f * u, 60f * u), StringAlignment.Far, StringAlignment.Center, true);
                y += 89f * u;
            }
        }

        void DrawStageFeedback(Graphics g, RectangleF p)
        {
            float u = U;
            DrawText(g, "Sua opinião muda o Noah", F("Segoe UI", 36f * u, FontStyle.Bold), TextMain, new RectangleF(p.X + 30f * u, p.Y + 112f * u, p.Width - 60f * u, 64f * u), StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, "Um defeito, uma ideia ou algo de que você gostou. Tudo ajuda a decidir o que vem a seguir.", F("Segoe UI", 23f * u, FontStyle.Regular), FooterColor,
                new RectangleF(p.X + 70f * u, p.Y + 190f * u, p.Width - 140f * u, 110f * u), StringAlignment.Center, StringAlignment.Near, false);
        }
    }
}
