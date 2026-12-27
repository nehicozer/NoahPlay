// ============================================================
//  NOAH PLAY - janela principal: logica, entrada e navegacao
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm : Form
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint bufferLength);
        const int ShowNormal = 9;

        class Hit { public RectangleF Rect; public int Index; public string Category = ""; }
        struct Star { public float X, Y, R, A, Ph, Sp; }

        AppConfig config;
        List<Game> allGames = new List<Game>();
        List<Game> viewGames = new List<Game>();
        List<string> categories = new List<string>();
        string category = "Todos";
        int selected = 0;
        bool scanning = false;
        bool artLoading = false;
        bool showHelp = false;
        bool exitConfirm = false;
        Game launching = null;
        Game pendingGame;
        class LaunchSession
        {
            public volatile bool Cancelled;
            public volatile string[] Names;      // nomes de g.Watch (deteccao confiavel)
            public volatile int[] ExtraPids = new int[0]; // processos aceitos pelo titulo (exe dentro de g.Dir)
            public HashSet<int> Existing = new HashSet<int>();
        }
        volatile LaunchSession launchSession;

        static string[] WatchNames(Game g)
        {
            string[] names = (g.Watch ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < names.Length; i++) names[i] = names[i].Trim();
            if (names.Length == 0 && g.LaunchMode == 0 && !string.IsNullOrEmpty(g.Exe))
                names = new string[] { Path.GetFileNameWithoutExtension(g.Exe) };
            return names;
        }

        void CancelLaunch()
        {
            LaunchSession session = launchSession;
            if (session == null || launching == null || launchPresented) return;
            Game game = launching;
            session.Cancelled = true;
            launching = null;
            pendingGame = null;
            TopMost = true;
            WindowState = FormWindowState.Maximized;
            Activate();
            Toast("Abertura cancelada. Tentando fechar o jogo, se ele aparecer.");
            Invalidate();
            Thread cleanup = new Thread(delegate()
            {
                DateTime until = DateTime.UtcNow.AddSeconds(45);
                var requested = new HashSet<int>();
                while (DateTime.UtcNow < until && launchSession == session)
                {
                    foreach (string name in session.Names)
                    {
                        try
                        {
                            foreach (Process p in Process.GetProcessesByName(name))
                            {
                                using (p)
                                {
                                    try
                                    {
                                        if (!session.Existing.Contains(p.Id) && !requested.Contains(p.Id) && p.MainWindowHandle != IntPtr.Zero)
                                        {
                                            if (p.CloseMainWindow()) requested.Add(p.Id);
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                    }
                    foreach (int pid in session.ExtraPids)
                    {
                        try
                        {
                            using (Process p = Process.GetProcessById(pid))
                            {
                                if (session.Existing.Contains(p.Id) || requested.Contains(p.Id)) continue;
                                // encontrado pelo titulo: so fecha se o caminho ainda puder ser lido e estiver em g.Dir
                                if (!IsApprovedGameProcess(game, p.Id)) continue;
                                if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow()) requested.Add(p.Id);
                            }
                        }
                        catch { }
                    }
                    Thread.Sleep(500);
                }
            });
            cleanup.IsBackground = true;
            cleanup.Start();
        }
        DateTime launchStartedUtc;
        bool launchReady;
        bool handoffWaiting;
        bool launchPresented;
        bool closingGame;
        readonly Dictionary<string, double> launchDurations = new Dictionary<string, double>();

        // Sem uma API do launcher, o tempo decorrido fornece apenas uma estimativa.
        float LaunchProgress()
        {
            if (launchReady) return 1f;
            double expected = 25;
            double previous;
            if (launching != null && launchDurations.TryGetValue(launching.Id, out previous))
                expected = Math.Max(3, previous);
            double elapsed = Math.Max(0, (DateTime.UtcNow - launchStartedUtc).TotalSeconds);
            return (float)Math.Min(0.90, 0.90 * elapsed / expected);
        }
        System.Windows.Forms.Timer timer;
        System.Windows.Forms.Timer padTimer;
        Pad pad;
        bool padWasConnected = false;
        bool sunshineOn = false;
        float scrollY = 0, scrollTarget = 0;
        float time = 0;
        string toastText = "";
        float toastUntil = 0;
        float lastMouseMove = -100;
        Point lastMousePos = Point.Empty;
        bool mousePosInit = false;
        bool cursorHidden = false;
        long lastClickTicks = 0;
        readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>();
        readonly List<Hit> tileHits = new List<Hit>();
        readonly List<Hit> tabHits = new List<Hit>();
        RectangleF playButtonRect = RectangleF.Empty;
        RectangleF confirmYesRect = RectangleF.Empty;
        Star[] stars;

        float W { get { return ClientSize.Width; } }
        float H { get { return ClientSize.Height; } }
        float uOverride = 0f;
        float U { get { return uOverride > 0f ? uOverride : Math.Max(0.38f, Math.Min(4.0f, Math.Min(ClientSize.Width / 1920f, ClientSize.Height / 1080f))); } }

        class LayoutInfo
        {
            public RectangleF Header, Tabs, Grid, Detail, Hints;
            public int Cols, TileW, TileH;
            public float GapX, GapY, Margin;
        }

        // ================= inicializacao =================

        public MainForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            LoadSkin();
            config = AppConfig.Load();
            LoadChatStore();
            try { Directory.CreateDirectory(config.CustomDir); } catch { }
            category = string.IsNullOrEmpty(config.LastCategory) ? "Todos" : config.LastCategory;
            Scanner.ProbeDrives();
            Scanner.FindRiot();
            sunshineOn = DetectSunshine();

            Text = "Noah Play";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = PreferredScreen().Bounds;
            BackColor = Color.Black;
            KeyPreview = true;
            // o desenho e feito em buffer proprio no OnPaint: parado, so as estrelas sao
            // repintadas direto na tela; animacoes usam um quadro inteiro em memoria
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            TopMost = true;

            var rnd = new Random(1337);
            stars = new Star[150];
            for (int i = 0; i < stars.Length; i++)
            {
                Star s;
                s.X = (float)rnd.NextDouble();
                s.Y = (float)rnd.NextDouble();
                s.R = 0.8f + (float)rnd.NextDouble() * 1.7f;
                s.A = 26f + (float)rnd.NextDouble() * 95f;
                s.Ph = (float)(rnd.NextDouble() * 6.28);
                s.Sp = 0.4f + (float)rnd.NextDouble() * 1.3f;
                stars[i] = s;
            }

            pad = new Pad();
            lastMousePos = Cursor.Position;
            mousePosInit = true;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 33;
            timer.Tick += OnTick;
            lastFrameMs = frameClock.Elapsed.TotalMilliseconds;
            timer.Start();
            // o controle e lido em um timer proprio (30 Hz) para nao depender do timer de desenho
            padTimer = new System.Windows.Forms.Timer();
            padTimer.Interval = PadFast;
            padTimer.Tick += OnPadTick;
            padTimer.Start();

            splashArt = WebArt.LoadThumbs(); // o W ja abre com as capas

            // abre rapido com o cache e atualiza em seguida
            var cached = config.LoadCache();
            if (cached.Count > 0)
            {
                allGames = cached;
                foreach (var g in cached) ApplyConfigToGame(g);
                RebuildCategories(string.IsNullOrEmpty(config.LastSelected) ? null : config.LastSelected);
                PreloadArt(cached);
            }
            RefreshLibrary();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            appStart = DateTime.Now;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            Activate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            idleOnlyFrame = false;
            chatOnlyFrame = false;
            ClearBackdropCaches();
            ClearFonts();
            LayoutChatInput();
            try { UpdateScrollTarget(GetLayout()); } catch { }
            Invalidate();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            ShowCursorNow();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            // ignora o "mouse parado": so troca a selecao quando o mouse se mexer de verdade
            lastMousePos = Cursor.Position;
            mousePosInit = true;
            lastFrameMs = frameClock.Elapsed.TotalMilliseconds;
            if (chatOpen) { LayoutChatInput(); FocusChatInput(); }
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            config.LastCategory = category;
            config.LastSelected = Current != null ? Current.Id : "";
            config.Save();
            SaveChatStore();
            DisposePaintBuffer();
            ClearBackdropCaches();
            try { if (timer != null) timer.Stop(); if (padTimer != null) padTimer.Stop(); } catch { }
            try { if (chatInput != null) { chatInput.Dispose(); chatInput = null; } } catch { }
            ShowCursorNow();
            base.OnFormClosing(e);
        }

        Game Current { get { return (selected >= 0 && selected < viewGames.Count) ? viewGames[selected] : null; } }

        static bool DetectSunshine()
        {
            try { return Process.GetProcessesByName("sunshine").Length > 0 || Process.GetProcessesByName("sunshinesvc").Length > 0; }
            catch { return false; }
        }

        List<string> LocalIPs()
        {
            var list = new List<string>();
            try
            {
                foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()))
                {
                    if (ip.AddressFamily != AddressFamily.InterNetwork) continue;
                    string s = ip.ToString();
                    if (s.StartsWith("127.") || s.StartsWith("169.254.")) continue;
                    if (!list.Contains(s)) list.Add(s);
                }
            }
            catch { }
            return list;
        }

        void Ui(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { }
        }

        void Toast(string msg)
        {
            toastText = msg ?? "";
            toastStart = time;
            toastUntil = time + 3.4f;
        }

        void ShowCursorNow()
        {
            if (cursorHidden)
            {
                try { Cursor.Show(); } catch { }
                cursorHidden = false;
            }
        }

        // ================= biblioteca =================

        void ApplyConfigToGame(Game g)
        {
            bool fav;
            g.Favorite = config.Favorites.TryGetValue(g.Id, out fav) && fav;
            int pc;
            g.PlayCount = config.Plays.TryGetValue(g.Id, out pc) ? pc : 0;
            long lp;
            g.LastPlayed = config.LastPlayed.TryGetValue(g.Id, out lp) ? lp : 0;
        }

        void RefreshLibrary()
        {
            if (scanning) return;
            scanning = true;
            artLoading = false;
            // jogos ja carregados: as capas sao reaproveitadas, sem piscar nem decodificar de novo
            var old = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in allGames) old[o.Id] = o;
            Thread t = new Thread(delegate()
            {
                List<Game> list;
                try { list = Scanner.Scan(); } catch { list = new List<Game>(); }
                bool firstTime = old.Count == 0;
                if (firstTime) Ui(delegate { ApplyScan(list); });
                try
                {
                    int n = 0;
                    foreach (var g in list)
                    {
                        Game o;
                        if (old.TryGetValue(g.Id, out o))
                        {
                            if (o.BannerPath == g.BannerPath) g.Banner = o.Banner;
                            if (o.LogoPath == g.LogoPath) g.Logo = o.Logo;
                            if (o.IconPng == g.IconPng && o.IconExe == g.IconExe) g.Icon = o.Icon;
                        }
                        Scanner.LoadArt(g);
                        if (firstTime && ++n % 8 == 0) Ui(delegate { sceneArtEpoch++; Invalidate(); });
                    }
                }
                catch { }
                if (!firstTime) Ui(delegate { ApplyScan(list); });
                try { config.SaveCache(list); } catch { }
                Ui(delegate
                {
                    scanning = false; artLoading = false;
                    sceneArtEpoch++;
                    Invalidate();
                    Toast("Biblioteca atualizada: " + list.Count + (list.Count == 1 ? " jogo" : " jogos"));
                });
                DownloadArt(list);
                WebArt.SaveThumbs(list);
            });
            t.IsBackground = true;
            t.Start();
            Invalidate();
        }

        // capas da internet, em segundo plano: cada uma aparece assim que chega
        void DownloadArt(List<Game> list)
        {
            bool any = false;
            foreach (var item in list)
            {
                Game g = item;
                if (!WebArt.Download(g)) continue;
                any = true;
                var found = new Game { Id = g.Id, Title = g.Title };
                WebArt.ApplyCached(found);
                Bitmap art = Scanner.LoadScaled(found.BannerPath, 1280);
                Ui(delegate
                {
                    if (art != null) { g.Banner = art; g.BannerPath = found.BannerPath; g.Logo = null; g.LogoPath = ""; }
                    sceneArtEpoch++;
                    Invalidate();
                });
            }
            if (any) Ui(delegate { if (allGames == list) config.SaveCache(list); });
        }

        void PreloadArt(List<Game> list)
        {
            artLoading = true;
            Thread t = new Thread(delegate()
            {
                try
                {
                    int n = 0;
                    foreach (var g in list)
                    {
                        Scanner.LoadArt(g);
                        if (++n % 8 == 0) Ui(delegate { sceneArtEpoch++; Invalidate(); });
                    }
                }
                catch { }
                Ui(delegate { artLoading = false; sceneArtEpoch++; Invalidate(); });
            });
            t.IsBackground = true;
            t.Start();
        }

        void ApplyScan(List<Game> list)
        {
            string keepId = Current != null ? Current.Id : null;
            allGames = list;
            ClearCardCache();
            foreach (var g in list) ApplyConfigToGame(g);
            config.SaveCache(list);
            sceneArtEpoch++;
            RebuildCategories(keepId);
            Invalidate();
        }

        static int SourceRank(string s)
        {
            switch (s)
            {
                case "Steam": return 1;
                case "Riot": return 2;
                case "Xbox": return 3;
                case "Epic": return 4;
                case "GOG": return 5;
                case "Ubisoft": return 6;
                default: return 7;
            }
        }

        void RebuildCategories(string preferredId)
        {
            var srcSet = new HashSet<string>();
            foreach (var g in allGames) srcSet.Add(g.Source);
            categories.Clear();
            categories.Add("Todos");
            categories.Add("Favoritos");
            string[] order = { "Steam", "Riot", "Xbox", "Epic", "GOG", "Ubisoft", "PC" };
            foreach (var s in order) if (srcSet.Contains(s)) categories.Add(s);
            if (!categories.Contains(category)) category = "Todos";
            RebuildView(preferredId);
        }

        void SortView()
        {
            bool favFirst = category != "Favoritos";
            viewGames.Sort(delegate(Game a, Game b)
            {
                if (favFirst && a.Favorite != b.Favorite) return a.Favorite ? -1 : 1;
                int sa = SourceRank(a.Source), sb = SourceRank(b.Source);
                if (sa != sb) return sa.CompareTo(sb);
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        void RebuildView(string keepId)
        {
            if (keepId == null && Current != null) keepId = Current.Id;
            viewGames.Clear();
            foreach (var g in allGames)
            {
                if (category == "Favoritos") { if (g.Favorite) viewGames.Add(g); }
                else if (category == "Todos" || g.Source == category) viewGames.Add(g);
            }
            SortView();
            selected = 0;
            if (!string.IsNullOrEmpty(keepId))
                for (int i = 0; i < viewGames.Count; i++) if (viewGames[i].Id == keepId) { selected = i; break; }
            scrollY = 0; scrollTarget = 0;
            UpdateScrollTarget(GetLayout());
            scrollY = scrollTarget;
            Invalidate();
        }

        void SetCategory(string cat)
        {
            if (!categories.Contains(cat) || cat == category) return;
            category = cat;
            config.LastCategory = category;
            RebuildView(null);
            Toast(category + " - " + viewGames.Count + (viewGames.Count == 1 ? " jogo" : " jogos"));
        }

        void CycleCategory(int dir)
        {
            if (categories.Count == 0) return;
            int idx = categories.IndexOf(category);
            if (idx < 0) idx = 0;
            idx = (idx + dir + categories.Count) % categories.Count;
            SetCategory(categories[idx]);
        }

        void ToggleFavorite()
        {
            Game g = Current;
            if (g == null) return;
            g.Favorite = !g.Favorite;
            if (g.Favorite) { config.Favorites[g.Id] = true; Toast("Favorito: " + g.Title); }
            else { config.Favorites.Remove(g.Id); Toast("Saiu dos favoritos: " + g.Title); }
            config.Save();
            RebuildView(g.Id);
            Invalidate();
        }

        // ================= navegacao =================

        LayoutInfo GetLayout()
        {
            float w = W, h = H, u = U;
            var l = new LayoutInfo();
            l.Margin = 56f * u;
            float contentTop = 176f * u;
            float hintH = 46f * u;
            float contentBottom = h - hintH - 18f * u;
            float detailW = Math.Max(380f * u, Math.Min(w * 0.315f, 660f * u));
            float gap = 26f * u;
            float gridW = Math.Max(200f, w - l.Margin * 2 - detailW - gap);
            float gridH = Math.Max(150f, contentBottom - contentTop);
            l.Header = new RectangleF(l.Margin, 18f * u, w - l.Margin * 2, 92f * u);
            l.Tabs = new RectangleF(l.Margin, 118f * u, gridW, 44f * u);
            l.Grid = new RectangleF(l.Margin, contentTop, gridW, gridH);
            l.Detail = new RectangleF(w - l.Margin - detailW, contentTop, detailW, gridH);
            l.Hints = new RectangleF(l.Margin, h - hintH - 10f * u, w - l.Margin * 2, hintH);
            l.Cols = Math.Max(2, Math.Min(6, (int)Math.Round(gridW / (305f * u))));
            l.GapX = 18f * u;
            l.GapY = 18f * u;
            l.TileW = (int)Math.Max(120, (gridW - (l.Cols - 1) * l.GapX) / l.Cols);
            l.TileH = (int)Math.Max(80, l.TileW * 0.60f);
            return l;
        }

        void UpdateScrollTarget(LayoutInfo l)
        {
            if (viewGames.Count == 0) { scrollTarget = 0; return; }
            int rows = (viewGames.Count + l.Cols - 1) / l.Cols;
            float contentH = rows * (l.TileH + l.GapY) - l.GapY;
            float maxScroll = Math.Max(0f, contentH - l.Grid.Height);
            int row = selected / l.Cols;
            float rowTop = row * (l.TileH + l.GapY);
            float rowBot = rowTop + l.TileH;
            float t = scrollTarget;
            if (t > maxScroll) t = maxScroll;
            if (rowTop < t) t = rowTop;
            else if (rowBot > t + l.Grid.Height) t = rowBot - l.Grid.Height;
            if (t < 0) t = 0;
            if (t > maxScroll) t = maxScroll;
            scrollTarget = t;
        }

        void MoveSelection(int dx, int dy, LayoutInfo l)
        {
            if (viewGames.Count == 0) return;
            if (dx != 0)
            {
                int idx = selected + dx;
                if (idx >= 0 && idx < viewGames.Count) selected = idx;
            }
            else if (dy != 0)
            {
                int row = selected / l.Cols, col = selected % l.Cols;
                int nr = row + dy;
                int maxRow = (viewGames.Count - 1) / l.Cols;
                if (nr < 0) nr = 0;
                if (nr > maxRow) nr = maxRow;
                int idx = nr * l.Cols + col;
                if (idx >= viewGames.Count) idx = viewGames.Count - 1;
                selected = idx;
            }
            UpdateScrollTarget(l);
        }

        // ================= iniciar jogo =================

        void LaunchProcess(Game g)
        {
            var psi = new ProcessStartInfo();
            switch (g.LaunchMode)
            {
                case 0:
                    psi.FileName = g.Exe;
                    psi.Arguments = g.Args ?? "";
                    psi.WorkingDirectory = !string.IsNullOrEmpty(g.Dir) ? g.Dir : Path.GetDirectoryName(g.Exe);
                    psi.UseShellExecute = true;
                    break;
                case 2:
                    psi.FileName = g.Exe;
                    psi.Arguments = "--launch-product=" + g.Product + " --launch-patchline=" + (string.IsNullOrEmpty(g.Patchline) ? "live" : g.Patchline);
                    psi.WorkingDirectory = Path.GetDirectoryName(g.Exe);
                    psi.UseShellExecute = false;
                    break;
                case 3:
                    psi.FileName = "explorer.exe";
                    psi.Arguments = "shell:AppsFolder\\" + g.Url;
                    psi.UseShellExecute = false;
                    break;
                default:
                    psi.FileName = g.Url;
                    psi.UseShellExecute = true;
                    break;
            }
            Process.Start(psi);
        }

        void StartGame(Game g)
        {
            if (g == null || launching != null) return;
            var session = new LaunchSession();
            session.Names = WatchNames(g);
            foreach (string name in session.Names)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                        using (p) session.Existing.Add(p.Id);
                }
                catch { }
            }
            launchSession = session;
            launching = g;
            launchStartedUtc = DateTime.UtcNow;
            launchReady = false;
            handoffWaiting = false;
            launchPresented = false;
            closingGame = false;
            closeRequested = null;
            chooseOther = false;
            gameWindow = IntPtr.Zero;
            // Deixa o Noah Play visivel durante a inicializacao. So minimiza
            // quando o processo real do jogo aparecer, para a tela de abertura
            // lenta do launcher nao deixar a TV vazia.
            TopMost = true;
            Activate();
            BringToFront();
            try { LaunchProcess(g); }
            catch (Exception ex)
            {
                launching = null;
                TopMost = true;
                Toast("Não foi possível abrir: " + ex.Message);
                Invalidate();
                return;
            }
            StartWatch(g, session);
            long now = NowUnix();
            int pc;
            if (!config.Plays.TryGetValue(g.Id, out pc)) pc = 0;
            config.Plays[g.Id] = pc + 1;
            config.LastPlayed[g.Id] = now;
            g.PlayCount = pc + 1;
            g.LastPlayed = now;
            config.LastSelected = g.Id;
            config.LastCategory = category;
            config.Save();
            Invalidate();
        }

        static long NowUnix()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        static bool AnyRunning(string[] names)
        {
            foreach (var n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                try
                {
                    var ps = Process.GetProcessesByName(n);
                    bool any = ps.Length > 0;
                    foreach (var p in ps) p.Dispose();
                    if (any) return true;
                }
                catch { }
            }
            return false;
        }

        void StartWatch(Game g, LaunchSession session)
        {
            Thread t = new Thread(delegate() { WatchGame(g, session); });
            t.IsBackground = true;
            t.Start();
        }

        // A janela responsiva e um sinal observavel de abertura. Nao indica
        // que o carregamento interno do jogo terminou.
        static bool HasGameWindow(string[] names)
        {
            foreach (string name in names)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        using (p)
                        {
                            try { if (p.MainWindowHandle != IntPtr.Zero && p.Responding) return true; }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        // Processos que nunca sao tratados como o jogo, mesmo que o titulo cite o nome dele.
        static readonly HashSet<string> NeverGameProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "noahplay", "explorer",
            "chrome", "msedge", "firefox", "brave", "opera", "operagx", "vivaldi", "iexplore", "chromium",
            "waterfox", "librewolf", "palemoon", "tor", "avastbrowser", "yandex", "epicbrowser", "arc", "zen",
            "floorp", "slimjet", "maxthon", "seamonkey", "safari", "msedgewebview2",
            "discord", "discordptb", "discordcanary", "discorddevelopment", "slack", "teams", "ms-teams",
            "telegram", "whatsapp", "skype", "zoom",
            "steam", "steamwebhelper", "steamservice", "epicgameslauncher", "epicwebhelper",
            "riotclientux", "riotclientservices", "riotclient",
            "xboxpcapp", "xboxapp", "gamingapp", "eadesktop", "ealauncher", "eabackgroundservice", "origin",
            "ubisoftconnect", "upc", "uplay", "galaxyclient", "goggalaxy", "battle.net", "battlenet", "blizzardbrowser",
            "rockstargameslauncher", "rockstarservice", "bethesdanetlauncher", "paradoxlauncher", "itch", "heroic",
            "playnite", "amazon games", "amazon games ui", "gameclientservice", "curseforge", "overwolf", "twitch",
            "faceitclient", "sunshine", "moonlight"
        };

        static bool IsNeverGameProcess(string processName)
        {
            return !string.IsNullOrEmpty(processName) && NeverGameProcesses.Contains(processName);
        }

        // Le o caminho do executavel; devolve null quando nao da para ler.
        static string ProcessExePath(Process p)
        {
            try
            {
                if (p == null) return null;
                string path = p.MainModule.FileName;
                return string.IsNullOrEmpty(path) ? null : Path.GetFullPath(path);
            }
            catch { return null; }
        }

        // Expande nomes curtos 8.3 (ex.: ADMINI~1) para o caminho longo, para que
        // o caminho do processo e a pasta do jogo possam ser comparados.
        static string ExpandShortPath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return path;
                var sb = new System.Text.StringBuilder(1024);
                uint n = GetLongPathName(path, sb, (uint)sb.Capacity);
                if (n > 0 && n < sb.Capacity) return sb.ToString();
            }
            catch { }
            return path;
        }

        static bool IsInsideDir(string file, string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(dir)) return false;
                string d = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (d.Length == 0) return false;
                if (d.Length == 2 && d[1] == ':') d += Path.DirectorySeparatorChar;
                string fullFile = Path.GetFullPath(ExpandShortPath(file));
                string fullDir = Path.GetFullPath(ExpandShortPath(d));
                if (!fullDir.EndsWith(Path.DirectorySeparatorChar.ToString())) fullDir += Path.DirectorySeparatorChar;
                return fullFile.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // Processo aceito pelo titulo (ou lembrado): precisa ser um executavel de verdade
        // dentro da pasta do jogo e nunca navegador, explorer, Discord, launcher ou o proprio app.
        // Se o caminho nao puder ser lido, nao e aceito.
        static bool IsApprovedGameProcess(Game g, int pid)
        {
            if (g == null || pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return false;
                    if (IsNeverGameProcess(p.ProcessName)) return false;
                    return IsInsideDir(ProcessExePath(p), g.Dir);
                }
            }
            catch { return false; }
        }

        // Devolve o PID de uma janela cujo titulo cita o jogo, somente quando o
        // executavel esta dentro de g.Dir. Se o caminho nao puder ser lido, ignora.
        static int MatchWindowTitle(Game g)
        {
            if (g == null || string.IsNullOrWhiteSpace(g.Title) || g.Title.Trim().Length < 4) return 0;
            if (string.IsNullOrWhiteSpace(g.Dir)) return 0;
            string wanted = g.Title.Trim();
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        string caption = p.MainWindowTitle;
                        if (caption.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (p.MainWindowHandle == IntPtr.Zero || !p.Responding) continue;
                        if (IsNeverGameProcess(p.ProcessName)) continue;
                        if (!IsInsideDir(ProcessExePath(p), g.Dir)) continue;
                        return p.Id;
                    }
                    catch { }
                }
            }
            return 0;
        }

        static bool HasApprovedGameWindow(Game g, int[] pids)
        {
            if (pids == null) return false;
            foreach (int pid in pids)
            {
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        if (!IsApprovedGameProcess(g, pid)) continue;
                        try { if (p.MainWindowHandle != IntPtr.Zero && p.Responding) return true; }
                        catch { }
                    }
                }
                catch { }
            }
            return false;
        }

        static bool AnyApprovedRunning(Game g, int[] pids)
        {
            if (pids == null) return false;
            foreach (int pid in pids)
                if (IsApprovedGameProcess(g, pid)) return true;
            return false;
        }

        void WatchGame(Game g, LaunchSession session)
        {
            string[] names = session.Names;
            try
            {
                DateTime start = DateTime.UtcNow;
                DateTime stable = DateTime.MinValue;
                DateTime nextTitleCheck = start;
                bool ready = false;
                while ((DateTime.UtcNow - start).TotalSeconds < 360)
                {
                    if (session.Cancelled) return;
                    int[] extra = session.ExtraPids;
                    if (DateTime.UtcNow >= nextTitleCheck)
                    {
                        nextTitleCheck = DateTime.UtcNow.AddSeconds(3);
                        int match = MatchWindowTitle(g);
                        if (match != 0 && Array.IndexOf(extra, match) < 0)
                        {
                            var expanded = new List<int>(extra);
                            expanded.Add(match);
                            extra = expanded.ToArray();
                            session.ExtraPids = extra;
                        }
                    }
                    if (HasGameWindow(names) || HasApprovedGameWindow(g, extra))
                    {
                        if (stable == DateTime.MinValue) stable = DateTime.UtcNow;
                        if ((DateTime.UtcNow - stable).TotalSeconds >= 2.0) { ready = true; break; }
                    }
                    else stable = DateTime.MinValue;
                    Thread.Sleep(400);
                }
                if (session.Cancelled) return;
                if (!ready)
                {
                    Ui(delegate
                    {
                        if (launchSession != session || launching != g || session.Cancelled) return;
                        if (launchPresented)
                        {
                            launching = null;
                            TopMost = false;
                            return;
                        }
                        LaunchNotDetected();
                    });
                    return;
                }
                DateTime detected = DateTime.UtcNow;
                Ui(delegate
                {
                    if (launchSession != session || session.Cancelled || launching != g) return;
                    launchReady = true;
                    launchDurations[g.Id] = Math.Max(3, (detected - launchStartedUtc).TotalSeconds);
                    Invalidate();
                });
                if (session.Cancelled) return;
                Ui(delegate { if (launchSession == session && !session.Cancelled && launching == g && !launchPresented) MinimizeForGame(); });
                DateTime gone = DateTime.MinValue;
                while ((DateTime.UtcNow - start).TotalHours < 10)
                {
                    Thread.Sleep(2000);
                    if (session.Cancelled) return;
                    if (!AnyRunning(names) && !AnyApprovedRunning(g, session.ExtraPids))
                    {
                        if (gone == DateTime.MinValue)
                        {
                            gone = DateTime.UtcNow;
                            Ui(delegate
                            {
                                if (launchSession != session || launching != g) return;
                                closingGame = true;
                                TopMost = true;
                                Activate();
                                Invalidate();
                            });
                        }
                        if ((DateTime.UtcNow - gone).TotalSeconds > 3.5) break;
                    }
                    else
                    {
                        if (gone != DateTime.MinValue)
                            Ui(delegate
                            {
                                if (launchSession != session || launching != g || closeRequested != null) return;
                                closingGame = false;
                                TopMost = false;
                                Invalidate();
                            });
                        gone = DateTime.MinValue;
                    }
                }
                Ui(delegate { if (launchSession == session && !session.Cancelled && launching == g) RestoreAfterGame(); });
            }
            catch { Ui(delegate { if (launchSession == session && !session.Cancelled && launching == g) LaunchNotDetected(); }); }
        }
        void MinimizeForGame()
        {
            if (IsDisposed || launching == null) return;
            foreach (IntPtr window in GameWindows())
            {
                if (!IsWindow(window)) continue;
                // Retira o carregamento antes de entregar o foco ao jogo.
                launchPresented = true;
                handoffWaiting = false;
                TopMost = false;
                Invalidate();
                if (IsIconic(window)) ShowWindow(window, ShowNormal);
                SetForegroundWindow(window);
                SendToBack();
                ClearBackdropCaches();
                return;
            }
            handoffWaiting = true;
            Invalidate();
        }

        void LaunchNotDetected()
        {
            if (IsDisposed) return;
            launching = null;
            TopMost = true;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            Activate();
            BringToFront();
            Invalidate();
            Toast("O jogo não foi detectado. Noah Play continua pronto para outro jogo.");
        }

        void RestoreAfterGame()
        {
            if (IsDisposed) return;
            launching = null;
            closingGame = false;
            launchPresented = false;
            CloseAssist();
            closeRequested = null;
            gameWindow = IntPtr.Zero;
            if (chooseOther) { chooseOther = false; SetCategory("Todos"); }
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            Activate();
            BringToFront();
            lastMousePos = Cursor.Position;
            mousePosInit = true;
            Invalidate();
            Toast("De volta ao Noah Play");
            Game next = pendingGame;
            pendingGame = null;
            if (next != null) StartGame(next);
        }

        // ================= menu rapido (Start + Y) =================

        AssistForm assist;
        Game closeRequested;
        bool chooseOther = false;
        IntPtr gameWindow = IntPtr.Zero;
        string assistNote = "";

        string[] CurrentGameProcesses()
        {
            return launching == null ? new string[0] :
                (launchSession != null ? launchSession.Names : WatchNames(launching));
        }

        int[] CurrentExtraPids()
        {
            if (launching == null || launchSession == null) return new int[0];
            return launchSession.ExtraPids ?? new int[0];
        }

        // guarda a janela que estava na frente quando o menu foi chamado (normalmente, o jogo).
        // Nunca guarda navegadores, explorer, Discord, launchers ou o proprio Noah Play,
        // e so aceita executavel dentro de g.Dir quando o processo nao e um dos nomes de g.Watch.
        void RememberGameWindow()
        {
            Game game = launching;
            if (game == null) return;
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero || h == Handle) return;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                using (Process p = Process.GetProcessById((int)pid))
                {
                    if (IsNeverGameProcess(p.ProcessName)) return;
                    bool trustedName = false;
                    foreach (string n in CurrentGameProcesses())
                        if (string.Equals(n, p.ProcessName, StringComparison.OrdinalIgnoreCase)) { trustedName = true; break; }
                    if (!trustedName && !IsInsideDir(ProcessExePath(p), game.Dir)) return;
                    gameWindow = h;
                }
            }
            catch { }
        }

        List<IntPtr> GameWindows()
        {
            var list = new List<IntPtr>();
            foreach (string name in CurrentGameProcesses())
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                        using (p) if (p.MainWindowHandle != IntPtr.Zero) list.Add(p.MainWindowHandle);
                }
                catch { }
            }
            Game active = launching;
            if (active != null)
            {
                // processos aceitos pelo titulo: a janela so entra se o caminho ainda estiver em g.Dir
                foreach (int pid in CurrentExtraPids())
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(pid))
                        {
                            IntPtr h = p.MainWindowHandle;
                            if (h == IntPtr.Zero || list.Contains(h)) continue;
                            if (!IsApprovedGameProcess(active, pid)) continue;
                            list.Add(h);
                        }
                    }
                    catch { }
                }
            }
            if (list.Count == 0 && launching != null && gameWindow != IntPtr.Zero && IsWindow(gameWindow)) list.Add(gameWindow);
            return list;
        }

        void OpenAssistant()
        {
            if (assist != null) { ReturnToCurrentGame(); return; }
            RememberGameWindow();
            assistNote = closeRequested != null && closeRequested == launching
                ? "O jogo não fechou. Y de novo força o fechamento (perde o que não salvou)." : "";
            showHelp = false;
            exitConfirm = false;
            assist = new AssistForm(this);
            assist.Show();
            assist.Activate();
            SetForegroundWindow(assist.Handle);
        }

        void CloseAssist()
        {
            if (assist == null) return;
            var a = assist;
            assist = null;
            a.Close();
            a.Dispose();
        }

        void RestoreMain()
        {
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            TopMost = launching == null;
            Activate();
            SetForegroundWindow(Handle);
            Invalidate();
        }

        void ReturnToCurrentGame()
        {
            CloseAssist();
            var windows = GameWindows();
            if (windows.Count > 0)
            {
                if (IsIconic(windows[0])) ShowWindow(windows[0], ShowNormal);
                TopMost = false;
                SetForegroundWindow(windows[0]);
            }
            else if (launching == null) RestoreMain();
        }

        // So fecha ou mata janela de processo do jogo: nomes de g.Watch, ou executavel
        // dentro de g.Dir encontrado pelo titulo. Se o caminho nao puder ser lido, nao faz nada.
        bool IsClosableGameProcess(Game game, uint pid)
        {
            if (game == null || pid == 0) return false;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    if (p.HasExited) return false;
                    if (IsNeverGameProcess(p.ProcessName)) return false;
                    string[] names = launchSession != null && launchSession.Names != null ? launchSession.Names : WatchNames(game);
                    foreach (string n in names)
                        if (string.Equals(n, p.ProcessName, StringComparison.OrdinalIgnoreCase)) return true;
                    return IsInsideDir(ProcessExePath(p), game.Dir);
                }
            }
            catch { return false; }
        }

        void ChooseOtherGame()
        {
            Game game = launching;
            if (game == null)
            {
                CloseAssist();
                RestoreMain();
                SetCategory("Todos");
                return;
            }
            var windows = GameWindows();
            bool force = closeRequested == game;
            bool sent = false;
            foreach (IntPtr h in windows)
            {
                try
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (!IsClosableGameProcess(game, pid)) continue;
                    if (force)
                    {
                        using (Process p = Process.GetProcessById((int)pid)) p.Kill();
                        sent = true;
                    }
                    else if (PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero)) sent = true;
                }
                catch { }
            }
            if (!sent)
            {
                pendingGame = null; assistNote = "Não consegui fechar. Saia pelo menu do próprio jogo.";
                if (assist != null) assist.Invalidate();
                return;
            }
            closeRequested = game;
            chooseOther = true;
            CloseAssist();
            closingGame = true;
            TopMost = true;
            Activate();
            Invalidate();
            var check = new System.Windows.Forms.Timer();
            check.Interval = 8000;
            check.Tick += delegate
            {
                check.Stop();
                check.Dispose();
                if (launching != game) return;
                if (GameWindows().Count > 0) { closingGame = false; TopMost = false; pendingGame = null; closeRequested = null; chooseOther = false; if (assist == null) OpenAssistant(); Toast("O jogo não fechou. Saia pelo menu do jogo."); }
                else
                {
                    // o jogo sumiu, mas o processo nao era acompanhado: volta para a biblioteca
                    bool running = AnyRunning((game.Watch ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                    if (!running) RestoreAfterGame();
                }
            };
            check.Start();
        }

        // ================= botoes / teclado =================

        void HandleButton(Pad.Btn b)
        {
            if (settingsDialog != null) { NavigateSettings(b); return; }
            if (chatOpen) { HandleChatButton(b); return; }
            if (assist != null)
            {
                assist.Navigate(b);
                return;
            }
            if (b == Pad.Btn.Assistant) { OpenAssistant(); return; }
            // minimizado = o controle pertence ao jogo
            if (WindowState == FormWindowState.Minimized) return;
            if (splashActive) { SkipSplash(); return; }
            if (InSplashGuard()) return;
            // Start + X no controle abre o assistente direto (na biblioteca)
            if (b == Pad.Btn.Ai)
            {
                if (launching == null && !showHelp && !exitConfirm) OpenChat("");
                return;
            }
            if (exitConfirm)
            {
                if (b == Pad.Btn.A) { Close(); return; }
                if (b == Pad.Btn.B || b == Pad.Btn.Start || b == Pad.Btn.Back) { exitConfirm = false; Invalidate(); }
                return;
            }
            if (showHelp)
            {
                if (b == Pad.Btn.Y) { ChooseSkin(); return; }
                if (b == Pad.Btn.X) { ChooseDisplay(); return; }
                if (b == Pad.Btn.B || b == Pad.Btn.A || b == Pad.Btn.Start || b == Pad.Btn.Back) { showHelp = false; Invalidate(); }
                return;
            }
            if (launching != null)
            {
                if (b == Pad.Btn.B || b == Pad.Btn.Back) CancelLaunch();
                else if (b == Pad.Btn.A && !launchPresented &&
                    (handoffWaiting || (DateTime.UtcNow - launchStartedUtc).TotalSeconds >= 20))
                {
                    if (launchReady) MinimizeForGame();
                    else
                    {
                        launchPresented = true;
                        TopMost = false;
                        SendToBack();
                        Invalidate();
                    }
                }
                return;
            }
            LayoutInfo l = GetLayout();
            switch (b)
            {
                case Pad.Btn.Up: MoveSelection(0, -1, l); break;
                case Pad.Btn.Down: MoveSelection(0, 1, l); break;
                case Pad.Btn.Left: MoveSelection(-1, 0, l); break;
                case Pad.Btn.Right: MoveSelection(1, 0, l); break;
                case Pad.Btn.A: StartGame(Current); break;
                case Pad.Btn.B: exitConfirm = true; break;
                case Pad.Btn.X: ToggleFavorite(); break;
                case Pad.Btn.Y: RefreshLibrary(); break;
                case Pad.Btn.LB: CycleCategory(-1); break;
                case Pad.Btn.RB: CycleCategory(1); break;
                case Pad.Btn.Start: sunshineOn = DetectSunshine(); showHelp = true; break;
                case Pad.Btn.Back: exitConfirm = true; break;
            }
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            // com o chat aberto, o teclado pertence a caixa de digitacao
            if (chatOpen)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F2 || e.KeyCode == Keys.F1)
                {
                    CloseChat();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                return;
            }
            if (e.KeyCode == Keys.F3 && launching == null)
            {
                ChooseSkin();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.F4 && launching == null)
            {
                ChooseDisplay();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.F6 && launching == null && !showHelp && !exitConfirm)
            {
                ChooseCover();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (splashActive) { SkipSplash(); e.Handled = true; e.SuppressKeyPress = true; return; }
            if (InSplashGuard()) { e.Handled = true; e.SuppressKeyPress = true; return; }
            Pad.Btn? b = null;
            switch (e.KeyCode)
            {
                case Keys.Up: case Keys.W: b = Pad.Btn.Up; break;
                case Keys.Down: case Keys.S: b = Pad.Btn.Down; break;
                case Keys.Left: case Keys.A: b = Pad.Btn.Left; break;
                case Keys.Right: case Keys.D: b = Pad.Btn.Right; break;
                case Keys.Enter: case Keys.Space: b = Pad.Btn.A; break;
                case Keys.Escape: b = Pad.Btn.B; break;
                case Keys.Back: b = Pad.Btn.Back; break;
                case Keys.F: b = Pad.Btn.X; break;
                case Keys.R: b = Pad.Btn.Y; break;
                case Keys.Q: case Keys.PageUp: b = Pad.Btn.LB; break;
                case Keys.E: case Keys.PageDown: b = Pad.Btn.RB; break;
                case Keys.H: case Keys.F1: b = Pad.Btn.Start; break;
                case Keys.F2: b = Pad.Btn.Assistant; break;
            }
            if (b.HasValue)
            {
                HandleButton(b.Value);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            // "/" abre o assistente (como a barra de cima)
            if (e.KeyChar == '/' && !chatOpen && !splashActive && !InSplashGuard() && settingsDialog == null &&
                assist == null && !showHelp && !exitConfirm && (launching == null || launchPresented))
            {
                e.Handled = true;
                OpenChat("");
            }
        }

        // ================= mouse (apoio para testar no PC) =================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (chatOpen)
            {
                int oldHover = chatHover;
                UpdateChatPointer(e.Location);
                if (oldHover != chatHover) Invalidate();
                return;
            }
            bool overBrand = !splashActive && launching == null && HeaderBrandRect(GetLayout()).Contains(e.Location);
            if (overBrand != brandHover) { brandHover = overBrand; Invalidate(); }
            Point cp = Cursor.Position;
            if (!mousePosInit || cp == lastMousePos) return;
            lastMousePos = cp;
            mousePosInit = true;
            lastMouseMove = time;
            if (cursorHidden) ShowCursorNow();
            if (splashActive || InSplashGuard()) return;
            if (showHelp || exitConfirm || launching != null) return;
            for (int i = 0; i < tileHits.Count; i++)
            {
                if (tileHits[i].Rect.Contains(e.X, e.Y))
                {
                    if (tileHits[i].Index != selected)
                    {
                        selected = tileHits[i].Index;
                        UpdateScrollTarget(GetLayout());
                        Invalidate();
                    }
                    break;
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (chatOpen) { HandleChatClick(e); return; }
            if (splashActive) { SkipSplash(); return; }
            if (InSplashGuard()) return;
            if (exitConfirm)
            {
                if (confirmYesRect.Contains(e.Location)) { Close(); return; }
                exitConfirm = false; Invalidate();
                return;
            }
            if (showHelp) { showHelp = false; Invalidate(); return; }
            if (launching != null) return;
            LayoutInfo l = GetLayout();
            // barra do assistente no topo da coluna de detalhes
            if (e.Button == MouseButtons.Left && AiBarRect(l).Contains(e.Location))
            {
                OpenChat("");
                return;
            }
            if (playButtonRect.Contains(e.Location))
            {
                if (e.Button == MouseButtons.Left) StartGame(Current);
                return;
            }
            foreach (var th in tabHits)
            {
                if (th.Rect.Contains(e.Location)) { SetCategory(th.Category); return; }
            }
            foreach (var th in tileHits)
            {
                if (!th.Rect.Contains(e.Location)) continue;
                if (e.Button == MouseButtons.Right)
                {
                    selected = th.Index;
                    ToggleFavorite();
                }
                else if (e.Button == MouseButtons.Left)
                {
                    long nowTicks = DateTime.Now.Ticks;
                    if (th.Index == selected && nowTicks - lastClickTicks < 4500000L)
                    {
                        selected = th.Index;
                        StartGame(Current);
                    }
                    else
                    {
                        selected = th.Index;
                        UpdateScrollTarget(l);
                        Invalidate();
                    }
                    lastClickTicks = nowTicks;
                }
                return;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (chatOpen) { ScrollChat(e.Delta > 0 ? 1 : -1); return; }
            if (splashActive || InSplashGuard()) return;
            if (showHelp || exitConfirm || launching != null) return;
            MoveSelection(0, e.Delta > 0 ? -1 : 1, GetLayout());
            Invalidate();
        }

        // ================= timer (controle) =================

        // leitura do controle separada do desenho (roda sempre a 30 Hz, mesmo com a janela minimizada)
        void OnPadTick(object sender, EventArgs e)
        {
            try
            {
                var edges = new List<Pad.Btn>(2);
                pad.Poll(edges);
                int every = (WindowState == FormWindowState.Minimized && assist == null) ? PadSlow : PadFast;
                if (padTimer.Interval != every) padTimer.Interval = every;
                if (pad.Connected != padWasConnected)
                {
                    padWasConnected = pad.Connected;
                    if (padWasConnected) Toast("Controle conectado");
                    Invalidate();
                }
                if (edges.Count > 0)
                {
                    foreach (var b in edges) HandleButton(b);
                    if (WindowState != FormWindowState.Minimized &&
                        (!launchPresented || closingGame || assist != null))
                    { Invalidate(); Update(); } // resposta imediata
                }
            }
            catch { }
        }

        // ================= timer (animacao) =================

        void OnTick(object sender, EventArgs e)
        {
            // tempo real entre quadros: os elementos animados mantem a mesma velocidade
            // mesmo quando o timer fica mais lento (parado a 10 fps, minimizado a 4 fps)
            double nowMs = frameClock.Elapsed.TotalMilliseconds;
            float dt = (float)((nowMs - lastFrameMs) / 1000.0);
            lastFrameMs = nowMs;
            if (dt <= 0f) dt = 0.033f;
            if (dt > 0.25f) dt = 0.25f;
            time += dt;

            if (splashActive)
            {
                double elapsed = (DateTime.Now - appStart).TotalSeconds;
                bool artReady = !artLoading && (allGames.Count > 0 ? allGames.TrueForAll(delegate(Game x) { return x.Banner != null; }) || !scanning : !scanning);
                if (artReady && artReadyAt < 0) artReadyAt = elapsed;
                if ((splashArt.Count > 0 && elapsed >= SplashMinSeconds && allGames.Count > 0) || elapsed >= SplashMaxSeconds || (elapsed >= SplashMinSeconds && artReadyAt >= 0 && elapsed - artReadyAt >= SplashArtSeconds))
                    EndSplash(true);
            }

            if (Math.Abs(scrollTarget - scrollY) > 0.4f) scrollY += (scrollTarget - scrollY) * Math.Min(1f, dt * 18f);
            else scrollY = scrollTarget;

            // rolagem suave do chat (independe da rolagem da biblioteca)
            bool chatMoving = false;
            if (chatOpen)
            {
                if (Math.Abs(chatScrollTarget - chatScroll) > 0.4f)
                {
                    chatScroll += (chatScrollTarget - chatScroll) * Math.Min(1f, dt * 16f);
                    chatMoving = true;
                }
                else chatScroll = chatScrollTarget;
            }

            if (toastText.Length > 0 && time > toastUntil) toastText = "";
            if (!cursorHidden && !splashActive && time - lastMouseMove > 3.0f && !showHelp && !exitConfirm && launching == null && Focused)
            {
                try { Cursor.Hide(); cursorHidden = true; } catch { }
            }

            bool minimized = WindowState == FormWindowState.Minimized || !Visible;
            bool fading = splashFadeAt >= 0f && time - splashFadeAt < SplashFadeSeconds;
            bool toastOn = toastText.Length > 0 && time < toastUntil + 0.1f;
            bool backgroundGame = launchPresented && launching != null && !closingGame && !Focused;
            bool otherBusy = (brandHover && !splashActive && launching == null) || splashActive || (launching != null && !backgroundGame) || Math.Abs(scrollTarget - scrollY) > 0.4f || fading || toastOn;
            bool chatAnim = chatOpen && (chatBusy || voiceBusy || chatMoving);
            bool busy = otherBusy || chatAnim;
            int want = (minimized || backgroundGame || (!Focused && !busy && !splashActive)) ? HiddenInterval : (busy ? ActiveInterval : ((chatOpen || !Focused) ? HiddenInterval : IdleInterval));
            if (timer.Interval != want) timer.Interval = want;

            screenBuffered = splashActive || otherBusy || chatOpen;
            chatOnlyFrame = false;
            if (!minimized && !backgroundGame)
            {
                if (splashActive || otherBusy)
                {
                    // animacoes da tela toda ou avisos: um quadro inteiro
                    idleOnlyFrame = false;
                    base.Invalidate();
                }
                else if (chatOpen)
                {
                    // so o painel do chat e redesenhado, por cima da cena ja pintada
                    idleOnlyFrame = false;
                    if (chatAnim) { chatOnlyFrame = true; base.Invalidate(ChatInvalidateRect()); }
                }
                else if (Focused)
                {
                    // parado e em primeiro plano: so os retangulos das estrelas mudam
                    // (a troca de minuto pede um quadro inteiro dentro de TickIdleRedraw)
                    TickIdleRedraw();
                }
            }
        }
    }
}
