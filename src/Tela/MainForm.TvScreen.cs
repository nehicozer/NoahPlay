// ============================================================
//  NOAH PLAY - Noah e jogos na tela so da TV (ver TvScreen.cs)
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);

        // Tela da TV em que o Noah esta, ou null. Lido tambem pela thread que acompanha o jogo.
        volatile Screen tvScreen;

        // ================= som =================

        string tvAudio;          // saida que vai para a TV (null: o Sunshine pega o padrao do Windows)
        bool tvAudioKnown;

        string TvAudio()
        {
            if (!tvAudioKnown) { tvAudio = Tv.StreamAudioDevice(); tvAudioKnown = true; }
            return tvAudio;
        }

        // Jogo na TV toca na saida da TV; no monitor (ou sem transmissao), no padrao do PC.
        // Chamado enquanto o jogo abre e roda. Nao usa a interface.
        void RouteGameAudio(Game g, LaunchSession s)
        {
            int[] pids = s.GamePids ?? new int[0];
            if (pids.Length == 0 || TvAudio() == null) return;
            if (s.StaysOnMonitor == null) s.StaysOnMonitor = StaysOnMonitor(g);
            // pediu para fechar: volta ao padrao antes, porque depois de fechado nao ha como
            bool closing = closeRequested == g && (DateTime.UtcNow - closeRequestedAt).TotalSeconds < 20;
            bool toTv = tvScreen != null && s.StaysOnMonitor == false && !closing;
            foreach (int pid in pids) if (IsSessionGameAlive(g, s, pid)) AppAudio.Route(pid, TvAudio(), toTv);
        }

        // Antes de fechar o jogo ou o Noah: o Windows guarda a saida, e fora da TV ele ficaria mudo.
        void RestoreGameAudio()
        {
            LaunchSession s = launchSession;
            if (s == null || launching == null || TvAudio() == null) return;
            foreach (int pid in (s.GamePids ?? new int[0])) if (IsSessionGameAlive(launching, s, pid)) AppAudio.Route(pid, TvAudio(), false);
        }

        // ================= barra de tarefas do monitor =================
        // Com o jogo na TV, um clique no icone dele ou no do Noah levaria o mouse e o teclado para la.
        // O icone sai da barra; para fechar um jogo travado fica o do Noah perto do relogio.

        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
        }

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarListCom { }

        ITaskbarList taskbar;
        readonly HashSet<IntPtr> offTaskbar = new HashSet<IntPtr>();
        NotifyIcon tvTray;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);

        readonly List<IntPtr> hiddenBars = new List<IntPtr>();

        // Com "mostrar a barra em todos os monitores", o Windows poe uma barra na tela da TV, por cima
        // do jogo que nao esta com o foco. Ela fica escondida enquanto a tela existe.
        void SyncTvBar()
        {
            Screen tv = tvScreen;
            if (tv == null)
            {
                foreach (IntPtr h in hiddenBars) ShowWindow(h, 8 /* mostrar sem ativar */);
                hiddenBars.Clear();
                return;
            }
            IntPtr bar = IntPtr.Zero;
            while ((bar = FindWindowExW(IntPtr.Zero, bar, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            {
                if (Screen.FromHandle(bar).DeviceName != tv.DeviceName) continue;
                ShowWindow(bar, 0 /* esconder */);
                if (!hiddenBars.Contains(bar)) hiddenBars.Add(bar);
            }
        }

        // Chamado enquanto o jogo roda. Nao usa a interface.
        void HideGameFromTaskbar(Game g, LaunchSession s)
        {
            Screen tv = tvScreen;
            var onTv = new List<IntPtr>();
            if (tv != null)
                foreach (WinInfo w in TopLevelWindows())
                    if (w.Visible && IsSessionGameAlive(g, s, w.Pid) && Screen.FromHandle(w.Hwnd).DeviceName == tv.DeviceName)
                        onTv.Add(w.Hwnd);
            Ui(delegate { if (launchSession == s && launching == g) SyncTaskbar(onTv); });
        }

        // Deixa fora da barra o Noah (se esta na TV) e as janelas de jogo dadas; devolve as outras.
        // Repetido a cada volta, porque o Windows recoloca o botao quando a janela e ativada.
        void SyncTaskbar(List<IntPtr> games)
        {
            SyncTvBar();
            var want = new List<IntPtr>(games);
            if (tvScreen != null) want.Add(Handle);
            if (want.Count == 0 && offTaskbar.Count == 0) return;
            try
            {
                if (taskbar == null) { taskbar = (ITaskbarList)new TaskbarListCom(); taskbar.HrInit(); }
                foreach (IntPtr h in offTaskbar) if (!want.Contains(h)) taskbar.AddTab(h);
                offTaskbar.Clear();
                foreach (IntPtr h in want) { taskbar.DeleteTab(h); offTaskbar.Add(h); }
            }
            catch (Exception ex) { Log.Error("barra de tarefas", ex); }
            ShowTvTray(games.Count > 0 || tvScreen != null); // Noah na TV tambem precisa do "Trazer para o monitor"
        }

        void ShowTvTray(bool show)
        {
            if (!show) { if (tvTray != null) tvTray.Visible = false; return; }
            if (tvTray == null)
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add("Trazer para o monitor", null, delegate { BringBackFromTv(); });
                menu.Items.Add("Fechar o jogo que est\u00e1 na TV", null, delegate
                {
                    Game g = launching;
                    if (g == null) return;
                    if (MessageBox.Show("Fechar " + g.Title + " agora?\nO que n\u00e3o foi salvo no jogo se perde.", "Noah Play",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, MessageBoxOptions.DefaultDesktopOnly) != DialogResult.Yes) return;
                    if (launching != g) return;
                    closeRequested = launching; // encerra o processo, sem pedir ao jogo (a pessoa ja confirmou)
                    closeRequestedAt = DateTime.UtcNow;
                    pendingGame = null;
                    ChooseOtherGame();
                });
                tvTray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "Noah Play: jogo na TV", ContextMenuStrip = menu };
                tvTray.DoubleClick += delegate { BringBackFromTv(); };
            }
            tvTray.Visible = true;
        }

        // TV desligada com a transmissao ainda aberta: a tela virtual continua e as janelas ficam nela.
        volatile bool broughtBack;

        void BringBackFromTv()
        {
            broughtBack = true; // ate a tela da TV mudar ou a TV pedir o Noah
            foreach (IntPtr h in new List<IntPtr>(offTaskbar)) MoveToTv(h, Screen.PrimaryScreen);
            RestoreGameAudio();
            UpdateTvScreen();
            SyncTaskbar(new List<IntPtr>());
            Log.WriteLine("[TV] janelas trazidas para o monitor");
        }

        // Ao fechar o Noah: nada fica escondido.
        void RestoreTaskbar()
        {
            tvScreen = null;
            RouteOwnAudio(false);
            SyncTaskbar(new List<IntPtr>());
            if (tvTray != null) { tvTray.Dispose(); tvTray = null; }
        }

        void RouteOwnAudio(bool toTv)
        {
            if (AppAudio.Route(System.Diagnostics.Process.GetCurrentProcess().Id, TvAudio(), toTv)) Sounds.Reopen();
        }

        void UpdateTvScreen()
        {
            Screen tv = TvScreen.Find();
            tvScreen = !broughtBack && tv != null && tv.DeviceName == Screen.FromControl(this).DeviceName ? tv : null;
            if (tvScreen == null) tvAudioKnown = false; // a configuracao do Sunshine pode mudar entre transmissoes
            if (TvScreen.Enabled) RouteOwnAudio(tvScreen != null);
            if (launching == null) SyncTaskbar(new List<IntPtr>()); // com jogo aberto, quem cuida e o acompanhamento
        }

        // A TV pediu o Noah: leva a janela para a tela dela, se houver.
        void ShowOnTv()
        {
            broughtBack = false;
            Screen tv = TvScreen.Find();
            if (tv != null && tv.DeviceName != Screen.FromControl(this).DeviceName)
            {
                quietMove = launching != null; // com jogo aberto, o foco continua nele
                try
                {
                    if (launching == null) { WindowState = FormWindowState.Normal; Bounds = tv.Bounds; }
                    else SetWindowPos(Handle, new IntPtr(1), tv.Bounds.X, tv.Bounds.Y, tv.Bounds.Width, tv.Bounds.Height, 0x0010);
                }
                finally { quietMove = false; }
            }
            if (launching == null) RestoreMain();
            UpdateTvScreen();
        }

        // Mudou alguma tela do Windows. Se a da TV sumiu, a transmissao acabou: o Noah nao pode
        // cair por cima do que a pessoa esta fazendo no monitor.
        void TvScreenChanged()
        {
            bool was = tvScreen != null;
            broughtBack = false;
            UpdateTvScreen();
            if (!was || tvScreen != null) return;
            Log.WriteLine("[TV] a tela da TV desligou");
            if (launching == null) { CloseAssist(); LeaveTop(); WindowState = FormWindowState.Minimized; }
            else GoBehind();
        }

        // Jogo que o Noah nao move: Riot, CS2 e os que tem antitrapaca ficam como a pessoa deixou.
        static bool StaysOnMonitor(Game g) { return KeepsOwnWindow(g) || HasAntiCheat(g.Dir); }

        // Chamado enquanto o jogo roda. Nao usa a interface.
        void KeepGameOnTv(Game g, LaunchSession s)
        {
            Screen tv = tvScreen;
            if (tv == null) { s.Tv = new TvMove(); return; }
            // controle ligado ou desligado no meio pode jogar o jogo para o monitor: vale insistir de novo
            int pads = pad.Plugged();
            if (pads != s.TvPads) { if (s.TvPads >= 0) s.Tv = new TvMove(); s.TvPads = pads; }
            if (s.Tv.Settled) return;
            if (s.StaysOnMonitor == null) s.StaysOnMonitor = StaysOnMonitor(g);
            if (s.StaysOnMonitor == true) return;
            DateTime now = DateTime.UtcNow;
            bool onTv = false, away = false, moved = false, may = s.Tv.MayMove(now);
            foreach (WinInfo w in TopLevelWindows())
            {
                if (!w.Visible || w.Iconic || w.Width < 320 || w.Height < 240 || !IsSessionGameAlive(g, s, w.Pid)) continue;
                if (Screen.FromHandle(w.Hwnd).DeviceName == tv.DeviceName) { onTv = true; continue; }
                away = true; // so a proxima volta diz se o pedido pegou
                if (may && !IsHungAppWindow(w.Hwnd)) moved |= MoveToTv(w.Hwnd, tv);
            }
            if (moved && s.Diag != null) s.Diag.LogLine("janela do jogo levada para a tela da TV (tentativa " + (s.Tv.Tries + 1) + ")");
            s.Tv.Seen(now, onTv && !away, moved);
        }

        // false = ja estava la
        static bool MoveToTv(IntPtr h, Screen tv)
        {
            Screen from = Screen.FromHandle(h);
            RECT r;
            if (from.DeviceName == tv.DeviceName || !GetWindowRect(h, out r)) return false;
            Rectangle to = Placement(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), from.Bounds, tv.Bounds);
            bool zoomed = IsZoomed(h);
            if (zoomed) ShowWindow(h, SW_RESTORE);
            // sem mudar a ordem nem o foco, sem esperar o jogo
            bool ok = SetWindowPos(h, IntPtr.Zero, to.X, to.Y, to.Width, to.Height, 0x0004 | 0x0010 | 0x4000);
            if (zoomed) ShowWindow(h, 3 /* maximizada */);
            return ok;
        }

        // Tela cheia continua tela cheia; janela menor vai para o meio, sem passar das bordas.
        internal static Rectangle Placement(Rectangle window, Rectangle from, Rectangle tv)
        {
            if (window.Width >= from.Width && window.Height >= from.Height) return tv;
            int w = Math.Min(window.Width, tv.Width), h = Math.Min(window.Height, tv.Height);
            return new Rectangle(tv.X + (tv.Width - w) / 2, tv.Y + (tv.Height - h) / 2, w, h);
        }

        // ================= ligar e desligar, nas Configuracoes =================

        void ToggleTvScreen()
        {
            if (preparingTv) return;
            bool on = !TvScreen.Enabled;
            if (on && !Licenca.Plus) { OfferPlus("Jogo só na TV"); return; }
            string service, root;
            if (on && (!TvScreen.Installed || !Tv.FindSunshine(out service, out root))) { PrepareTv(); return; } // o assistente instala o que falta
            if (tvScreen != null || Sounds.StreamingToTv()) { Sfx("aviso"); Toast("Encerre a transmissão na TV antes de mudar isso."); toastUntil = time + 8f; return; }
            Sfx("confirmar");
            preparingTv = true;
            LeaveTop(); // a pergunta do Windows precisa aparecer na frente
            Toast("Se o Windows perguntar, escolha Sim.");
            Invalidate();
            var t = new Thread(delegate()
            {
                int result = Tv.Failed;
                try { result = Tv.PrepareScreen(on); } catch (Exception ex) { Log.Error("tela da TV", ex); }
                if (result == Tv.Ok) TvScreen.Remember(on);
                Ui(delegate
                {
                    preparingTv = false;
                    if (launching == null) RestoreMain();
                    sunshineOn = DetectSunshine();
                    Toast(result == Tv.Ok ? (on ? "Pronto! O jogo aparece só na TV, e o monitor fica livre." : "Pronto! A TV volta a mostrar o monitor do PC.") :
                        result == Tv.NotInstalled ? "Não encontrei o Sunshine instalado neste PC." :
                        result == Tv.Cancelled ? "Permissão negada: nada mudou." :
                        result == TvScreen.NoScreen ? "O Sunshine não encontrou a tela virtual. Nada mudou." :
                        "Não consegui mudar a tela da TV. Veja o log.txt.");
                    toastUntil = time + 8f;
                    Invalidate();
                });
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
