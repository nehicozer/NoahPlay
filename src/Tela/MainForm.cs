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
        volatile LaunchSession launchSession;


        // Estado da abertura (a logica fica em MainForm.Launch.cs).
        DateTime launchStartedUtc;
        bool launchReady;
        bool handoffWaiting;
        bool launchPresented;
        bool closingGame;

        System.Windows.Forms.Timer timer;
        System.Windows.Forms.Timer padTimer;
        Pad pad;
        bool padWasConnected = false;
        int batteryShown = -1;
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
            public RectangleF Header, Tabs, Recent, Grid, Detail, Hints;
            public int Cols, TileW, TileH;
            public float GapX, GapY, Margin;
        }

        // ================= inicializacao =================

        public MainForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Licenca.Carregar();
            LoadSkin();
            config = AppConfig.Load();
            Sounds.Enabled = config.SoundOn;
            Sounds.Volume = config.SoundVolume;
            Sounds.Preload();
            Sounds.WatchTv();
            try { Directory.CreateDirectory(config.CustomDir); } catch { }
            category = string.IsNullOrEmpty(config.LastCategory) ? "Todos" : config.LastCategory;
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
            // a logo tem o proprio ritmo: anda sempre, mesmo com a biblioteca parada
            logoTimer = new System.Windows.Forms.Timer();
            logoTimer.Interval = LogoInterval;
            logoTimer.Tick += OnLogoTick;
            logoTimer.Start();

            splashArt = WebArt.LoadThumbs(); // o W ja abre com as capas

            // abre rapido com o cache e atualiza em seguida
            var cached = config.LoadCache();
            if (cached.Count > 0)
            {
                allGames = cached;
                foreach (var g in cached) ApplyConfigToGame(g);
                RebuildCategories(string.IsNullOrEmpty(config.LastSelected) ? null : config.LastSelected);
                PreloadArt(cached);
                CheckControllerSupport(cached);
            }
            RefreshLibrary();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            StartUpdateCheck();
            appStart = DateTime.Now;
            lastInputMs = frameClock.Elapsed.TotalMilliseconds;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            Activate();
            Sounds.Play("abertura");
            Feedback.SendWaitingLater();
            // aberto de novo (atalho ou TV): mostra esta janela, sem passar por cima de um jogo aberto
            Tv.OnShowRequest(delegate { Ui(delegate { if (launching == null) RestoreMain(); }); },
                delegate { Ui(delegate { ShowOnTv(); }); });
            Licenca.ConferirSempre(delegate { Ui(delegate { if (launching == null) PlusChanged(); }); });
            UpdateTvScreen();
            StartPinWatch();
            if (Licenca.Plus) Tv.OnAppOpened(sunshineOn, config.TvPadStart, delegate(bool ok)
            {
                Ui(delegate
                {
                    if (ok) sunshineOn = true;
                    else if (launching == null) { Toast("O Sunshine está desligado. Aperte F7 uma vez para ele abrir junto com o Noah."); toastUntil = time + 8f; }
                    Invalidate();
                });
            });
        }

        bool preparingTv;

        // F7: deixa o Sunshine pronto para a TV (o Windows pede permissao)
        void PrepareTv()
        {
            if (preparingTv) return;
            if (!Licenca.Plus) { OfferPlus("Jogar na TV"); return; }
            preparingTv = true;
            LeaveTop(); // a pergunta do Windows precisa aparecer na frente
            Toast("Preparando a TV. Se o Windows perguntar, escolha Sim.");
            toastUntil = time + 60f;
            Invalidate();
            Thread t = new Thread(delegate()
            {
                int result = Tv.Failed, fire = FireTv.Failed;
                try
                {
                    if (TvSetup.Needed)
                    {
                        result = Tv.Assist(delegate(string step) { TvStep(step, 120f); });
                        if (result == Tv.Ok) TvScreen.Remember(true);
                    }
                    else result = Tv.Prepare();
                    if (result == Tv.Ok)
                    {
                        TvStep("Sunshine pronto. Procurando o Fire TV na rede...", 10f);
                        fire = Tv.SetupFireTv(config.TvPadStart, delegate { TvStep("Olhe para a TV: marque \"Sempre permitir\" e aperte OK.", 60f); });
                    }
                }
                catch (Exception ex) { Log.Error("preparar a TV", ex); }
                // com o acesso criado, o Noah pede o PIN sozinho quando o Moonlight parear
                SunshineApi.State access = result == Tv.Ok ? SunshineApi.Connect() : SunshineApi.State.Offline;
                Ui(delegate
                {
                    preparingTv = false;
                    if (launching == null) RestoreMain();
                    sunshineOn = DetectSunshine();
                    Toast(result == Tv.Ok ? FireTvText(fire) :
                        result == Tv.NotInstalled ? "Não encontrei o Sunshine instalado neste PC." :
                        result == Tv.Cancelled ? "Permissão negada: a TV não foi configurada." :
                        result == TvSetup.NoDownload ? "Não consegui baixar o que falta. Confira a internet e aperte F7 de novo." :
                        result == TvSetup.NoSunshine ? "O Sunshine não instalou. Aperte F7 de novo ou veja o log.txt." :
                        result == TvSetup.NoDriver || result == TvScreen.NoScreen ? "A tela virtual não ficou pronta. Reinicie o PC e aperte F7." :
                        "Não consegui configurar a TV. Veja o log.txt.");
                    toastUntil = time + 8f;
                    Invalidate();
                    if (access == SunshineApi.State.Locked) OpenPin();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // recado no meio do preparo, com a janela do Noah de volta na frente
        void TvStep(string text, float seconds)
        {
            Ui(delegate
            {
                if (launching == null) RestoreMain();
                Toast(text);
                toastUntil = time + seconds;
                Invalidate();
            });
        }

        static string FireTvText(int result)
        {
            return result == FireTv.Ready ? "TV pronta! Agora é só abrir o Noah Play na tela inicial dela." :
                result == FireTv.Denied ? "Sunshine pronto. Faltou permitir este PC na TV: aperte F7 de novo." :
                result == FireTv.NoMoonlight ? "Sunshine pronto. Falta instalar o Moonlight no Fire TV." :
                result == FireTv.NotFound ? "Sunshine pronto. Para o aviso na TV, ligue a Depuração ADB no Fire TV e aperte F7." :
                "Sunshine pronto, mas o aviso da TV não foi instalado. Veja o log.txt.";
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            idleOnlyFrame = false;
            DisposeHome();
            ClearBackdropCaches();
            ClearFonts();
            try { UpdateScrollTarget(GetLayout()); } catch { }
            Invalidate();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            ShowCursorNow();
            // na tela so da TV o Noah continua a vista enquanto a pessoa usa outro programa no monitor
            bool stillSeen = tvScreen != null && launching == null;
            Sounds.Front = stillSeen;
            if (stillSeen) return;
            // o jogo assumiu a tela: o som do Noah some para nao tocar por cima dele
            if (launching != null && launchPresented) Sounds.FadeOut(200);
            // Alt+Tab ou tecla Windows: a pessoa quer outro programa, que ficaria escondido atras do Noah
            if (launching == null && TopMost && (KeyDown(0x12 /* Alt */) || KeyDown(0x5B) || KeyDown(0x5C) /* Windows */)) { gaveWay = true; LeaveTop(); }
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (tvScreen != null) { List<IntPtr> off = new List<IntPtr>(offTaskbar); off.Remove(Handle); SyncTaskbar(off); }
            Sounds.Front = true;
            if (gaveWay && launching == null && !preparingTv && !updateRunning) TopMost = true;
            gaveWay = false;
            if (feedback != null) { feedback.Activate(); return; }
            if (pinForm != null) { pinForm.Activate(); return; }
            // ignora o "mouse parado": so troca a selecao quando o mouse se mexer de verdade
            lastMousePos = Cursor.Position;
            mousePosInit = true;
            lastFrameMs = frameClock.Elapsed.TotalMilliseconds;
            if (sfxOnReturn && DateTime.UtcNow < sfxOnReturnUntil) Sounds.Play("fechar");
            sfxOnReturn = false;
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return; // atualizacao no meio: a tela continua viva ate terminar
            RestoreGameAudio();
            RestoreTaskbar();
            Session.Closed(CloseRequest(e.CloseReason));
            config.LastCategory = category;
            config.LastSelected = Current != null ? Current.Id : "";
            config.Save();
            DisposePaintBuffer();
            DisposeHome();
            ClearBackdropCaches();
            try { if (timer != null) timer.Stop(); if (padTimer != null) padTimer.Stop(); if (logoTimer != null) logoTimer.Stop(); } catch { }
            ShowCursorNow();
            Tv.ReleaseInstance();
        }

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        static bool KeyDown(int key) { return GetAsyncKeyState(key) < 0; }

        bool gaveWay; // saiu de cima de tudo para outro programa aparecer
        bool closeCommand; // Alt+F4, ou "Fechar janela" na barra de tarefas

        // Fechamento que nao partiu do menu Sair nem da atualizacao: de onde veio.
        string CloseRequest(CloseReason why)
        {
            if (why == CloseReason.WindowsShutDown) return "o Windows esta desligando, reiniciando ou saindo da conta";
            string text = closeCommand ? "Alt+F4 ou Fechar na barra de tarefas" :
                "outro programa mandou fechar (ex.: o Sunshine ao encerrar a transmissao, ou o Gerenciador de Tarefas)";
            if (Tv.OpenedFromTv) text += "; tinha sido aberto pela TV";
            if (launching != null) text += "; com jogo aberto: " + launching.Title;
            return text;
        }

        // ================= com quem esta o controle =================

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        bool pickingFile; // janela do Windows de escolher arquivo: o controle nao age por tras dela

        static bool IsOurWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            return pid == OwnPid;
        }

        static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;

        // O Windows entrega o controle a todos os programas ao mesmo tempo. Os botoes so valem para o
        // Noah quando e ele que a pessoa esta vendo; senao, jogar com o Noah atras mexia nele, e
        // B, B, A podia ate fecha-lo.
        bool PadIsOurs()
        {
            if (pickingFile) return false;
            if (assist != null || feedback != null || pinForm != null) return true;
            bool focus = IsOurWindow(GetForegroundWindow()), inGame = launching != null && launchPresented && !closingGame;
            if (focus && !inGame) return true;
            // com jogo aberto, so com o foco e a vista; sem o foco, so por cima de tudo
            // (o Windows nem sempre da o foco a quem abre pela TV)
            if (!focus && (inGame || (!TopMost && tvScreen == null))) return false;
            Rectangle b = Bounds;
            return IsOurWindow(WindowFromPoint(new POINT { X = b.X + b.Width / 2, Y = b.Y + b.Height / 2 }));
        }


        bool quietMove; // ver WndProc

        // Deixa de ficar por cima de tudo sem puxar o foco. TopMost = false, sozinho, ativa a janela:
        // depois de entregar a tela ao jogo, o Noah tomava o foco dele de volta.
        void LeaveTop()
        {
            if (!TopMost) return;
            quietMove = true;
            try { TopMost = false; } finally { quietMove = false; }
        }

        // SendToBack sem ativar a janela: o foco fica com o jogo
        void GoBehind()
        {
            SetWindowPos(Handle, new IntPtr(1) /* embaixo */, 0, 0, 0, 0, 0x0013 /* sem mover, sem redimensionar, sem ativar */);
        }

        Game Current
        {
            get
            {
                if (recentId.Length > 0)
                {
                    var recent = RecentGames(GetLayout());
                    int index = RecentIndex(recent);
                    if (index >= 0) return recent[index];
                }
                return (selected >= 0 && selected < viewGames.Count) ? viewGames[selected] : null;
            }
        }

        void ExitNow(string how)
        {
            Session.Because(how);
            Close();
        }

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
            if (toastText.IndexOf("não", StringComparison.OrdinalIgnoreCase) >= 0) Sfx("erro");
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
                try { ReadLibrary(old); }
                catch (Exception ex)
                {
                    // a biblioteca que ja esta na tela continua valendo
                    Log.Error("atualizar a biblioteca", ex);
                    Ui(delegate { scanning = false; artLoading = false; sceneArtEpoch++; Invalidate(); });
                }
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal; // a tela vem primeiro
            t.Start();
            Invalidate();
        }

        // roda em segundo plano
        void ReadLibrary(Dictionary<string, Game> old)
        {
            List<Game> list;
            // discos e Riot sao lidos aqui, em segundo plano, para a janela abrir na hora
            list = Scanner.Scan(delegate { Ui(delegate { sceneArtEpoch++; Invalidate(); }); });
            bool firstTime = old.Count == 0;
            if (firstTime) { config.SaveCache(list); Ui(delegate { ApplyScan(list); }); }
            // espera as capas que ja estao sendo carregadas, para nao ler tudo duas vezes
            if (preload != null) preload.Join();
            try
            {
                int n = 0;
                foreach (var g in list)
                {
                    Game o;
                    if (old.TryGetValue(g.Id, out o))
                    {
                        if (o.LogoPath == g.LogoPath) g.Logo = o.Logo;
                        if (o.IconPng == g.IconPng && o.IconExe == g.IconExe) g.Icon = o.Icon;
                    }
                    Scanner.LoadArt(g, o);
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

        Thread preload; // capas do cache sendo lidas na abertura

        void PreloadArt(List<Game> list)
        {
            artLoading = true;
            preload = new Thread(delegate()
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
            preload.IsBackground = true;
            preload.Priority = ThreadPriority.BelowNormal; // a tela vem primeiro
            preload.Start();
        }

        void ApplyScan(List<Game> list)
        {
            string keepId = Current != null ? Current.Id : null;
            allGames = list;
            foreach (var g in list) ApplyConfigToGame(g);
            PruneCardCache(list);
            sceneArtEpoch++;
            RebuildCategories(keepId);
            Invalidate();
            CheckControllerSupport(list);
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
            bool mouse = false;
            foreach (var g in allGames)
                if (IsMouseOnly(g)) mouse = true;
                else srcSet.Add(g.Source);
            categories.Clear();
            categories.Add("Todos");
            categories.Add("Favoritos");
            string[] order = { "Steam", "Riot", "Xbox", "Epic", "GOG", "Ubisoft", "PC" };
            foreach (var s in order) if (srcSet.Contains(s)) categories.Add(s);
            if (mouse) categories.Add(MouseTab);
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
                if (InCategory(g, category)) viewGames.Add(g);
            }
            SortView();
            selected = 0;
            recentId = "";
            if (!string.IsNullOrEmpty(keepId))
                for (int i = 0; i < viewGames.Count; i++) if (viewGames[i].Id == keepId) { selected = i; break; }
            scrollY = 0; scrollTarget = 0;
            UpdateScrollTarget(GetLayout());
            scrollY = scrollTarget;
            Invalidate();
        }

        void SetCategory(string cat, bool sound = true)
        {
            if (!categories.Contains(cat) || cat == category) return;
            category = cat;
            if (sound) Sfx("categoria");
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
            Sfx("favoritar");
            if (g.Favorite) { config.Favorites[g.Id] = true; Toast("Favorito: " + g.Title); }
            else { config.Favorites.Remove(g.Id); Toast("Saiu dos favoritos: " + g.Title); }
            config.Save();
            RebuildView(g.Id);
            Invalidate();
        }

        // ================= navegacao =================

        // formato das capas da Steam (616x353): cartao e painel usam o mesmo, sem sobra nas laterais
        const float CoverRatio = 353f / 616f;
        // quanto o contorno e o brilho do jogo selecionado passam do cartao
        float FocusRoom { get { return 14f * U; } }

        LayoutInfo GetLayout()
        {
            float w = W, h = H, u = U;
            var l = new LayoutInfo();
            l.Margin = 56f * u;
            float contentTop = 184f * u;
            float hintH = 46f * u;
            float contentBottom = h - hintH - 26f * u; // sobra para o contorno do jogo selecionado
            float detailW = Math.Max(380f * u, Math.Min(w * 0.315f, 660f * u));
            float gap = 26f * u;
            float gridW = Math.Max(200f, w - l.Margin * 2 - detailW - gap);
            float gridH = Math.Max(150f, contentBottom - contentTop);
            l.Header = new RectangleF(l.Margin, 20f * u, w - l.Margin * 2, 104f * u);
            l.Tabs = new RectangleF(l.Margin, 126f * u, gridW, 44f * u);
            l.Grid = new RectangleF(l.Margin, contentTop, gridW, gridH);
            l.Detail = new RectangleF(w - l.Margin - detailW, contentTop, detailW, gridH);
            l.Hints = new RectangleF(l.Margin, h - hintH - 10f * u, w - l.Margin * 2, hintH);
            l.Cols = 3;
            l.GapX = 18f * u;
            l.GapY = 18f * u;
            l.TileW = (int)Math.Max(120, (gridW - (l.Cols - 1) * l.GapX) / l.Cols);
            l.TileH = (int)Math.Max(80, l.TileW * CoverRatio);
            PlaceRecent(l);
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

        // sons so tocam com o Noah na frente (nunca por cima de um jogo)
        void Sfx(string name)
        {
            if (Focused || (assist != null && assist.ContainsFocus)) Sounds.Play(name);
        }

        bool sfxOnReturn;
        DateTime sfxOnReturnUntil;

        // Som de fechar o jogo: toca ja, ou assim que o Noah voltar para a frente.
        void SfxGameClosed()
        {
            sfxOnReturn = !Focused;
            sfxOnReturnUntil = DateTime.UtcNow.AddSeconds(3);
            if (Focused) Sounds.Play("fechar");
        }

        void ToggleSounds()
        {
            config.SoundOn = !config.SoundOn;
            Sounds.Enabled = config.SoundOn;
            config.Save();
            Toast(config.SoundOn ? "Sons ligados" : "Sons desligados");
            Sfx("confirmar");
            Invalidate();
        }

        void ChangeVolume(int step)
        {
            config.SoundVolume = Math.Max(0, Math.Min(100, config.SoundVolume + step));
            Sounds.Volume = config.SoundVolume;
            config.Save();
            Toast("Volume dos sons: " + config.SoundVolume + "%");
            Sfx("confirmar");
            Invalidate();
        }

        void MoveSelection(int dx, int dy, LayoutInfo l)
        {
            int before = selected;
            string recentBefore = recentId;
            if (!MoveRecent(dx, dy, l)) MoveSelectionCore(dx, dy, l);
            if (selected != before || recentId != recentBefore) Sfx("mover");
        }

        void MoveSelectionCore(int dx, int dy, LayoutInfo l)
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
                    if (g.ByStore) { psi.FileName = g.Url; psi.UseShellExecute = true; break; }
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


        static long NowUnix()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }


        void StartWatch(Game g, LaunchSession session)
        {
            Thread t = new Thread(delegate() { WatchGame(g, session); });
            t.IsBackground = true;
            t.Start();
        }

        void StartMonitor(Game g, LaunchSession session)
        {
            Thread t = new Thread(delegate() { MonitorGame(g, session); });
            t.IsBackground = true;
            t.Start();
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
            "faceitclient", "sunshine", "moonlight",
            "gamelaunchhelper", "gamingservicesui", "gamingservices", "gamebar", "gamebarftserver",
            "gamingoverlay", "xboxgamebar", "xboxgamingoverlay", "xboxpctray"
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

        // O executavel esta em uma das pastas confiaveis do jogo (pasta do jogo,
        // pasta do exe ou pasta do pacote Xbox registrado)?
        static bool IsInsideAnyDir(string file, string[] dirs)
        {
            if (dirs == null || dirs.Length == 0) return false;
            foreach (string d in dirs)
                if (IsInsideDir(file, d)) return true;
            return false;
        }

        // ================= menu rapido (Start + Y) =================

        AssistForm assist;
        Game closeRequested;
        DateTime closeRequestedAt;
        // forcar so vale logo depois do pedido: horas depois, um X volta a apenas pedir
        bool CanForce(Game g) { return g != null && closeRequested == g && (DateTime.UtcNow - closeRequestedAt).TotalMinutes < 2; }
        bool chooseOther = false;
        IntPtr gameWindow = IntPtr.Zero;
        string assistNote = "";

        string[] CurrentGameProcesses()
        {
            if (launching == null) return new string[0];
            LaunchSession session = launchSession;
            if (session != null && session.GameNames != null && session.GameNames.Length > 0) return session.GameNames;
            return WatchNames(launching);
        }

        // guarda a janela que estava na frente quando o menu foi chamado (normalmente, o jogo).
        // Nunca guarda navegadores, explorer, Discord, launchers ou o proprio Noah Play.
        // Nome fora de g.Watch so entra se o executavel estiver em uma pasta confiavel do jogo.
        void RememberGameWindow()
        {
            Game game = launching;
            if (game == null) return;
            LaunchSession session = launchSession;
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero || h == Handle) return;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string name = "";
                    try { name = p.ProcessName; } catch { return; }
                    if (IsNeverGameProcess(name)) return;
                    if (session != null)
                    {
                        if (session.InitiatorIsLauncher && string.Equals(name, session.InitiatorName, StringComparison.OrdinalIgnoreCase)) return;
                        if (ContainsName(session.GameWatchNames, name)) { gameWindow = h; return; }
                        if (Array.IndexOf(session.GamePids ?? new int[0], (int)pid) >= 0 && IsSessionGameAlive(game, session, (int)pid)) { gameWindow = h; return; }
                        string exe = ProcessExePath(p);
                        if (exe != null && IsInsideAnyDir(exe, session.TrustedDirs) && TitleMatches(game.Title, WindowTextOf(h))) { gameWindow = h; return; }
                        return;
                    }
                    bool trustedName = false;
                    foreach (string n in CurrentGameProcesses())
                        if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) { trustedName = true; break; }
                    if (!trustedName && !IsInsideDir(ProcessExePath(p), game.Dir)) return;
                    gameWindow = h;
                }
            }
            catch { }
        }

        // Janelas dos processos do jogo acompanhados nesta abertura (nunca a do iniciador).
        List<IntPtr> GameWindows()
        {
            var list = new List<IntPtr>();
            Game active = launching;
            if (active == null) return list;
            LaunchSession session = launchSession;
            if (session != null)
            {
                foreach (int pid in (session.GamePids ?? new int[0]))
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(pid))
                        {
                            if (p.HasExited || !IsSessionGameAlive(active, session, pid)) continue;
                            IntPtr h = p.MainWindowHandle;
                            if (h != IntPtr.Zero && !list.Contains(h)) list.Add(h);
                        }
                    }
                    catch { }
                }
            }
            if (list.Count == 0 && gameWindow != IntPtr.Zero && IsWindow(gameWindow)) list.Add(gameWindow);
            return list;
        }

        void OpenAssistant()
        {
            if (assist != null) { ReturnToCurrentGame(); return; }
            RememberGameWindow();
            assistNote = CanForce(launching)
                ? "O jogo ainda não fechou. X de novo força o fechamento (perde o que não salvou)." : "";
            showHelp = false;
            exitConfirm = false;
            assist = new AssistForm(this);
            assist.Show();
            FocusAssistant();
        }

        // Sem o foco o teclado vai para o jogo, e a barra so obedecia o controle. Na TV, se a pessoa
        // esta usando outro programa no monitor, o foco continua com ele.
        void FocusAssistant()
        {
            IntPtr front = GetForegroundWindow();
            if (tvScreen == null || IsOurWindow(front) || front == gameWindow || GameWindows().Contains(front))
                ForceForegroundWindow(assist.Handle);
        }

        // Ctrl+Shift+Y abre o menu rapido pelo teclado, de dentro do jogo (o Start + Y do teclado).
        // So fica registrado com jogo aberto. E o atalho do proprio Windows: nada entra no jogo.
        const int AssistHotKey = 0x4E59;
        bool assistHotKey;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int modifiers, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        void SyncHotKey()
        {
            bool want = launching != null;
            if (want == assistHotKey) return;
            assistHotKey = want;
            if (!want) UnregisterHotKey(Handle, AssistHotKey);
            else if (!RegisterHotKey(Handle, AssistHotKey, 0x0002 /* Ctrl */ | 0x0004 /* Shift */ | 0x4000 /* sem repetir */, (int)Keys.Y))
                Log.WriteLine("menu rapido: Ctrl+Shift+Y ja esta em uso por outro programa");
        }

        void CloseAssist()
        {
            if (assist == null) return;
            var a = assist;
            assist = null;
            a.FadeAndClose();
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
                LaunchSession session = launchSession;
                LeaveTop();
                if (session != null) ForceForeground(windows[0], session);
                else
                {
                    if (IsIconic(windows[0])) ShowWindow(windows[0], ShowNormal);
                    SetForegroundWindow(windows[0]);
                }
            }
            else if (launching == null) RestoreMain();
        }

        // So fecha ou mata janela de processo do jogo: nomes de g.Watch que sao o jogo,
        // processos do jogo acompanhados ou executavel em pasta confiavel. Nunca o iniciador,
        // navegador, explorer, Discord ou o proprio Noah Play. Caminho ilegivel nao e aceito.
        bool IsClosableGameProcess(Game game, uint pid)
        {
            if (game == null || pid == 0) return false;
            LaunchSession session = launchSession;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    if (p.HasExited) return false;
                    string name = "";
                    try { name = p.ProcessName; } catch { return false; }
                    if (IsNeverGameProcess(name)) return false;
                    if (session != null)
                    {
                        if (session.InitiatorIsLauncher && string.Equals(name, session.InitiatorName, StringComparison.OrdinalIgnoreCase)) return false;
                        if (ContainsName(session.GameWatchNames, name)) return true;
                        return IsSessionGameAlive(game, session, (int)pid);
                    }
                    foreach (string n in WatchNames(game))
                        if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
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
            bool force = pendingGame == null && CanForce(game); // trocar de jogo (A) nunca forca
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
                if (assist != null) assist.Wake();
                return;
            }
            closeRequested = game;
            closeRequestedAt = DateTime.UtcNow;
            chooseOther = true;
            Log.WriteLine("[Fechar] " + (force ? "forcando: " : "pedindo ao jogo para fechar: ") + game.Title);
            CloseAssist();
            RestoreGameAudio();
            if (force)
            {
                closingGame = true;
                TopMost = true;
                Activate();
                SfxGameClosed();
            }
            else
            {
                // muitos jogos perguntam "deseja sair?": o Noah nao pode ficar por cima da pergunta
                closingGame = false;
                LeaveTop();
                GoBehind();
                if (tvScreen == null) ReturnToCurrentGame(); // na tela so da TV nao puxa o foco de quem usa o PC
            }
            Invalidate();
            var check = new System.Windows.Forms.Timer();
            check.Interval = force ? 8000 : 30000;
            check.Tick += delegate
            {
                check.Stop();
                check.Dispose();
                if (launching != game) return;
                if (GameWindows().Count > 0)
                {
                    if (force) { closingGame = false; LeaveTop(); pendingGame = null; if (assist == null) OpenAssistant(); Toast("O jogo não fechou. Saia pelo menu do jogo."); }
                    else
                    {
                        // o jogo esta perguntando se e para sair: a resposta e da pessoa. Se ela demorar
                        // ou disser nao, a troca de jogo fica sem efeito; um novo X forca o fechamento.
                        Log.WriteLine("[Fechar] o jogo continua aberto apos o pedido: " + game.Title);
                        pendingGame = null; chooseOther = false;
                    }
                }
                else
                {
                    // o jogo sumiu, mas o processo nao era acompanhado: volta para a biblioteca
                    LaunchSession session = launchSession;
                    bool running = session != null ? AnySessionGameAlive(session, game) : false;
                    if (!running) RestoreAfterGame();
                }
            };
            check.Start();
        }

        // ================= botoes / teclado =================

        void HandleButton(Pad.Btn b)
        {
            lastInputMs = frameClock.Elapsed.TotalMilliseconds;
            if (feedback != null) { feedback.Navigate(b); return; }
            if (pinForm != null) { pinForm.Navigate(b); return; }
            if (assist != null)
            {
                assist.Navigate(b);
                return;
            }
            if (UpdateButton(b)) return;
            if (b == Pad.Btn.Assistant) { OpenAssistant(); return; }
            // minimizado = o controle pertence ao jogo
            if (WindowState == FormWindowState.Minimized) return;
            if (splashActive) { SkipSplash(); return; }
            if (InSplashGuard()) return;
            if (exitConfirm)
            {
                if (b == Pad.Btn.A) { ExitNow(pad.Connected ? "Sair, pelo controle ou teclado" : "Sair, pelo teclado"); return; }
                if (b == Pad.Btn.B || b == Pad.Btn.Start || b == Pad.Btn.Back) { exitConfirm = false; Sfx("voltar"); Invalidate(); }
                return;
            }
            if (ManualOpen) { ManualButton(b); return; }
            if (showHelp)
            {
                if (b == Pad.Btn.Y) { OpenSettings(TabLook); return; }
                if (b == Pad.Btn.X) { OpenSettings(TabScreen); return; }
                if (b == Pad.Btn.RB) { OpenFeedback(); return; }
                if (b == Pad.Btn.B || b == Pad.Btn.A || b == Pad.Btn.Start || b == Pad.Btn.Back) { showHelp = false; Sfx("voltar"); Invalidate(); }
                return;
            }
            if (HomeOn) { HomeButton(b); Invalidate(); return; }
            if (launching != null)
            {
                if (b == Pad.Btn.B || b == Pad.Btn.Back) CancelLaunch();
                else if (b == Pad.Btn.A && launchPresented && launchReady && !closingGame)
                {
                    // o jogo ja esta aberto: nao abre de novo, avisa e volta para ele
                    ReturnToOpenedGame();
                }
                else if (b == Pad.Btn.A && !launchPresented &&
                    CanGoToGame)
                {
                    MinimizeForGame();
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
                case Pad.Btn.B: BackToHome(); break;
                case Pad.Btn.X: ToggleFavorite(); break;
                case Pad.Btn.Y: RefreshLibrary(); break;
                case Pad.Btn.LB: CycleCategory(-1); break;
                case Pad.Btn.RB: CycleCategory(1); break;
                case Pad.Btn.Start: sunshineOn = DetectSunshine(); manualPage = -1; showHelp = true; Sfx("confirmar"); break;
                case Pad.Btn.Back: ToggleMouseOnly(); break;
            }
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            lastInputMs = frameClock.Elapsed.TotalMilliseconds;
            if (RealKey(e.KeyCode)) UsedKeyboard(true);
            if (UpdateKey(e.KeyCode)) { e.Handled = true; e.SuppressKeyPress = true; return; }
            if (splashActive) { SkipSplash(); e.Handled = true; e.SuppressKeyPress = true; return; }
            if (InSplashGuard()) { e.Handled = true; e.SuppressKeyPress = true; return; }
            if (HomeOn && !showHelp && !exitConfirm && HomeKey(e)) { e.Handled = true; e.SuppressKeyPress = !NickEditing; return; }
            if (e.KeyCode == Keys.F3 && launching == null && !exitConfirm)
            {
                OpenSettings(TabLook);
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.F4 && launching == null && !exitConfirm)
            {
                OpenSettings(TabScreen);
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.F7 && launching == null)
            {
                PrepareTv();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.F9 && launching == null)
            {
                OpenFeedback();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.F6 && launching == null && !showHelp && !exitConfirm)
            {
                ChooseCover();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (showHelp && e.KeyCode == Keys.J && launching == null && assist == null)
            {
                ToggleSkipLauncher();
                e.Handled = true; e.SuppressKeyPress = true; return;
            }
            if (launching == null && !exitConfirm && assist == null)
            {
                bool handled = true;
                if (e.KeyCode == Keys.M) ToggleSounds();
                else if (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add) ChangeVolume(10);
                else if (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract) ChangeVolume(-10);
                else handled = false;
                if (handled) { e.Handled = true; e.SuppressKeyPress = true; return; }
            }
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
                case Keys.T: b = Pad.Btn.Back; break;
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

        // ================= mouse (apoio para testar no PC) =================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point cp = Cursor.Position;
            if (!mousePosInit || cp == lastMousePos) return;
            lastMousePos = cp;
            mousePosInit = true;
            lastMouseMove = time;
            lastInputMs = frameClock.Elapsed.TotalMilliseconds;
            if (cursorHidden) ShowCursorNow();
            if (splashActive || InSplashGuard()) return;
            if (showHelp || exitConfirm || UpdateOnScreen || launching != null) return;
            if (HomeOn) { HomeMouseMove(e.Location); return; }
            Game over = RecentAt(e.Location);
            if (over != null)
            {
                if (over.Id != recentId) { recentId = over.Id; Invalidate(); }
                return;
            }
            for (int i = 0; i < tileHits.Count; i++)
            {
                if (tileHits[i].Rect.Contains(e.X, e.Y))
                {
                    if (tileHits[i].Index != selected || recentId.Length > 0)
                    {
                        recentId = "";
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
            lastInputMs = frameClock.Elapsed.TotalMilliseconds;
            if (UpdateClick(e.Location)) return;
            if (splashActive) { SkipSplash(); return; }
            if (InSplashGuard()) return;
            if (exitConfirm)
            {
                if (confirmYesRect.Contains(e.Location)) { ExitNow("Sair, pelo mouse"); return; }
                exitConfirm = false; Invalidate();
                return;
            }
            if (ManualOpen && e.Button == MouseButtons.Left && manualSunshineRect.Contains(e.Location)) { OpenSunshineSite(); return; }
            if (ManualOpen) { ManualButton(e.Button == MouseButtons.Left ? Pad.Btn.A : Pad.Btn.Left); return; }
            if (showHelp) { showHelp = false; Invalidate(); return; }
            if (HomeOn) { HomeMouseDown(e); return; }
            if (launching != null)
            {
                // jogo ja aberto: clicar em JOGAR de novo so avisa e volta para ele
                if (launchPresented && launchReady && !closingGame && e.Button == MouseButtons.Left && playButtonRect.Contains(e.Location))
                    ReturnToOpenedGame();
                return;
            }
            LayoutInfo l = GetLayout();
            if (profilePlateRect.Contains(e.Location)) { OpenHome(); OpenPanel(HomeView.Profile); return; }
            if (playButtonRect.Contains(e.Location))
            {
                if (e.Button == MouseButtons.Left) StartGame(Current);
                return;
            }
            foreach (var th in tabHits)
            {
                if (th.Rect.Contains(e.Location)) { SetCategory(th.Category); return; }
            }
            Game recent = RecentAt(e.Location);
            if (recent != null)
            {
                long ticks = DateTime.Now.Ticks;
                bool again = recent.Id == recentId && ticks - lastClickTicks < 4500000L;
                recentId = recent.Id;
                lastClickTicks = ticks;
                if (e.Button == MouseButtons.Right) ToggleFavorite();
                else if (e.Button == MouseButtons.Left && again) StartGame(recent);
                Invalidate();
                return;
            }
            foreach (var th in tileHits)
            {
                if (!th.Rect.Contains(e.Location)) continue;
                recentId = "";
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
            if (splashActive || InSplashGuard()) return;
            lastInputMs = frameClock.Elapsed.TotalMilliseconds;
            if (showHelp || exitConfirm || UpdateOnScreen || launching != null) return;
            if (HomeOn) { HomeWheel(e.Delta > 0 ? -1 : 1); return; }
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
                // com um jogo na frente o Noah so precisa ouvir o Start + Y: le o controle mais devagar
                int every = ((WindowState == FormWindowState.Minimized || awaySinceMs >= 0) && assist == null) ? PadSlow : PadFast;
                if (padTimer.Interval != every) padTimer.Interval = every;
                if (pad.Connected != padWasConnected)
                {
                    padWasConnected = pad.Connected;
                    UsedKeyboard(false);
                    Battery.Watch(padWasConnected);
                    if (padWasConnected) Toast("Controle conectado");
                    Invalidate();
                }
                if (Battery.Percent != batteryShown)
                {
                    batteryShown = Battery.Percent;
                    Invalidate();
                }
                if (edges.Count > 0)
                {
                    UsedKeyboard(false);
                    bool ours = PadIsOurs();
                    if (!ours && !edges.Contains(Pad.Btn.Assistant)) return; // Start + Y vale sempre
                    foreach (var b in edges) if (ours || b == Pad.Btn.Assistant) HandleButton(b);
                    if (WindowState != FormWindowState.Minimized && feedback == null &&
                        (!launchPresented || closingGame || assist != null))
                    { Invalidate(); Update(); } // resposta imediata
                }
            }
            catch (Exception ex) { Log.Error("botao do controle", ex); }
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
            SyncHotKey();

            if (splashActive)
            {
                double elapsed = (DateTime.Now - appStart).TotalSeconds;
                bool artReady = !artLoading && (allGames.Count > 0 ? allGames.TrueForAll(delegate(Game x) { return x.Banner != null; }) || !scanning : !scanning);
                if (artReady && artReadyAt < 0) artReadyAt = elapsed;
                if ((splashArt.Count > 0 && elapsed >= SplashMinSeconds && allGames.Count > 0) || elapsed >= SplashMaxSeconds || (elapsed >= SplashMinSeconds && artReadyAt >= 0 && elapsed - artReadyAt >= SplashArtSeconds))
                    EndSplash(true);
            }

            float scrollBefore = scrollY;
            if (Math.Abs(scrollTarget - scrollY) > 0.4f) scrollY += (scrollTarget - scrollY) * Math.Min(1f, dt * 18f);
            else scrollY = scrollTarget;

            if (toastText.Length > 0 && time > toastUntil) toastText = "";
            if (!cursorHidden && !splashActive && time - lastMouseMove > 3.0f && !showHelp && !exitConfirm && launching == null && Focused)
            {
                try { Cursor.Hide(); cursorHidden = true; } catch { }
            }

            bool minimized = WindowState == FormWindowState.Minimized || !Visible;
            bool fading = splashFadeAt >= 0f && time - splashFadeAt < SplashFadeSeconds || UpdateOnScreen;
            bool toastOn = toastText.Length > 0 && time < toastUntil + 0.1f;
            bool backgroundGame = launchPresented && launching != null && !closingGame && !Focused;
            bool otherBusy = splashActive || (launching != null && !backgroundGame) ||
                // a rolagem pode chegar ao fim em um passo so: esse ultimo quadro tambem precisa aparecer
                scrollY != scrollBefore || Math.Abs(scrollTarget - scrollY) > 0.4f || fading || toastOn || StepShowcase(dt, minimized || backgroundGame);
            bool busy = otherBusy;
            int want = (minimized || backgroundGame || (!Focused && !busy && !splashActive)) ? HiddenInterval : (busy ? ActiveInterval : (!Focused ? HiddenInterval : IdleInterval));
            if (timer.Interval != want) timer.Interval = want;

            TrimWhenAway(backgroundGame, nowMs);
            if (splashActive) WarmHome();
            else if (launching != null && (homeActive || wallColumns != null)) CloseHome();
            if (HomeOnScreen && !minimized) { TickHome(dt); return; }
            screenBuffered = splashActive || otherBusy;
            if (!minimized && !backgroundGame)
            {
                if (splashActive || otherBusy)
                {
                    // animacoes da tela toda ou avisos: um quadro inteiro
                    idleOnlyFrame = false;
                    base.Invalidate();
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
