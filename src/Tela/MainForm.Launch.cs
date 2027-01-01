// ============================================================
//  NOAH PLAY - abertura de jogos
//  Deteccao do processo real (iniciador e jogo podem ter nomes
//  diferentes), etapas reais de progresso, entrega de foco ao
//  jogo, clique opcional em JOGAR na janela do iniciador e
//  diagnostico tecnico no log (%APPDATA%\NoahPlay\log.txt).
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        // ================= Win32 =================

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32W
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int X, Y;
        }

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr hWndFrom, IntPtr hWndTo, ref RECT lpPoints, uint cPoints);
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint flags);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Process32FirstW(IntPtr h, ref PROCESSENTRY32W pe);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Process32NextW(IntPtr h, ref PROCESSENTRY32W pe);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        const uint WM_NULL = 0x0000, WM_GETTEXT = 0x000D;
        const uint WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, BM_CLICK = 0x00F5;
        const uint SMTO_ABORTIFHUNG = 0x0002, SMTO_BLOCK = 0x0001;
        const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        const int SW_RESTORE = 9;

        // ================= etapas reais da abertura =================
        // 0 pedido enviado | 1 iniciador aberto | 2 processo do jogo criado
        // 3 janela do jogo respondendo | 4 jogo em primeiro plano (concluido)

        static readonly float[] LaunchStops = { 0.06f, 0.20f, 0.50f, 0.80f, 1.00f };
        static readonly string[] LaunchStageNames = {
            "Pedido enviado", "Iniciador aberto", "Processo do jogo criado",
            "Janela do jogo respondendo", "Jogo em primeiro plano"
        };

        // Palavras que nunca sao tratadas como "nome de jogo companheiro" (so o nome
        // principal do exe, vindo de g.Watch, escapa desse filtro).
        static readonly string[] BadCompanionWords = {
            "unins", "crash", "report", "handler", "setup", "install", "redist", "vcredist", "dxsetup", "dxwebsetup",
            "dotnet", "prereq", "easyanti", "battleye", "beclient", "cefsharp", "helper", "update", "overlay",
            "qtwebengine", "cleanup", "repair", "diagnostic", "dump", "benchmark", "trial", "showcase", "autorun",
            "activation", "telemetry", "gamelaunchhelper", "subprocess", "websocket", "patcher", "bugreport",
            "wakeup", "watchdog", "elevation", "injector", "speech", "crashpad", "launcher", "gamingservices",
            "xbox", "gamebar", "modmanager", "dedicatedserver"
        };

        class LaunchSession
        {
            public volatile bool Cancelled;
            public volatile string[] Names;          // todos os nomes de g.Watch (confiaveis)
            public volatile string[] GameWatchNames; // nomes de g.Watch que sao o jogo (sem o iniciador)
            public volatile string[] GameNames;      // nomes do jogo: GameWatchNames + companheiros
            public volatile int[] GamePids = new int[0];
            public HashSet<int> Existing = new HashSet<int>();
            public string[] TrustedDirs = new string[0];
            public string[] CompanionNames = new string[0];
            public string InitiatorName = "";
            public bool InitiatorIsLauncher;
            public bool AllowAutoClick;
            public bool SkipLauncher;
            public bool AlreadyRunning;
            public bool Returning;                   // ja avisando/voltando para o jogo aberto
            public LaunchDiagnostics Diag;
            // campos abaixo protegidos por lock (this)
            public int InitiatorPid;
            public HashSet<int> InitiatorPids = new HashSet<int>();
            public IntPtr LauncherHwnd = IntPtr.Zero;
            public DateTime LauncherSinceUtc = DateTime.MinValue;
            public DateTime LastClickUtc = DateTime.MinValue;
            public int ClickCount;
            public int Stage;
            public double[] StageAt = new double[5];
            public IntPtr GameHwnd = IntPtr.Zero;
            public bool Presented;
            public TvMove Tv = new TvMove();         // ver KeepGameOnTv
            public int TvPads = -1;                  // controles ligados na ultima volta
            public bool? StaysOnMonitor;
            public readonly LauncherTrack Launcher = new LauncherTrack();
            public DateTime GameGoneAt = DateTime.MinValue; // so a thread que acompanha a abertura mexe
        }

        struct ProcEntry
        {
            public int Pid;
            public int ParentPid;
            public string Name;
        }

        class WinInfo
        {
            public IntPtr Hwnd;
            public int Pid;
            public string Title = "";
            public string Class = "";
            public int Left, Top, Right, Bottom;
            public bool Visible, Iconic;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        static string[] WatchNames(Game g)
        {
            string[] names = (g.Watch ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < names.Length; i++) names[i] = names[i].Trim();
            if (names.Length == 0 && g.LaunchMode == 0 && !string.IsNullOrEmpty(g.Exe))
                names = new string[] { Path.GetFileNameWithoutExtension(g.Exe) };
            return names;
        }

        static bool ContainsName(string[] names, string name)
        {
            if (names == null || string.IsNullOrEmpty(name)) return false;
            foreach (string n in names)
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool ReachStage(LaunchSession s, int stage, double elapsed, LaunchDiagnostics diag)
        {
            if (stage < 0) return false;
            if (stage > 4) stage = 4;
            int from;
            lock (s)
            {
                if (stage <= s.Stage) return false;
                from = s.Stage + 1;
                for (int k = from; k <= stage; k++) s.StageAt[k] = elapsed;
                s.Stage = stage;
            }
            if (diag != null)
                for (int k = from; k <= stage; k++)
                    diag.LogLine("etapa " + k + " (" + LaunchStageNames[k] + ") em " + elapsed.ToString("0.00", CultureInfo.InvariantCulture) + "s");
            return true;
        }

        // Fecha o jogo se ele aparecer nos proximos 45s, sem tocar em processos que ja existiam.
        void CancelLaunch()
        {
            LaunchSession session = launchSession;
            if (session == null || launching == null || (launchPresented && launchReady)) return;
            Game game = launching;
            session.Cancelled = true;
            launching = null;
            launchReady = false;
            launchPresented = false;
            handoffWaiting = false;
            pendingGame = null;
            TopMost = true;
            WindowState = FormWindowState.Maximized;
            Activate();
            Toast("Abertura cancelada. Tentando fechar o jogo, se ele aparecer.");
            Invalidate();
            Thread cleanup = new Thread(delegate()
            {
                DateTime until = DateTime.UtcNow.AddSeconds(45);
                var closeAt = new Dictionary<int, DateTime>();
                var killed = new HashSet<int>();
                while (DateTime.UtcNow < until && launchSession == session)
                {
                    try
                    {
                        int[] gamePids = session.GamePids ?? new int[0];
                        foreach (ProcEntry pe in SnapshotProcesses())
                        {
                            if (pe.Pid <= 0 || session.Existing.Contains(pe.Pid) || killed.Contains(pe.Pid)) continue;
                            string name = pe.Name ?? "";
                            if (IsNeverGameProcess(name)) continue;
                            bool watch = ContainsName(session.Names, name);
                            bool launcher = session.InitiatorIsLauncher && session.InitiatorName.Length > 0 &&
                                string.Equals(name, session.InitiatorName, StringComparison.OrdinalIgnoreCase);
                            bool gamePid = Array.IndexOf(gamePids, pe.Pid) >= 0;
                            if (!watch && !launcher && !gamePid) continue;
                            bool isGame = gamePid || ContainsName(session.GameWatchNames, name);
                            try
                            {
                                using (Process p = Process.GetProcessById(pe.Pid))
                                {
                                    if (p.HasExited) continue;
                                    if (!watch && !launcher && !IsSessionGameAlive(game, session, pe.Pid)) continue;
                                    // o iniciador so e fechado com o executavel conferido na pasta confiavel
                                    if (launcher && !watch)
                                    {
                                        string exe = ProcessExePath(p);
                                        if (exe == null || !IsInsideAnyDir(exe, session.TrustedDirs)) continue;
                                    }
                                    DateTime first;
                                    if (!closeAt.TryGetValue(pe.Pid, out first))
                                    {
                                        closeAt[pe.Pid] = DateTime.UtcNow;
                                        if (p.MainWindowHandle != IntPtr.Zero) { try { p.CloseMainWindow(); } catch { } }
                                        continue;
                                    }
                                    double waited = (DateTime.UtcNow - first).TotalSeconds;
                                    // o iniciador (launcher) costuma ignorar o pedido de fechar:
                                    // se continuar aberto depois de 3s, encerra o processo dele.
                                    if (!isGame)
                                    {
                                        if (waited >= 3.0)
                                        {
                                            try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
                                            if (waited >= 5.0) { try { p.Kill(); } catch { } killed.Add(pe.Pid); }
                                        }
                                    }
                                    else
                                    {
                                        // jogo recem-criado: pede para fechar de novo e, se nao sair, encerra
                                        if (waited >= 4.0)
                                        {
                                            try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
                                            if (waited >= 10.0) { try { p.Kill(); } catch { } killed.Add(pe.Pid); }
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                    Thread.Sleep(500);
                }
            });
            cleanup.IsBackground = true;
            cleanup.Start();
        }

        void ToggleSkipLauncher()
        {
            config.SkipLauncher = !config.SkipLauncher;
            config.Save();
            Toast(config.SkipLauncher ? "Clique automático em JOGAR no iniciador: ligado" : "Clique automático em JOGAR no iniciador: desligado");
            Invalidate();
        }

        // ================= processos e janelas =================

        // Nome do processo sem ".exe" (o Toolhelp devolve "Fallout4.exe"; o .NET,
        // Process.ProcessName e g.Watch usam "Fallout4").
        static string BaseProcessName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string n = name.Trim();
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return n.Substring(0, n.Length - 4);
            return n;
        }

        static List<ProcEntry> SnapshotProcesses()
        {
            var list = new List<ProcEntry>();
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return list;
            try
            {
                var pe = new PROCESSENTRY32W();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
                if (Process32FirstW(snap, ref pe))
                {
                    do
                    {
                        ProcEntry e = new ProcEntry();
                        e.Pid = (int)pe.th32ProcessID;
                        e.ParentPid = (int)pe.th32ParentProcessID;
                        e.Name = BaseProcessName(pe.szExeFile);
                        list.Add(e);
                    }
                    while (Process32NextW(snap, ref pe));
                }
            }
            catch { }
            finally { CloseHandle(snap); }
            return list;
        }

        static string WindowTextOf(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(512);
                GetWindowText(h, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return ""; }
        }

        static string WindowClassOf(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(256);
                GetClassName(h, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return ""; }
        }

        static List<WinInfo> TopLevelWindows()
        {
            var list = new List<WinInfo>();
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        var w = new WinInfo();
                        w.Hwnd = h;
                        uint pid;
                        GetWindowThreadProcessId(h, out pid);
                        w.Pid = (int)pid;
                        if (w.Pid <= 0) return true;
                        w.Visible = IsWindowVisible(h);
                        w.Iconic = IsIconic(h);
                        w.Title = WindowTextOf(h);
                        if (!w.Visible && w.Title.Length == 0) return true;
                        RECT r;
                        if (GetWindowRect(h, out r)) { w.Left = r.Left; w.Top = r.Top; w.Right = r.Right; w.Bottom = r.Bottom; }
                        w.Class = WindowClassOf(h);
                        list.Add(w);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        // A janela esta respondendo? (WM_NULL com timeout curto; nao trava se o jogo esta carregando)
        static bool WindowResponds(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            try
            {
                IntPtr res;
                IntPtr ok = SendMessageTimeout(h, WM_NULL, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG | SMTO_BLOCK, 300, out res);
                return ok != IntPtr.Zero;
            }
            catch { return false; }
        }

        static string ExePathOfPid(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return null;
                    return ProcessExePath(p);
                }
            }
            catch { return null; }
        }

        static string SafeLog(string s)
        {
            return s == null ? "" : s.Replace("\r", " ").Replace("\n", " ");
        }

        // Titulo normalizado: so letras e numeros, em minusculas ("Fallout 4" casa com "Fallout4 MS").
        static string NormalizeTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        static bool TitleMatches(string gameTitle, string windowTitle)
        {
            string a = NormalizeTitle(gameTitle), b = NormalizeTitle(windowTitle);
            if (a.Length < 4 || b.Length == 0) return false;
            return b.IndexOf(a, StringComparison.Ordinal) >= 0;
        }

        // ================= pastas confiaveis e nomes do jogo =================

        static bool ContainsName(List<string> names, string name)
        {
            if (names == null || string.IsNullOrEmpty(name)) return false;
            foreach (string n in names)
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string[] BuildTrustedDirs(Game g)
        {
            var list = new List<string>();
            if (g == null) return list.ToArray();
            AddTrustedDir(list, g.Dir);
            if (!string.IsNullOrEmpty(g.Exe))
            {
                string exe = g.Exe.Trim().Trim('"');
                if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) AddTrustedDir(list, Path.GetDirectoryName(exe));
            }
            // Pacote Xbox/Store registrado para o usuario: e de la que o Xbox abre o jogo,
            // mesmo que o cache ainda aponte para uma copia antiga em X:\XboxGames.
            if (g.LaunchMode == 3 && !string.IsNullOrEmpty(g.Url))
            {
                try { AddTrustedDir(list, Scanner.RegisteredPackageRoot(g.Url)); } catch { }
            }
            return list.ToArray();
        }

        static void AddTrustedDir(List<string> list, string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return;
                dir = dir.Trim().Trim('"');
                if (dir.Length == 0 || !Directory.Exists(dir)) return;
                if (ContainsName(list, dir)) return;
                list.Add(dir);
            }
            catch { }
        }

        static bool CompanionExeNameOk(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Length < 2) return false;
            foreach (string bad in BadCompanionWords) if (n.IndexOf(bad, StringComparison.Ordinal) >= 0) return false;
            return true;
        }

        // Executaveis grandes da pasta do jogo que podem ser o jogo de verdade
        // (ex.: Fallout4Launcher.exe e o iniciador; Fallout4.exe, ao lado, e o jogo).
        static string[] DiscoverCompanions(string[] trustedDirs, string excludeName)
        {
            var res = new List<string>();
            if (trustedDirs == null) return res.ToArray();
            foreach (string dir in trustedDirs)
            {
                if (res.Count >= 4) break;
                string[] files;
                try { files = Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly); } catch { continue; }
                try
                {
                    Array.Sort(files, delegate(string a, string b)
                    {
                        long la = 0, lb = 0;
                        try { la = new FileInfo(a).Length; } catch { }
                        try { lb = new FileInfo(b).Length; } catch { }
                        return lb.CompareTo(la);
                    });
                }
                catch { }
                foreach (string f in files)
                {
                    if (res.Count >= 4) break;
                    string n = "";
                    try { n = Path.GetFileNameWithoutExtension(f); } catch { continue; }
                    if (string.Equals(n, excludeName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!CompanionExeNameOk(n)) continue;
                    try { if (new FileInfo(f).Length < 300 * 1024) continue; } catch { continue; }
                    if (ContainsName(res, n)) continue;
                    res.Add(n);
                }
            }
            return res.ToArray();
        }

        static bool InitiatorLooksLikeLauncher(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Length == 0) return false;
            return n.IndexOf("launcher", StringComparison.Ordinal) >= 0 || n.EndsWith("start") || n.StartsWith("start") ||
                n.EndsWith("boot") || n.EndsWith("play") || n.EndsWith("run");
        }

        LaunchSession BuildLaunchSession(Game g)
        {
            var s = new LaunchSession();
            s.Names = WatchNames(g);
            s.TrustedDirs = BuildTrustedDirs(g);
            string initiator = "";
            if (((g.LaunchMode == 0 && !g.ByStore) || g.LaunchMode == 2 || g.LaunchMode == 3) && !string.IsNullOrEmpty(g.Exe))
            {
                string exe = g.Exe.Trim().Trim('"');
                if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) initiator = Path.GetFileNameWithoutExtension(exe);
            }
            if (IsNeverGameProcess(initiator)) initiator = "";
            s.InitiatorName = initiator ?? "";
            s.CompanionNames = DiscoverCompanions(s.TrustedDirs, s.InitiatorName);

            // No Xbox/Store o exe registrado pode ser so o iniciador (ex.: Fallout4Launcher):
            // o jogo e o outro nome de g.Watch ou o executavel companheiro ao lado dele.
            bool otherWatch = false;
            foreach (string n in s.Names)
                if (n.Length > 0 && !string.Equals(n, s.InitiatorName, StringComparison.OrdinalIgnoreCase)) { otherWatch = true; break; }
            bool initiatorIsLauncher = false;
            if (g.LaunchMode == 3 && s.InitiatorName.Length > 0)
            {
                if (otherWatch) initiatorIsLauncher = true;
                else if (s.CompanionNames.Length > 0 && InitiatorLooksLikeLauncher(s.InitiatorName)) initiatorIsLauncher = true;
            }
            s.InitiatorIsLauncher = initiatorIsLauncher;

            var watchGame = new List<string>();
            foreach (string n in s.Names)
            {
                if (n.Length == 0 || IsNeverGameProcess(n)) continue;
                if (initiatorIsLauncher && string.Equals(n, s.InitiatorName, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ContainsName(watchGame, n)) watchGame.Add(n);
            }
            if (s.InitiatorName.Length > 0 && !initiatorIsLauncher && g.LaunchMode != 2 && !IsNeverGameProcess(s.InitiatorName) && !ContainsName(watchGame, s.InitiatorName))
                watchGame.Add(s.InitiatorName);
            s.GameWatchNames = watchGame.ToArray();

            var all = new List<string>(watchGame);
            foreach (string n in s.CompanionNames)
            {
                if (IsNeverGameProcess(n)) continue;
                if (initiatorIsLauncher && string.Equals(n, s.InitiatorName, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ContainsName(all, n)) all.Add(n);
            }
            s.GameNames = all.ToArray();
            s.AllowAutoClick = g.LaunchMode == 3 && initiatorIsLauncher;
            s.SkipLauncher = config.SkipLauncher;
            lock (s)
            {
                for (int i = 0; i < 5; i++) s.StageAt[i] = -1;
                s.StageAt[0] = 0;
                s.Stage = 0;
            }
            return s;
        }

        // ================= descoberta do jogo de verdade =================

        static int[] MergePids(int[] current, List<int> found)
        {
            if (found == null || found.Count == 0) return current ?? new int[0];
            var list = new List<int>(current ?? new int[0]);
            bool changed = false;
            foreach (int p in found) if (!list.Contains(p)) { list.Add(p); changed = true; }
            return changed ? list.ToArray() : (current ?? new int[0]);
        }

        // Processos do jogo de verdade: nome de g.Watch que e o jogo; ou nome companheiro /
        // titulo normalizado que confere, sempre com executavel legivel em pasta confiavel.
        // Nunca navegador, explorer, Discord, iniciador/launcher ou o proprio Noah Play.
        List<int> DiscoverGamePids(Game g, LaunchSession s, List<WinInfo> windows, bool includeExisting)
        {
            var result = new List<int>();
            if (g == null || s == null) return result;
            int self = 0;
            try { using (Process me = Process.GetCurrentProcess()) self = me.Id; } catch { }
            Dictionary<int, List<WinInfo>> wins = null;
            if (windows != null && windows.Count > 0)
            {
                wins = new Dictionary<int, List<WinInfo>>();
                foreach (WinInfo w in windows)
                {
                    if (w.Pid <= 0 || !w.Visible || string.IsNullOrEmpty(w.Title)) continue;
                    List<WinInfo> l;
                    if (!wins.TryGetValue(w.Pid, out l)) { l = new List<WinInfo>(); wins[w.Pid] = l; }
                    l.Add(w);
                }
            }
            foreach (ProcEntry pe in SnapshotProcesses())
            {
                int pid = pe.Pid;
                if (pid <= 0 || pid == self) continue;
                if (!includeExisting && s.Existing.Contains(pid)) continue;
                string name = pe.Name ?? "";
                if (IsNeverGameProcess(name)) continue;
                if (s.InitiatorIsLauncher && s.InitiatorName.Length > 0 && string.Equals(name, s.InitiatorName, StringComparison.OrdinalIgnoreCase)) continue;
                // quando o iniciador e so o launcher, qualquer processo dele (inclusive com
                // titulo parecido com o do jogo) fica de fora
                if (s.InitiatorIsLauncher) { bool isInitPid; lock (s) isInitPid = s.InitiatorPids.Contains(pid); if (isInitPid) continue; }
                if (ContainsName(s.GameWatchNames, name)) { result.Add(pid); continue; }
                bool nameCand = ContainsName(s.CompanionNames, name);
                bool titleCand = false;
                List<WinInfo> pw;
                // o launcher do proprio jogo costuma ter o mesmo titulo (ex.: metal_slug_launcher): nao e o jogo
                bool ownLauncher = s.GameWatchNames.Length > 0 && InitiatorLooksLikeLauncher(name);
                if (!ownLauncher && wins != null && wins.TryGetValue(pid, out pw))
                {
                    foreach (WinInfo w in pw)
                        if (TitleMatches(g.Title, w.Title)) { titleCand = true; break; }
                }
                if (!nameCand && !titleCand) continue;
                string exe = ExePathOfPid(pid);
                if (exe == null) continue;
                if (!IsInsideAnyDir(exe, s.TrustedDirs)) continue;
                result.Add(pid);
            }
            return result;
        }

        // O processo acompanhado nesta abertura ainda e o jogo? (usado depois de pronto,
        // ao fechar/trocar de jogo, no menu rapido e na volta para o jogo)
        bool IsSessionGameAlive(Game g, LaunchSession s, int pid)
        {
            if (s == null || pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return false;
                    string name = "";
                    try { name = p.ProcessName; } catch { return false; }
                    if (IsNeverGameProcess(name)) return false;
                    if (s.InitiatorIsLauncher && s.InitiatorName.Length > 0 && string.Equals(name, s.InitiatorName, StringComparison.OrdinalIgnoreCase)) return false;
                    if (ContainsName(s.GameWatchNames, name)) return true;
                    string exe = ProcessExePath(p);
                    if (exe == null || !IsInsideAnyDir(exe, s.TrustedDirs)) return false;
                    if (ContainsName(s.CompanionNames, name)) return true;
                    int[] gp = s.GamePids ?? new int[0];
                    return Array.IndexOf(gp, pid) >= 0;
                }
            }
            catch { return false; }
        }

        bool AnySessionGameAlive(LaunchSession s, Game g)
        {
            if (s == null) return false;
            int[] gp = s.GamePids ?? new int[0];
            foreach (int pid in gp) if (IsSessionGameAlive(g, s, pid)) return true;
            return false;
        }

        // Depois que o jogo abriu: espera o processo real do jogo encerrar (nunca o iniciador).
        void MonitorGame(Game g, LaunchSession session)
        {
            try
            {
                DateTime gone = DateTime.MinValue;
                DateTime monStart = DateTime.UtcNow;
                int frameTries = 0;
                while ((DateTime.UtcNow - monStart).TotalHours < 10)
                {
                    if (session.Cancelled) return;
                    try
                    {
                        List<int> found = DiscoverGamePids(g, session, TopLevelWindows(), session.AlreadyRunning);
                        if (found.Count > 0) session.GamePids = MergePids(session.GamePids, found);
                    }
                    catch { }
                    if (!AnySessionGameAlive(session, g))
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
                        Thread.Sleep(700);
                    }
                    else
                    {
                        if (gone != DateTime.MinValue)
                            Ui(delegate
                            {
                                if (launchSession != session || launching != g || closeRequested != null) return;
                                closingGame = false;
                                LeaveTop();
                                Invalidate();
                            });
                        gone = DateTime.MinValue;
                        try { KeepGameOnTv(g, session); RouteGameAudio(g, session); HideGameFromTaskbar(g, session); FitGameWindow(g, session, ref frameTries); } catch { }
                        Thread.Sleep(1500);
                    }
                }
                Ui(delegate { if (launchSession == session && !session.Cancelled && launching == g) RestoreAfterGame(); });
            }
            catch (Exception ex)
            {
                if (session.Diag != null) { try { session.Diag.LogLine("erro ao acompanhar o jogo: " + ex.GetType().Name + ": " + ex.Message); } catch { } }
                Log.Error("acompanhar jogo", ex);
                Ui(delegate { if (launchSession == session && !session.Cancelled && launching == g) RestoreAfterGame(); });
            }
        }

        // ================= iniciar jogo =================

        DateTime nextHandoffAttemptUtc = DateTime.MinValue;

        void StartGame(Game g)
        {
            if (g == null || launching != null) return;
            if ((Tv.OpenedFromTv || tvScreen != null) && !Licenca.Plus) { OfferPlus("Jogar na TV"); return; }
            Sfx("abrir");
            updateGamePlayed = true;
            LaunchSession session = BuildLaunchSession(g);
            foreach (ProcEntry pe in SnapshotProcesses()) session.Existing.Add(pe.Pid);
            session.Diag = new LaunchDiagnostics(g, session.Names, session.TrustedDirs, session.GameNames, session.InitiatorName);

            // Ja esta aberto? Nao abre de novo: avisa e volta para o jogo que ja esta rodando.
            List<int> running = DiscoverGamePids(g, session, TopLevelWindows(), true);
            if (running.Count > 0)
            {
                session.AlreadyRunning = true;
                session.GamePids = running.ToArray();
                launchSession = session;
                launching = g;
                launchStartedUtc = DateTime.UtcNow;
                launchReady = true;
                handoffWaiting = false;
                launchPresented = true; // sem overlay de abertura: so o aviso e a volta para o jogo
                closingGame = false;
                closeRequested = null;
                chooseOther = false;
                gameWindow = IntPtr.Zero;
                TopMost = true;
                Activate();
                BringToFront();
                Invalidate();
                session.Diag.LogLine("iniciador=" + session.InitiatorName + " eLauncher=" + session.InitiatorIsLauncher +
                    " pastasConfiaveis=[" + string.Join(" | ", session.TrustedDirs) + "]");
                StartMonitor(g, session);
                // avisa que ja esta aberto e devolve o foco para ele, sem abrir outro
                ReturnToOpenedGame();
                return;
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
            nextHandoffAttemptUtc = DateTime.MinValue;
            session.Diag.LogLine("iniciador=" + (session.InitiatorName.Length > 0 ? session.InitiatorName : "(nenhum)") +
                " eLauncher=" + session.InitiatorIsLauncher + " clicarJogar=" + session.AllowAutoClick + " pularIniciador=" + session.SkipLauncher +
                " nomesJogo=[" + string.Join(",", session.GameNames) + "] companheiros=[" + string.Join(",", session.CompanionNames) + "]" +
                " pastasConfiaveis=[" + string.Join(" | ", session.TrustedDirs) + "]");
            RememberVisibleWindows(session);
            // Deixa o Noah Play visivel durante a inicializacao. So sai da frente
            // quando o processo real do jogo aparecer e a janela dele estiver pronta.
            TopMost = true;
            Activate();
            BringToFront();
            try { LaunchProcess(g); }
            catch (Exception ex)
            {
                session.Diag.LogLine("falha ao iniciar: " + ex.GetType().Name + ": " + ex.Message);
                launchSession = null;
                launching = null;
                TopMost = true;
                Toast("Não foi possível abrir: " + ex.Message);
                Invalidate();
                return;
            }
            session.Diag.LogLine("LaunchProcess concluido");
            if (tvScreen != null && StaysOnMonitor(g)) { Toast(g.Title + " abre no monitor do PC, não na TV."); toastUntil = time + 10f; }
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

        // O jogo ja esta aberto e o usuario pediu para abri-lo de novo (pelo Enter/JOGAR,
        // ou porque o Noah Play foi reaberto com o jogo rodando): nao inicia outro,
        // avisa e devolve o foco para a janela do jogo que ja esta rodando.
        void ReturnToOpenedGame()
        {
            LaunchSession s = launchSession;
            Game g = launching;
            if (IsDisposed || s == null || g == null || closingGame) return;
            if (s.Returning) return;
            if (!AnySessionGameAlive(s, g)) return;
            s.Returning = true;
            string pidsTxt = string.Join(",", new List<int>(s.GamePids ?? new int[0]).ConvertAll(delegate(int v) { return v.ToString(); }).ToArray());
            if (s.Diag != null)
                s.Diag.LogLine("jogo ja estava aberto: pids=" + pidsTxt + "; nenhum novo processo foi iniciado");
            Log.WriteLine("[Launch] ja aberto; voltando ao jogo: " + g.Title + " pids=" + pidsTxt);
            Toast(g.Title + " já está aberto. Voltando para ele.");
            Invalidate();
            StartAlreadyRunningReturn(g, s);
        }

        // "Ja esta aberto": mostra o aviso por um instante e devolve o foco ao jogo.
        void StartAlreadyRunningReturn(Game g, LaunchSession s)
        {
            DateTime firstAt = DateTime.UtcNow.AddMilliseconds(1300);
            DateTime lastDiag = DateTime.MinValue;
            var t = new System.Windows.Forms.Timer();
            t.Interval = 350;
            t.Tick += delegate
            {
                try
                {
                    if (IsDisposed || launching != g || launchSession != s || s.Cancelled)
                    {
                        s.Returning = false;
                        t.Stop(); t.Dispose();
                        return;
                    }
                    if (DateTime.UtcNow < firstAt) return;
                    if (!AnySessionGameAlive(s, g))
                    {
                        // o monitor devolve a biblioteca quando ele fechar
                        s.Returning = false;
                        t.Stop(); t.Dispose();
                        return;
                    }
                    IntPtr h = ChooseGameWindow(g, s, true);
                    bool logNow = s.Diag != null && (DateTime.UtcNow - lastDiag).TotalSeconds >= 1.0;
                    if (h == IntPtr.Zero)
                    {
                        if (logNow)
                        {
                            lastDiag = DateTime.UtcNow;
                            s.Diag.LogLine("retorno ao jogo ja aberto: janela do jogo ainda nao encontrada;" + DescribeGameWindows(s));
                        }
                        return;
                    }
                    bool ok = ForceForeground(h, s);
                    if (!ok)
                    {
                        if (logNow)
                        {
                            lastDiag = DateTime.UtcNow;
                            IntPtr fg = GetForegroundWindow();
                            uint fpid = 0;
                            GetWindowThreadProcessId(fg, out fpid);
                            s.Diag.LogLine("retorno ao jogo ja aberto: ainda sem foco; alvo=0x" + h.ToInt64().ToString("X") +
                                " primeiroPlano=0x" + fg.ToInt64().ToString("X") + " pidPrimeiroPlano=" + fpid + " alvoOcupado=" + IsHungAppWindow(h));
                        }
                        return;
                    }
                    if (launchPresented)
                    {
                        if (s.Diag != null) s.Diag.LogLine("retorno ao jogo ja aberto: hwnd=0x" + h.ToInt64().ToString("X") + " em primeiro plano");
                        LeaveTop();
                        GoBehind();
                        ClearBackdropCaches();
                        Invalidate();
                        s.Returning = false;
                        t.Stop(); t.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    if (s.Diag != null) { try { s.Diag.LogLine("retorno ao jogo ja aberto: erro " + ex.GetType().Name + ": " + ex.Message); } catch { } }
                    try { t.Stop(); t.Dispose(); } catch { }
                    try { s.Returning = false; } catch { }
                }
            };
            t.Start();
        }

        // Diagnostico: janelas de nivel superior dos processos do jogo nesta sessao.
        static string DescribeGameWindows(LaunchSession s)
        {
            var sb = new StringBuilder();
            try
            {
                int[] gp = s != null ? (s.GamePids ?? new int[0]) : new int[0];
                foreach (WinInfo w in TopLevelWindows())
                {
                    if (Array.IndexOf(gp, w.Pid) < 0) continue;
                    sb.Append(" [pid=" + w.Pid + " hwnd=0x" + w.Hwnd.ToInt64().ToString("X") + " visivel=" + w.Visible + " minimizada=" + w.Iconic +
                        " ocupada=" + IsHungAppWindow(w.Hwnd) + " " + (w.Right - w.Left) + "x" + (w.Bottom - w.Top) + " \"" + SafeLog(w.Title) + "\" classe=\"" + SafeLog(w.Class) + "\"]");
                }
            }
            catch { }
            return sb.ToString();
        }

        void WatchGame(Game g, LaunchSession session)
        {
            try
            {
                DateTime start = launchStartedUtc;
                DateTime initGoneAt = DateTime.MinValue;
                DateTime noneSeenAt = DateTime.MinValue;
                int abort = 0;
                double limit = 360;
                while (true)
                {
                    if (session.Cancelled) return;
                    double elapsed = Math.Max(0, (DateTime.UtcNow - start).TotalSeconds);
                    // login ou atualizacao no launcher nao gasta o tempo de espera do jogo
                    if (session.Launcher.OnScreen) limit = Math.Max(limit, elapsed + 180);
                    if (elapsed >= limit) break;
                    abort = PollLaunch(g, session, start, ref initGoneAt, ref noneSeenAt);
                    if (abort != 0) break;
                    bool presented;
                    lock (session) presented = session.Presented;
                    if (presented) break;
                    int stage;
                    lock (session) stage = session.Stage;
                    if (stage >= 3) Ui(delegate { TryHandoff(session, g); });
                    // jogo so na TV: leva a janela assim que ela aparece, para nao cobrir o monitor enquanto carrega
                    if (stage >= 2) try { KeepGameOnTv(g, session); RouteGameAudio(g, session); } catch { }
                    Thread.Sleep(180);
                }
                if (session.Cancelled) return;
                bool done;
                lock (session) done = session.Presented;
                if (!done)
                {
                    if (session.Diag != null)
                        session.Diag.LogLine(abort == 1 ? "abortado: iniciador encerrou sem abrir o jogo"
                            : abort == 2 ? "abortado: iniciador nao apareceu" : abort == 3 ? "abortado: o jogo e o launcher fecharam"
                            : abort == 4 ? "abortado: o jogo fechou antes de ficar pronto" : "tempo esgotado sem concluir a abertura");
                    Ui(delegate
                    {
                        if (launchSession != session || launching != g || session.Cancelled) return;
                        if (launchPresented)
                        {
                            // o usuario mandou ir ao jogo manualmente e a janela do jogo nao foi confirmada
                            launching = null;
                            launchReady = false;
                            handoffWaiting = false;
                            launchPresented = false;
                            launchSession = null;
                            LeaveTop();
                            return;
                        }
                        LaunchNotDetected(abort == 4 ? "O jogo fechou antes de terminar de abrir. Noah Play continua pronto." : null);
                    });
                    return;
                }
                MonitorGame(g, session);
            }
            catch (Exception ex)
            {
                if (session.Diag != null) { try { session.Diag.LogLine("erro no acompanhamento: " + ex.GetType().Name + ": " + ex.Message); } catch { } }
                Log.Error("abertura de jogo", ex);
                Ui(delegate
                {
                    if (launchSession != session || session.Cancelled || launching != g) return;
                    if (launchPresented) { launching = null; launchReady = false; handoffWaiting = false; launchSession = null; LeaveTop(); }
                    else LaunchNotDetected(null);
                });
            }
        }

        // Uma passada da deteccao durante a abertura. Devolve 0 para continuar,
        // 1 se o iniciador sumiu sem abrir o jogo, 2 se nada do iniciador apareceu,
        // 3 se o jogo e o launcher fecharam e 4 se o jogo abriu e fechou antes de ficar pronto.
        int PollLaunch(Game g, LaunchSession s, DateTime start, ref DateTime initGoneAt, ref DateTime noneSeenAt)
        {
            double elapsed = Math.Max(0, (DateTime.UtcNow - start).TotalSeconds);
            if (s.Diag != null) { try { s.Diag.Poll(); } catch { } }
            List<ProcEntry> procs = SnapshotProcesses();
            var alive = new HashSet<int>();
            foreach (ProcEntry pe in procs) alive.Add(pe.Pid);

            // ---- iniciador: processo novo com o nome do exe pedido, ou o auxiliar do Xbox ----
            bool localInitiator = s.InitiatorName.Length > 0;
            foreach (ProcEntry pe in procs)
            {
                if (pe.Pid <= 0 || s.Existing.Contains(pe.Pid)) continue;
                string name = pe.Name ?? "";
                bool isInit = localInitiator && string.Equals(name, s.InitiatorName, StringComparison.OrdinalIgnoreCase);
                bool isHelper = g.LaunchMode == 3 && string.Equals(name, "gamelaunchhelper", StringComparison.OrdinalIgnoreCase);
                if (!isInit && !isHelper) continue;
                // o auxiliar do Xbox conta como "iniciador aberto", mas nunca como jogo
                if (IsNeverGameProcess(name) && !isHelper) continue;
                bool known;
                lock (s) known = s.InitiatorPids.Contains(pe.Pid);
                if (known) continue;
                string exe = ExePathOfPid(pe.Pid);
                bool inside = exe != null && IsInsideAnyDir(exe, s.TrustedDirs);
                // o exe que pedimos abrir vale pelo nome mesmo se o caminho nao for legivel;
                // o auxiliar do Xbox so vale com o executavel conferido na pasta confiavel
                if (!inside && !(isInit && exe == null)) continue;
                bool added;
                lock (s)
                {
                    added = s.InitiatorPids.Add(pe.Pid);
                    if (isInit && s.InitiatorPid == 0) s.InitiatorPid = pe.Pid;
                }
                if (added && s.Diag != null)
                    s.Diag.LogLine("iniciador observado: pid=" + pe.Pid + " nome=" + name + " exe=" + (exe ?? "(ilegivel)") + (isInit ? "" : " (auxiliar)"));
            }
            bool initiatorAlive = false;
            int initiatorCount;
            lock (s)
            {
                initiatorCount = s.InitiatorPids.Count;
                foreach (int p in s.InitiatorPids) if (alive.Contains(p)) { initiatorAlive = true; break; }
            }
            // o auxiliar do Xbox pode continuar aberto depois que o jogo fecha: sozinho ele nao reabre nada
            bool canReopen = initiatorAlive;
            if (initiatorAlive && g.LaunchMode == 3)
            {
                canReopen = false;
                foreach (ProcEntry pe in procs)
                {
                    if (string.Equals(pe.Name, "gamelaunchhelper", StringComparison.OrdinalIgnoreCase)) continue;
                    lock (s) canReopen = s.InitiatorPids.Contains(pe.Pid);
                    if (canReopen) break;
                }
            }

            // ---- etapa 1: iniciador aberto ----
            if (!localInitiator) ReachStage(s, 1, elapsed, s.Diag);
            else if (initiatorCount > 0) ReachStage(s, 1, elapsed, s.Diag);

            // ---- etapa 2: processo do jogo criado ----
            List<WinInfo> windows = TopLevelWindows();
            List<int> found = DiscoverGamePids(g, s, windows, false);
            if (found.Count > 0)
            {
                s.GamePids = MergePids(s.GamePids, found);
                ReachStage(s, 2, elapsed, s.Diag);
            }
            int stage;
            lock (s) stage = s.Stage;

            // ---- etapa 3: janela do jogo respondendo ----
            int gameAlive = 0;
            bool gameHasWindow = false;
            if (stage >= 2)
            {
                var live = new HashSet<int>();
                foreach (int pid in (s.GamePids ?? new int[0])) if (IsSessionGameAlive(g, s, pid)) live.Add(pid);
                gameAlive = live.Count;
                WinInfo best = null;
                long bestScore = -1;
                foreach (WinInfo w in windows)
                {
                    if (!live.Contains(w.Pid) || !w.Visible) continue;
                    int ww = w.Right - w.Left, hh = w.Bottom - w.Top;
                    if (ww < 64 || hh < 64) continue;
                    if (!WindowResponds(w.Hwnd)) continue;
                    long score = (w.Iconic ? 0L : (1L << 50)) + (long)ww * hh;
                    if (best == null || score > bestScore) { best = w; bestScore = score; }
                }
                gameHasWindow = best != null;
                if (best != null)
                {
                    lock (s) s.GameHwnd = best.Hwnd;
                    if (s.Diag != null && stage < 3)
                        s.Diag.LogLine("janela do jogo respondendo: pid=" + best.Pid + " hwnd=0x" + best.Hwnd.ToInt64().ToString("X") +
                            " titulo=\"" + SafeLog(best.Title) + "\" classe=\"" + SafeLog(best.Class) + "\" tamanho=" + (best.Right - best.Left) + "x" + (best.Bottom - best.Top));
                    ReachStage(s, 3, elapsed, s.Diag);
                }
            }

            // ---- clique automatico em JOGAR, so na janela do proprio iniciador ----
            if (stage < 2) TryAutoClickLauncher(g, s, windows, DateTime.UtcNow);

            // ---- launcher pedindo login, termos ou atualizacao ----
            if (PollLauncher(g, s, procs, windows, gameAlive, gameHasWindow)) return 3;

            // ---- desiste se o jogo chegou a abrir e fechou antes de ficar pronto ----
            // a espera cobre jogos que fecham e reabrem sozinhos (pela loja ou por um atualizador)
            if (stage >= 2 && gameAlive == 0 && !canReopen && !s.Launcher.Present && !s.Launcher.Expecting)
            {
                if (s.GameGoneAt == DateTime.MinValue) s.GameGoneAt = DateTime.UtcNow;
                else if ((DateTime.UtcNow - s.GameGoneAt).TotalSeconds >= (g.LaunchMode == 3 ? GameGoneAbortXbox : LauncherGoneAbort)) return 4;
            }
            else s.GameGoneAt = DateTime.MinValue;

            // ---- desiste se o iniciador local sumiu sem abrir o jogo ----
            if (localInitiator && stage < 2 && !s.Launcher.Present && !s.Launcher.Expecting)
            {
                DateTime now = DateTime.UtcNow;
                if (initiatorCount > 0)
                {
                    if (!initiatorAlive)
                    {
                        if (initGoneAt == DateTime.MinValue) initGoneAt = now;
                        else if ((now - initGoneAt).TotalSeconds >= 3.0) return 1;
                    }
                    else initGoneAt = DateTime.MinValue;
                }
                else if (elapsed >= 15.0)
                {
                    // nada do iniciador apareceu (ex.: o pacote nem chegou a abrir)
                    if (noneSeenAt == DateTime.MinValue) noneSeenAt = now;
                    else if ((now - noneSeenAt).TotalSeconds >= 3.0) return 2;
                }
            }
            return 0;
        }

        // ================= entrega do foco ao jogo =================

        // Escolhe a janela do jogo que esta pronta (nunca a do iniciador).
        // Roda na thread da interface: nao usa espera longa em janela ocupada.
        IntPtr ChooseGameWindow(Game g, LaunchSession s)
        {
            return ChooseGameWindow(g, s, false);
        }

        // allowHung: usado so para voltar a um jogo que ja estava aberto; se a janela
        // dele estiver ocupada (carregando) mas nao houver outra, volta para ela mesmo assim.
        IntPtr ChooseGameWindow(Game g, LaunchSession s, bool allowHung)
        {
            if (g == null || s == null) return IntPtr.Zero;
            if (!AnySessionGameAlive(s, g)) return IntPtr.Zero;
            var live = new HashSet<int>();
            foreach (int pid in (s.GamePids ?? new int[0])) if (IsSessionGameAlive(g, s, pid)) live.Add(pid);
            if (live.Count == 0) return IntPtr.Zero;
            IntPtr recorded;
            lock (s) recorded = s.GameHwnd;
            IntPtr best = IntPtr.Zero, bestHung = IntPtr.Zero;
            long bestScore = -1, bestHungScore = -1;
            bool recordedOk = false;
            foreach (WinInfo w in TopLevelWindows())
            {
                if (!live.Contains(w.Pid) || !w.Visible) continue;
                int ww = w.Right - w.Left, hh = w.Bottom - w.Top;
                // Janela minimizada vira uma barra pequena (ex.: 160x28 no Fallout 4):
                // aceita mesmo assim, so exigindo tamanho minimo quando nao esta minimizada.
                if (!w.Iconic && (ww < 64 || hh < 64)) continue;
                // janela normal e maior tem preferencia; minimizada entra depois
                long score = (w.Iconic ? 0L : (1L << 50)) + (long)ww * hh;
                if (IsHungAppWindow(w.Hwnd))
                {
                    if (score > bestHungScore) { bestHung = w.Hwnd; bestHungScore = score; }
                    continue;
                }
                if (w.Hwnd == recorded) recordedOk = true;
                if (best == IntPtr.Zero || score > bestScore) { best = w.Hwnd; bestScore = score; }
            }
            if (recordedOk) return recorded;
            if (best != IntPtr.Zero) return best;
            return allowHung ? bestHung : IntPtr.Zero;
        }

        bool IsForegroundGame(LaunchSession s)
        {
            if (s == null) return false;
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(fg, out pid);
            return Array.IndexOf(s.GamePids ?? new int[0], (int)pid) >= 0;
        }

        bool ForceForeground(IntPtr h, LaunchSession s)
        {
            if (h == IntPtr.Zero || !IsWindow(h)) return false;
            ForceForegroundWindow(h);
            return IsForegroundGame(s);
        }

        // Traz uma janela para frente sem Alt+Tab: anexa a fila de entrada a thread
        // em primeiro plano, traz para o topo e confere quem esta em primeiro plano de verdade.
        bool ForceForegroundWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindow(h)) return false;
            try { if (IsIconic(h)) ShowWindow(h, SW_RESTORE); } catch { }
            uint curThread = GetCurrentThreadId();
            uint fgPid = 0, targetPid = 0, fgThread = 0, targetThread = 0;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero) fgThread = GetWindowThreadProcessId(fg, out fgPid);
            targetThread = GetWindowThreadProcessId(h, out targetPid);
            bool a1 = false, a2 = false;
            try
            {
                if (fgThread != 0 && fgThread != curThread) a1 = AttachThreadInput(curThread, fgThread, true);
                if (targetThread != 0 && targetThread != curThread) a2 = AttachThreadInput(curThread, targetThread, true);
                BringWindowToTop(h);
                SetForegroundWindow(h);
            }
            catch { }
            finally
            {
                try { if (a2) AttachThreadInput(curThread, targetThread, false); } catch { }
                try { if (a1) AttachThreadInput(curThread, fgThread, false); } catch { }
            }
            if (GetForegroundWindow() == h) return true;
            // segunda tentativa: troca para a janela como o Windows faz pelo botao da barra de tarefas
            try
            {
                SwitchToThisWindow(h, true);
                SetForegroundWindow(h);
            }
            catch { }
            if (GetForegroundWindow() == h) return true;
            // ultima tentativa: sobe e desce do topo sem ativar, depois pede o primeiro plano
            try
            {
                SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                SetForegroundWindow(h);
            }
            catch { }
            return GetForegroundWindow() == h;
        }

        // Chamado na thread da interface quando a janela do jogo ja esta respondendo.
        // So conclui (100%) quando o jogo esta de fato em primeiro plano.
        void TryHandoff(LaunchSession s, Game g)
        {
            if (IsDisposed || s == null || g == null || launchSession != s || s.Cancelled || launching != g) return;
            bool done;
            lock (s) done = s.Presented;
            if (done || closingGame) return;
            int stage;
            lock (s) { stage = s.Stage; }
            if (stage < 3) return;
            if (DateTime.UtcNow < nextHandoffAttemptUtc) return;
            nextHandoffAttemptUtc = DateTime.UtcNow.AddMilliseconds(350);
            IntPtr h = ChooseGameWindow(g, s);
            if (h == IntPtr.Zero) return;
            handoffWaiting = true;
            LeaveTop();
            bool ok = ForceForeground(h, s);
            if (s.Diag != null)
                s.Diag.LogLine("handoff: hwnd=0x" + h.ToInt64().ToString("X") + " primeiroPlano=0x" + GetForegroundWindow().ToInt64().ToString("X") + " confirmado=" + ok);
            if (!ok) { Invalidate(); return; }
            if (IsDisposed || launchSession != s || s.Cancelled || launching != g) return;
            double elapsed = Math.Max(0, (DateTime.UtcNow - launchStartedUtc).TotalSeconds);
            ReachStage(s, 4, elapsed, s.Diag);
            if (!s.Launcher.WasShown) SaveLaunchTimings(g, s); // o tempo do login nao conta
            launchReady = true;
            launchPresented = true;
            handoffWaiting = false;
            closingGame = false;
            LeaveTop();
            lock (s) s.Presented = true;
            GoBehind();
            ClearBackdropCaches();
            Invalidate();
        }

        // "A / Ir ao jogo": atalho manual quando o usuario nao quer esperar.
        void MinimizeForGame()
        {
            if (IsDisposed || launching == null) return;
            LaunchSession s = launchSession;
            IntPtr window = s != null ? ChooseGameWindow(launching, s) : IntPtr.Zero;
            if (window == IntPtr.Zero)
            {
                foreach (IntPtr w in GameWindows()) { if (IsWindow(w)) { window = w; break; } }
            }
            if (window == IntPtr.Zero)
            {
                // ainda sem janela do jogo: mostra o launcher ou deixa o jogo aparecer
                StepAsideForLaunch();
                return;
            }
            LeaveTop();
            launchPresented = true;
            handoffWaiting = false;
            bool ok = s != null && ForceForeground(window, s);
            if (!ok && s == null)
            {
                try { if (IsIconic(window)) ShowWindow(window, ShowNormal); SetForegroundWindow(window); } catch { }
            }
            GoBehind();
            ClearBackdropCaches();
            Invalidate();
        }

        void LaunchNotDetected(string message)
        {
            if (IsDisposed) return;
            Log.WriteLine("[Launch] nao detectado: " + (launching != null ? launching.Title : "?"));
            launching = null;
            launchReady = false;
            handoffWaiting = false;
            launchPresented = false;
            closingGame = false;
            launchSession = null;
            nextHandoffAttemptUtc = DateTime.MinValue;
            TopMost = true;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            Activate();
            BringToFront();
            Invalidate();
            Toast(message ?? "O jogo não foi detectado. Noah Play continua pronto para outro jogo.");
        }

        void RestoreAfterGame()
        {
            if (IsDisposed) return;
            Log.WriteLine("[Launch] jogo encerrado/nao encontrado; voltando a biblioteca: " + (launching != null ? launching.Title : "?"));
            launching = null;
            SyncTaskbar(new List<IntPtr>());
            launchReady = false;
            handoffWaiting = false;
            closingGame = false;
            launchPresented = false;
            launchSession = null;
            nextHandoffAttemptUtc = DateTime.MinValue;
            CloseAssist();
            bool closedFromNoah = closeRequested != null; // o som ja tocou na hora do pedido
            closeRequested = null;
            gameWindow = IntPtr.Zero;
            if (chooseOther) { chooseOther = false; SetCategory("Todos", false); }
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            Activate();
            BringToFront();
            // o foco costuma cair na janela que estava atras do jogo; forca o Noah Play para frente
            // (na tela so da TV nao: quem usa o PC perderia o que esta digitando)
            if (tvScreen == null) try { ForceForegroundWindow(Handle); } catch { }
            lastMousePos = Cursor.Position;
            mousePosInit = true;
            Invalidate();
            Toast("De volta ao Noah Play");
            Game next = pendingGame;
            pendingGame = null;
            if (next != null) StartGame(next);
            else if (!closedFromNoah) SfxGameClosed();
        }

        // ================= progresso por etapas =================

        // Salva os tempos de cada trecho da ultima abertura (segundos):
        // pedido -> iniciador, iniciador -> processo, processo -> janela respondendo, janela -> primeiro plano.
        void SaveLaunchTimings(Game g, LaunchSession s)
        {
            if (g == null || s == null) return;
            double[] a = new double[5];
            lock (s) { for (int i = 0; i < 5; i++) a[i] = s.StageAt[i]; }
            for (int i = 0; i < 5; i++) if (a[i] < 0) return;
            var d = new double[4];
            for (int i = 0; i < 4; i++) d[i] = Math.Max(0.05, a[i + 1] - a[i]);
            config.LaunchTimes[g.Id] = d;
            config.Save();
            if (s.Diag != null)
                s.Diag.LogLine("tempos por etapa salvos: " + d[0].ToString("0.00", CultureInfo.InvariantCulture) + " / " + d[1].ToString("0.00", CultureInfo.InvariantCulture) + " / " +
                    d[2].ToString("0.00", CultureInfo.InvariantCulture) + " / " + d[3].ToString("0.00", CultureInfo.InvariantCulture) + " s");
        }

        // Cada trecho usa o tempo da ultima abertura salvo em config.json e para um pouco
        // antes do proximo marco; 100% so quando o jogo esta em primeiro plano.
        float LaunchProgress()
        {
            if (launchReady) return 1f;
            LaunchSession s = launchSession;
            Game g = launching;
            if (s == null || g == null) return 0f;
            int stage;
            double stageStart;
            lock (s) { stage = s.Stage; stageStart = s.StageAt[stage]; }
            if (stage >= 4) return 1f;
            if (stage < 0) stage = 0;
            double elapsed = Math.Max(0, (DateTime.UtcNow - launchStartedUtc).TotalSeconds);
            double inStage = Math.Max(0, elapsed - Math.Max(0, stageStart));
            double expected = ExpectedSegmentSeconds(g, stage);
            double frac = expected > 0.05 ? 1.0 - Math.Exp(-1.7 * inStage / expected) : 0.0;
            if (frac < 0) frac = 0;
            if (frac > 0.92) frac = 0.92;
            float lo = LaunchStops[stage], hi = LaunchStops[stage + 1];
            return (float)(lo + (hi - lo) * frac);
        }

        double ExpectedSegmentSeconds(Game g, int stage)
        {
            double[] t;
            if (g != null && config.LaunchTimes.TryGetValue(g.Id, out t) && t != null && stage >= 0 && stage < t.Length && t[stage] > 0.05)
                return Math.Min(120.0, t[stage]);
            int mode = g != null ? g.LaunchMode : 0;
            double[] def = mode == 3 ? new double[] { 1.5, 6.0, 12.0, 1.0 }
                : (mode == 1 || mode == 2 || g != null && g.ByStore) ? new double[] { 0.6, 10.0, 10.0, 1.0 }
                : new double[] { 0.4, 2.0, 6.0, 1.0 };
            return def[stage];
        }

        // Texto abaixo da barra: etapa real atual + porcentagem.
        string LaunchStatusText()
        {
            if (closingGame) return "Aguardando o encerramento...";
            if (launchReady) return "100%  ·  Jogo em primeiro plano";
            LaunchSession s = launchSession;
            int stage = 0;
            if (s != null) lock (s) { stage = s.Stage; if (stage > 4) stage = 4; }
            string launcher = WaitingLauncher();
            if (launcher.Length > 0) return "Esperando você no " + launcher;
            int pct = (int)Math.Round(LaunchProgress() * 100f);
            return LaunchStageNames[stage] + "  ·  " + pct + "%";
        }

        // ================= clique opcional em JOGAR no iniciador =================

        static readonly string[] PlayButtonWords = { "JOGAR", "INICIAR", "EXECUTAR", "PLAY", "START", "LAUNCH", "ABRIR" };

        // Texto de um controle de outra janela (GetWindowText nao le controles de outro processo).
        static string ControlTextOf(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(256);
                IntPtr res;
                IntPtr ok = SendMessageTimeout(h, WM_GETTEXT, (IntPtr)sb.Capacity, sb, SMTO_ABORTIFHUNG | SMTO_BLOCK, 150, out res);
                if (ok == IntPtr.Zero) return "";
                return sb.ToString();
            }
            catch { return ""; }
        }

        static bool LooksLikePlayWord(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string t = text.Trim().ToUpperInvariant();
            if (t.Length == 0 || t.Length > 40) return false;
            foreach (string w in PlayButtonWords)
            {
                if (t == w) return true;
                if (w.Length >= 4 && t.StartsWith(w + " ", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // Clica em JOGAR somente dentro da janela do iniciador, que ja foi conferida
        // (processo certo, executavel na pasta confiavel e janela respondendo).
        // 1) prefere um botao de verdade (classe Button) com texto JOGAR/INICIAR/PLAY...
        // 2) senao, em janela de dialogo (#32770), procura os botoes desenhados como
        //    Static sem texto, do mesmo tamanho, empilhados a direita, e clica no de cima.
        bool ClickLauncherPlay(WinInfo w, LaunchSession s, bool logDetails)
        {
            IntPtr parent = w.Hwnd;
            if (s == null || parent == IntPtr.Zero || !IsWindow(parent)) return false;
            RECT client;
            if (!GetClientRect(parent, out client)) return false;
            int cw = client.Right - client.Left, ch = client.Bottom - client.Top;
            if (cw < 100 || ch < 80) return false;

            var children = new List<IntPtr>();
            try
            {
                EnumChildWindows(parent, delegate(IntPtr h, IntPtr l) { children.Add(h); return true; }, IntPtr.Zero);
            }
            catch { }

            var buttons = new List<IntPtr>();
            var playButtons = new List<IntPtr>();
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr h = children[i];
                if (!IsWindowVisible(h)) continue;
                string cls = WindowClassOf(h);
                string txt = ControlTextOf(h);
                RECT r;
                if (!GetWindowRect(h, out r)) continue;
                MapWindowPoints(IntPtr.Zero, parent, ref r, 2);
                int x = r.Left, y = r.Top, rw = r.Right - r.Left, rh = r.Bottom - r.Top;
                int id = 0;
                try { id = GetDlgCtrlID(h); } catch { }
                if (logDetails && s != null && s.Diag != null)
                    s.Diag.LogLine("  controle do iniciador: id=" + id + " classe=\"" + SafeLog(cls) + "\" texto=\"" + SafeLog(txt) + "\" pos=" + x + "," + y + " tamanho=" + rw + "x" + rh);
                if (string.Equals(cls, "Button", StringComparison.OrdinalIgnoreCase))
                {
                    buttons.Add(h);
                    if (LooksLikePlayWord(txt)) playButtons.Add(h);
                }
            }

            IntPtr targetButton = IntPtr.Zero;
            if (playButtons.Count > 0) targetButton = playButtons[0];

            // Botao de verdade com texto de jogar: BM_CLICK resolve.
            if (targetButton != IntPtr.Zero)
            {
                bool ok = PostMessage(targetButton, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                if (ok && s.Diag != null) s.Diag.LogLine("clique em JOGAR: botao do iniciador (BM_CLICK)");
                return ok;
            }

            // Dialogo classico (#32770) com botoes desenhados (Static sem texto, mesmo tamanho, empilhados).
            if (!string.Equals(w.Class, "#32770", StringComparison.OrdinalIgnoreCase)) return false;
            var cands = new List<RECT>();
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr h = children[i];
                if (!IsWindowVisible(h)) continue;
                if (!string.Equals(WindowClassOf(h), "Static", StringComparison.OrdinalIgnoreCase)) continue;
                string txt = ControlTextOf(h);
                if (!string.IsNullOrEmpty(txt.Trim())) continue;
                RECT r;
                if (!GetWindowRect(h, out r)) continue;
                MapWindowPoints(IntPtr.Zero, parent, ref r, 2);
                int x = r.Left, y = r.Top, rw = r.Right - r.Left, rh = r.Bottom - r.Top;
                if (rw < 80 || rw > 400 || rh < 20 || rh > 90) continue;
                if (x < (int)(cw * 0.42) || y < 0 || x + rw > cw + 40 || y + rh > ch + 40) continue;
                cands.Add(r);
            }
            if (cands.Count == 0) return false;
            // Agrupa por tamanho (largura/altura +-2) e alinhamento a esquerda (+-2).
            var bestGroup = new List<RECT>();
            long bestArea = -1;
            var used = new bool[cands.Count];
            for (int i = 0; i < cands.Count; i++)
            {
                if (used[i]) continue;
                RECT a = cands[i];
                int aw = a.Right - a.Left, ah = a.Bottom - a.Top;
                var group = new List<RECT>();
                group.Add(a);
                used[i] = true;
                for (int j = i + 1; j < cands.Count; j++)
                {
                    if (used[j]) continue;
                    RECT b = cands[j];
                    int bw = b.Right - b.Left, bh = b.Bottom - b.Top;
                    if (Math.Abs(bw - aw) > 2 || Math.Abs(bh - ah) > 2) continue;
                    if (Math.Abs(b.Left - a.Left) > 2) continue;
                    group.Add(b);
                    used[j] = true;
                }
                if (group.Count < 2) continue;
                // So vale se estao empilhados na vertical (tops diferentes).
                bool stacked = false;
                for (int p = 0; p < group.Count && !stacked; p++)
                    for (int q = p + 1; q < group.Count; q++)
                        if (Math.Abs(group[p].Top - group[q].Top) > 4) { stacked = true; break; }
                if (!stacked) continue;
                long area = (long)aw * ah;
                if (area > bestArea) { bestArea = area; bestGroup = group; }
            }
            if (bestGroup.Count < 2) return false;
            RECT top = bestGroup[0];
            for (int i = 1; i < bestGroup.Count; i++) if (bestGroup[i].Top < top.Top) top = bestGroup[i];
            int cx = (top.Left + top.Right) / 2, cy = (top.Top + top.Bottom) / 2;
            if (cx < 0) cx = 0; if (cy < 0) cy = 0;
            if (cx >= cw) cx = cw - 1; if (cy >= ch) cy = ch - 1;
            IntPtr lp = (IntPtr)((cy << 16) | (cx & 0xFFFF));
            bool m = PostMessage(parent, WM_MOUSEMOVE, IntPtr.Zero, lp);
            bool d = PostMessage(parent, WM_LBUTTONDOWN, (IntPtr)1, lp);
            bool u = PostMessage(parent, WM_LBUTTONUP, IntPtr.Zero, lp);
            if (s.Diag != null)
                s.Diag.LogLine("clique em JOGAR: coordenadas do iniciador (" + cx + "," + cy + ") enviadas=" + (m && d && u));
            return m && d && u;
        }

        // So tenta clicar quando: o jogo e do Xbox/Store com iniciador separado do jogo,
        // a opcao esta ligada, o processo iniciador e novo e conferido, o jogo ainda nao
        // apareceu e a janela e a do proprio iniciador (visivel, grande e respondendo).
        void TryAutoClickLauncher(Game g, LaunchSession s, List<WinInfo> windows, DateTime now)
        {
            if (g == null || s == null || !s.AllowAutoClick || !s.SkipLauncher) return;
            int launcherPid;
            lock (s) launcherPid = s.InitiatorPid;
            if (launcherPid == 0 || s.Existing.Contains(launcherPid)) return;
            string pname = "";
            try
            {
                using (Process p = Process.GetProcessById(launcherPid))
                {
                    if (p.HasExited) return;
                    pname = p.ProcessName;
                }
            }
            catch { return; }
            if (IsNeverGameProcess(pname)) return;
            if (!string.Equals(pname, s.InitiatorName, StringComparison.OrdinalIgnoreCase)) return;
            string exe = ExePathOfPid(launcherPid);
            if (exe == null || !IsInsideAnyDir(exe, s.TrustedDirs)) return;

            WinInfo best = null;
            long bestArea = -1;
            foreach (WinInfo w in windows)
            {
                if (w.Pid != launcherPid || !w.Visible || w.Iconic || string.IsNullOrEmpty(w.Title)) continue;
                int ww = w.Right - w.Left, hh = w.Bottom - w.Top;
                if (ww < 200 || hh < 120) continue;
                long area = (long)ww * hh;
                if (best == null || area > bestArea) { best = w; bestArea = area; }
            }
            if (best == null) return;
            if (!WindowResponds(best.Hwnd)) return;

            bool firstSight = false;
            lock (s)
            {
                if (s.LauncherHwnd != best.Hwnd)
                {
                    s.LauncherHwnd = best.Hwnd;
                    s.LauncherSinceUtc = now;
                    s.ClickCount = 0;
                    s.LastClickUtc = DateTime.MinValue;
                    firstSight = true;
                }
                if ((now - s.LauncherSinceUtc).TotalMilliseconds < 800) return;
                if (s.ClickCount >= 3) return;
                if (s.LastClickUtc != DateTime.MinValue && (now - s.LastClickUtc).TotalSeconds < 2.6) return;
            }
            if (firstSight && s.Diag != null)
                s.Diag.LogLine("janela do iniciador: pid=" + best.Pid + " hwnd=0x" + best.Hwnd.ToInt64().ToString("X") +
                    " titulo=\"" + SafeLog(best.Title) + "\" classe=\"" + SafeLog(best.Class) + "\" tamanho=" + (best.Right - best.Left) + "x" + (best.Bottom - best.Top));
            int attempt;
            lock (s) attempt = s.ClickCount + 1;
            bool clicked = ClickLauncherPlay(best, s, attempt == 1);
            if (!clicked) return;
            lock (s)
            {
                s.ClickCount++;
                s.LastClickUtc = DateTime.UtcNow;
            }
            if (s.Diag != null) s.Diag.LogLine("clique em JOGAR enviado ao iniciador (tentativa " + attempt + " de 3)");
        }

        // ================= diagnostico da abertura (log.txt) =================

        // Registra, durante a abertura, os processos novos (com o caminho do executavel
        // quando der para ler) e as janelas que aparecem (titulo, classe, tamanho, posicao).
        // O log fica em %APPDATA%\NoahPlay\log.txt, limitado a algumas linhas por abertura.
        class LaunchDiagnostics
        {
            readonly DateTime startUtc = DateTime.UtcNow;
            readonly string gameTitle;
            readonly string[] names;
            readonly string[] trusted;
            readonly string[] gameNames;
            readonly HashSet<int> existing = new HashSet<int>();
            readonly HashSet<int> seenProcs = new HashSet<int>();
            readonly Dictionary<int, string> namesByPid = new Dictionary<int, string>();
            readonly Dictionary<long, string> seenWindows = new Dictionary<long, string>();
            int lines;
            const int MaxLines = 300;

            public LaunchDiagnostics(Game g, string[] names, string[] trustedDirs, string[] gameNames, string initiator)
            {
                gameTitle = g != null ? g.Title : "";
                this.names = names ?? new string[0];
                trusted = trustedDirs ?? new string[0];
                this.gameNames = gameNames ?? new string[0];
                try
                {
                    foreach (ProcEntry pe in SnapshotProcesses())
                    {
                        existing.Add(pe.Pid);
                        namesByPid[pe.Pid] = pe.Name;
                    }
                }
                catch { }
                LogLine("=== diagnostico de abertura: " + SafeLog(gameTitle) + " ===");
                LogLine("g.Watch=[" + string.Join(",", this.names) + "] nomesJogo=[" + string.Join(",", this.gameNames) +
                    "] iniciador=" + (string.IsNullOrEmpty(initiator) ? "(nenhum)" : initiator) + " processosExistentes=" + existing.Count);
                LogLine("pastasConfiaveis=[" + string.Join(" | ", trusted) + "]");
            }

            public void LogLine(string msg)
            {
                try
                {
                    if (lines >= MaxLines) return;
                    lines++;
                    double t = (DateTime.UtcNow - startUtc).TotalSeconds;
                    Log.WriteLine("[Launch +" + t.ToString("0.00", CultureInfo.InvariantCulture) + "s] " + SafeLog(msg));
                }
                catch { }
            }

            public void Poll()
            {
                try
                {
                    if (lines >= MaxLines) return;
                    List<ProcEntry> procs = SnapshotProcesses();
                    var current = new HashSet<int>();
                    foreach (ProcEntry pe in procs)
                    {
                        current.Add(pe.Pid);
                        namesByPid[pe.Pid] = pe.Name;
                        if (existing.Contains(pe.Pid) || seenProcs.Contains(pe.Pid)) continue;
                        seenProcs.Add(pe.Pid);
                        string exe = null;
                        try { exe = ExePathOfPid(pe.Pid); } catch { }
                        LogLine("novo processo: pid=" + pe.Pid + " nome=" + pe.Name + " pai=" + pe.ParentPid + " exe=" + (exe ?? "(ilegivel)"));
                    }
                    foreach (int pid in new List<int>(seenProcs))
                    {
                        if (current.Contains(pid)) continue;
                        seenProcs.Remove(pid);
                        string pn;
                        if (!namesByPid.TryGetValue(pid, out pn)) pn = "?";
                        LogLine("processo terminou: pid=" + pid + " nome=" + pn);
                    }
                    foreach (WinInfo w in TopLevelWindows())
                    {
                        if (!w.Visible || string.IsNullOrEmpty(w.Title)) continue;
                        // janelas que ja estavam abertas (navegador, conversas...) nao interessam e sao da pessoa
                        if (existing.Contains(w.Pid)) continue;
                        string key = "pid=" + w.Pid + " hwnd=0x" + w.Hwnd.ToInt64().ToString("X") + " titulo=\"" + SafeLog(w.Title) +
                            "\" classe=\"" + SafeLog(w.Class) + "\" tamanho=" + (w.Right - w.Left) + "x" + (w.Bottom - w.Top) +
                            " pos=" + w.Left + "," + w.Top + (w.Iconic ? " minimizada" : "");
                        long wk = w.Hwnd.ToInt64();
                        string prev;
                        if (seenWindows.TryGetValue(wk, out prev) && prev == key) continue;
                        seenWindows[wk] = key;
                        string pname;
                        if (!namesByPid.TryGetValue(w.Pid, out pname)) pname = "?";
                        LogLine("janela: " + key + " processo=" + pname);
                    }
                }
                catch { }
            }
        }
    }
}
