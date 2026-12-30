using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NoahPlay
{
    // Launcher que precisa da pessoa (login, termos, atualizacao): enquanto o jogo ainda nao tem
    // janela, o Noah sai da frente dele, continua esperando o jogo e volta quando o launcher some.
    public partial class MainForm
    {
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        const int DWMWA_CLOAKED = 14;

        const double LauncherWaitDirect = 4;     // o exe do jogo ja fechou: so resta o launcher
        const double LauncherWaitUrl = 8;        // Steam, Epic, Riot: janelas de passagem sao comuns
        const double LauncherWaitLoading = 12;   // jogo rodando sem janela, ou clique automatico em andamento
        const double LauncherWaitXbox = 15;      // a tela do Xbox costuma ser so a abertura do jogo
        const double LauncherGoneAbort = 45;     // launcher fechado e nada de jogo
        const double LauncherSilentAbort = 90;   // launcher aberto, sem janela e sem jogo
        const double FamilyGoneAbort = 8;        // nem jogo, nem launcher
        const double GameGoneAbortXbox = 15;     // jogo do Xbox abriu e fechou: nenhum launcher vai reabri-lo

        // nome do processo -> nome que a pessoa conhece
        static readonly Dictionary<string, string> LauncherNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "steam", "Steam" }, { "steamwebhelper", "Steam" },
            { "epicgameslauncher", "Epic Games" }, { "epicwebhelper", "Epic Games" },
            { "riotclientux", "Riot Client" }, { "riotclientservices", "Riot Client" }, { "riotclient", "Riot Client" }, { "riot client", "Riot Client" },
            { "xboxpcapp", "Xbox" }, { "gamingservicesui", "Xbox" },
            { "eadesktop", "EA app" }, { "ealauncher", "EA app" }, { "ealaunchhelper", "EA app" }, { "origin", "Origin" },
            { "upc", "Ubisoft Connect" }, { "uplay", "Ubisoft Connect" }, { "ubisoftconnect", "Ubisoft Connect" },
            { "ubisoftgamelauncher", "Ubisoft Connect" }, { "uplaywebcore", "Ubisoft Connect" },
            { "galaxyclient", "GOG Galaxy" }, { "battle.net", "Battle.net" },
            { "rockstargameslauncher", "Rockstar Games" }, { "launcherpatcher", "Rockstar Games" },
            { "bethesdanetlauncher", "Bethesda.net" }, { "paradoxlauncher", "Paradox" }
        };

        // So a thread que acompanha a abertura mexe aqui, menos Shown e Name.
        class LauncherTrack
        {
            public HashSet<IntPtr> VisibleBefore = new HashSet<IntPtr>(); // janelas de antes do pedido
            public HashSet<int> Related = new HashSet<int>();             // processos nascidos desta abertura
            public List<string> Dirs = new List<string>();                // pastas dos launchers chamados
            public DateTime SeenAt = DateTime.MinValue, MissingAt = DateTime.MinValue, FamilyGoneAt = DateTime.MinValue;
            public IntPtr Pending = IntPtr.Zero, Asked = IntPtr.Zero;
            public DateTime PendingAt = DateTime.MinValue;
            public string Expected;           // launcher que a pasta do jogo indica, ou ""
            public bool WasShown;
            public bool Expecting;            // o launcher chamado segue aberto e ainda pode abrir o jogo
            public volatile bool Present;     // ha janela de launcher esperando
            public volatile bool OnScreen;    // o Noah saiu da frente dela
            public volatile string Name = "";
            public long Window;               // hwnd, lido tambem pela interface
        }

        static void RememberVisibleWindows(LaunchSession s)
        {
            foreach (WinInfo w in TopLevelWindows()) if (w.Visible && !w.Iconic) s.Launcher.VisibleBefore.Add(w.Hwnd);
        }

        static bool IsCloaked(IntPtr h)
        {
            try { int v; return DwmGetWindowAttribute(h, DWMWA_CLOAKED, out v, 4) == 0 && v != 0; }
            catch { return false; }
        }

        static bool IsBackgroundHelper(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.IndexOf("service", StringComparison.Ordinal) >= 0 || n.EndsWith("svc") || n.IndexOf("crash", StringComparison.Ordinal) >= 0 || n == "conhost";
        }

        // A loja deixa marcas na pasta do jogo. Serve quando o launcher ja estava aberto e o jogo so
        // entregou o pedido a ele: nenhum processo novo fica de pe para contar a historia.
        static string LauncherOfFolder(Game g)
        {
            try
            {
                string dir = g.Dir;
                if (string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(g.Exe)) dir = Path.GetDirectoryName(g.Exe);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";
                if (File.Exists(Path.Combine(dir, "uplay_install.state")) || File.Exists(Path.Combine(dir, "upc_r2_loader64.dll"))) return "Ubisoft Connect";
                if (Directory.Exists(Path.Combine(dir, "__Installer"))) return "EA app";
            }
            catch { }
            return "";
        }

        // Este processo e o launcher que o jogo chamou?
        static bool IsCalledLauncher(LauncherTrack t, ProcEntry pe)
        {
            string nice;
            if (!LauncherNames.TryGetValue(pe.Name ?? "", out nice)) return false;
            if (t.Expected.Length > 0 && t.Expected == nice) return true;
            if (t.Dirs.Count == 0) return false;
            string exe = ExePathOfPid(pe.Pid);
            return exe != null && ContainsName(t.Dirs, Path.GetDirectoryName(exe));
        }

        // Uma passada. Devolve true quando nao resta nem jogo, nem launcher para esperar.
        bool PollLauncher(Game g, LaunchSession s, List<ProcEntry> procs, List<WinInfo> windows, int gameAlive, bool gameHasWindow)
        {
            LauncherTrack t = s.Launcher;
            DateTime now = DateTime.UtcNow;
            if (t.Expected == null) t.Expected = g.LaunchMode == 0 ? LauncherOfFolder(g) : "";
            var byPid = new Dictionary<int, ProcEntry>();
            foreach (ProcEntry pe in procs) byPid[pe.Pid] = pe;

            // ---- processos que nasceram desta abertura ----
            bool initiatorSeen;
            foreach (ProcEntry pe in procs)
            {
                if (pe.Pid <= 0 || s.Existing.Contains(pe.Pid) || t.Related.Contains(pe.Pid)) continue;
                bool fromInitiator, known = LauncherNames.ContainsKey(pe.Name ?? "");
                lock (s) fromInitiator = s.InitiatorPids.Contains(pe.ParentPid);
                ProcEntry parent;
                bool fromLauncher = byPid.TryGetValue(pe.ParentPid, out parent) && LauncherNames.ContainsKey(parent.Name ?? "");
                if (!known && !fromInitiator && !fromLauncher && !t.Related.Contains(pe.ParentPid)) continue;
                t.Related.Add(pe.Pid);
                if (known)
                {
                    string exe = ExePathOfPid(pe.Pid);
                    if (exe != null) AddTrustedDir(t.Dirs, Path.GetDirectoryName(exe));
                }
            }
            lock (s) initiatorSeen = s.InitiatorPids.Count > 0;

            // ---- janela de launcher esperando a pessoa ----
            WinInfo best = null;
            if (!gameHasWindow)
            {
                IntPtr fg = GetForegroundWindow();
                foreach (WinInfo w in windows)
                {
                    // minimizada so conta se o jogo chamou um launcher que ja estava aberto assim
                    bool minimized = w.Iconic && g.LaunchMode == 0 && !t.WasShown;
                    if (!w.Visible || w.Title.Length == 0 || (!minimized && (w.Iconic || w.Width < 240 || w.Height < 160))) continue;
                    if (w.Title.IndexOf("splash", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    ProcEntry pe;
                    if (!byPid.TryGetValue(w.Pid, out pe) || w.Pid == (int)OwnPid) continue;
                    bool initiator;
                    lock (s) initiator = s.InitiatorIsLauncher && s.InitiatorPids.Contains(w.Pid);
                    if (!initiator && !LauncherNames.ContainsKey(pe.Name ?? "") && !t.Related.Contains(w.Pid)) continue;
                    if (minimized || t.VisibleBefore.Contains(w.Hwnd))
                    {
                        // ja estava aberta antes: so interessa se foi este launcher que o jogo chamou
                        if (g.LaunchMode != 0 || !IsCalledLauncher(t, pe)) continue;
                    }
                    if (IsCloaked(w.Hwnd) || IsHungAppWindow(w.Hwnd)) continue;
                    if (w.Hwnd == fg) { best = w; break; }
                    if (best == null || (best.Iconic && !w.Iconic) || (best.Iconic == w.Iconic && (long)w.Width * w.Height > (long)best.Width * best.Height)) best = w;
                }
            }

            if (best != null)
            {
                string process = byPid[best.Pid].Name ?? "", nice;
                if (!LauncherNames.TryGetValue(process, out nice)) nice = "launcher do jogo";
                t.MissingAt = DateTime.MinValue;
                if (t.SeenAt == DateTime.MinValue) t.SeenAt = now;
                if (t.Pending != best.Hwnd) { t.Pending = best.Hwnd; t.PendingAt = now; }
                t.Name = nice;
                System.Threading.Interlocked.Exchange(ref t.Window, best.Hwnd.ToInt64());
                t.Present = true;

                double wait = g.LaunchMode == 0 ? LauncherWaitDirect : LauncherWaitUrl;
                bool initiator;
                lock (s) initiator = s.InitiatorPids.Contains(best.Pid);
                if (gameAlive > 0 || best.Iconic || (initiator && s.AllowAutoClick && s.SkipLauncher)) wait = LauncherWaitLoading;
                if (string.Equals(process, "gamingservicesui", StringComparison.OrdinalIgnoreCase)) wait = LauncherWaitXbox;
                // cada janela so e trazida uma vez: depois disso a pessoa manda no foco
                if (t.Asked != best.Hwnd && (now - t.SeenAt).TotalSeconds >= wait && (now - t.PendingAt).TotalSeconds >= 1)
                {
                    t.Asked = best.Hwnd;
                    t.WasShown = true;
                    if (s.Diag != null)
                        s.Diag.LogLine("launcher esperando a pessoa: " + process + " hwnd=0x" + best.Hwnd.ToInt64().ToString("X") +
                            " titulo=\"" + SafeLog(best.Title) + "\" " + best.Width + "x" + best.Height + "; o Noah saiu da frente");
                    Ui(delegate { ShowLauncherWindow(s, g); });
                }
            }
            else
            {
                if (t.MissingAt == DateTime.MinValue) t.MissingAt = now;
                if ((now - t.MissingAt).TotalSeconds >= 1.5)
                {
                    t.SeenAt = DateTime.MinValue;
                    t.Pending = t.Asked = IntPtr.Zero;
                    t.Present = false;
                    if (t.OnScreen && !gameHasWindow)
                    {
                        t.OnScreen = false;
                        if (s.Diag != null) s.Diag.LogLine("a janela do launcher fechou; esperando o jogo");
                        Ui(delegate { ReturnFromLauncher(s, g); });
                    }
                }
            }

            // ---- nada mais para esperar? (so nos jogos de pasta: exe direto ou pela loja dele) ----
            if (g.LaunchMode != 0 || (!initiatorSeen && !g.ByStore) || gameAlive > 0 || best != null)
            {
                t.FamilyGoneAt = DateTime.MinValue;
                t.Expecting = false;
                return false;
            }
            bool family = false;
            foreach (int pid in t.Related)
            {
                ProcEntry pe;
                if (byPid.TryGetValue(pid, out pe) && !IsBackgroundHelper(pe.Name)) { family = true; break; }
            }
            // launcher que ja estava aberto: o jogo so entregou o pedido a ele
            if (!family)
                foreach (ProcEntry pe in procs)
                {
                    if (!IsBackgroundHelper(pe.Name) && IsCalledLauncher(t, pe)) { family = true; break; }
                }
            if (family) t.FamilyGoneAt = DateTime.MinValue;
            else if (t.FamilyGoneAt == DateTime.MinValue) t.FamilyGoneAt = now;
            if (!family && (now - t.FamilyGoneAt).TotalSeconds >= FamilyGoneAbort) return true;
            bool tired = t.MissingAt != DateTime.MinValue && (now - t.MissingAt).TotalSeconds >= (t.WasShown ? LauncherGoneAbort : LauncherSilentAbort);
            t.Expecting = family && !tired;
            return tired;
        }

        // Traz o launcher para a frente. A tela de abertura continua atras, com Esc para cancelar.
        bool ShowLauncherWindow(LaunchSession s, Game g)
        {
            if (IsDisposed || s == null || s.Cancelled || launchSession != s || launching != g || launchReady) return false;
            IntPtr h = new IntPtr(System.Threading.Interlocked.Read(ref s.Launcher.Window));
            if (!s.Launcher.Present || !IsWindow(h) || IsHungAppWindow(h)) return false;
            s.Launcher.OnScreen = true;
            LeaveTop();
            Screen tv = tvScreen;
            if (tv != null && !KeepsOwnWindow(g)) MoveToTv(h, tv); // quem esta na TV precisa ver o que ele pede
            bool ok = ForceForegroundWindow(h);
            if (s.Diag != null) s.Diag.LogLine("launcher na frente: confirmado=" + ok);
            Invalidate();
            return true;
        }

        void ReturnFromLauncher(LaunchSession s, Game g)
        {
            if (IsDisposed || s.Cancelled || launchSession != s || launching != g || launchReady || launchPresented) return;
            TopMost = true;
            Activate();
            Invalidate();
        }

        // "Ir ao jogo" sem jogo pronto: mostra o launcher ou so sai da frente. A abertura continua
        // valendo (a biblioteca nao aparece travada por tras) e Esc ainda cancela.
        void StepAsideForLaunch()
        {
            LaunchSession s = launchSession;
            if (ShowLauncherWindow(s, launching)) return;
            LeaveTop();
            GoBehind();
            Invalidate();
        }

        bool CanGoToGame
        {
            get { return handoffWaiting || WaitingLauncher().Length > 0 || (DateTime.UtcNow - launchStartedUtc).TotalSeconds >= 20; }
        }

        // Launcher que esta na frente, ou "" se nao ha nenhum.
        string WaitingLauncher()
        {
            LaunchSession s = launchSession;
            return s != null && !launchReady && !closingGame && s.Launcher.OnScreen ? s.Launcher.Name : "";
        }
    }
}
