// ============================================================
//  NOAH PLAY - Noah e jogos na tela so da TV (ver TvScreen.cs)
// ============================================================
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);

        const int TvMoveTries = 3; // se o jogo volta sozinho para o monitor, nao fica brigando com ele

        // Tela da TV em que o Noah esta, ou null. Lido tambem pela thread que acompanha o jogo.
        volatile Screen tvScreen;

        void UpdateTvScreen()
        {
            Screen tv = TvScreen.Find();
            tvScreen = tv != null && tv.DeviceName == Screen.FromControl(this).DeviceName ? tv : null;
        }

        // A TV pediu o Noah: leva a janela para a tela dela, se houver.
        void ShowOnTv()
        {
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
            if (tv == null) { s.TvMoves = 0; return; }
            if (s.TvMoves >= TvMoveTries) return;
            if (s.StaysOnMonitor == null) s.StaysOnMonitor = StaysOnMonitor(g);
            if (s.StaysOnMonitor == true) return;
            foreach (WinInfo w in TopLevelWindows())
            {
                if (!w.Visible || w.Iconic || w.Width < 320 || w.Height < 240 || !IsSessionGameAlive(g, s, w.Pid)) continue;
                if (IsHungAppWindow(w.Hwnd) || !MoveToTv(w.Hwnd, tv)) continue;
                s.TvMoves++;
                if (s.Diag != null) s.Diag.LogLine("janela do jogo levada para a tela da TV (" + s.TvMoves + ")");
            }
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
            if (on && !TvScreen.Installed) { Sfx("aviso"); Toast("Falta instalar a tela virtual (Virtual Display Driver) neste PC."); toastUntil = time + 8f; return; }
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
