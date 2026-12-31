// ============================================================
//  NOAH PLAY - tela do PIN da TV
//  Abre sozinha quando o Moonlight pede o PIN, ou em
//  Configuracoes > Tela > PIN da TV. Teclado, controle e mouse.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        PinForm pinForm;
        readonly HashSet<string> pinSeen = new HashSet<string>(); // pedidos que ja abriram a tela
        System.Threading.Timer pinWatch;
        int pinBusy;

        // Procura, de 3 em 3 segundos, uma TV esperando o PIN. So depois que o Noah tem acesso ao Sunshine.
        void StartPinWatch()
        {
            if (pinWatch != null) return;
            pinWatch = new System.Threading.Timer(delegate
            {
                if (Interlocked.Exchange(ref pinBusy, 1) == 1) return;
                try
                {
                    if (launching != null || !Licenca.Plus || !SunshineApi.HasLogin) return; // com jogo aberto, nada de rede
                    List<string> ids = SunshineApi.Pending();
                    if (ids.Count == 0) return;
                    Ui(delegate
                    {
                        string id = ids[ids.Count - 1];
                        if (pinSeen.Contains(id) || pinForm != null) return;
                        // no meio de um jogo ou de outra tela, espera a proxima volta
                        if (launching != null || splashActive || preparingTv || feedback != null || assist != null) return;
                        pinSeen.Add(id);
                        if (!Focused) RestoreMain();
                        OpenPin();
                    });
                }
                catch (Exception ex) { Log.Error("esperar o PIN da TV", ex); }
                finally { pinBusy = 0; }
            }, null, 3000, 3000);
        }

        void OpenPin()
        {
            if (!Licenca.Plus) { OfferPlus("Jogar na TV"); return; }
            string service, root;
            if (pinForm != null || launching != null || splashActive || feedback != null || assist != null) return;
            if (!Tv.FindSunshine(out service, out root)) { Toast("Primeiro prepare a TV: aperte F7."); return; }
            showHelp = false;
            exitConfirm = false;
            Sfx("confirmar");
            pinForm = new PinForm(this);
            pinForm.Show(this);
            pinForm.Activate();
        }

        class PinForm : Form
        {
            readonly MainForm owner;
            readonly int[] digits = { 0, 0, 0, 0 };
            int at;                     // casa escolhida
            bool sending, askReset, done;
            string message = "";
            RectangleF panel, ok, cancel;
            readonly RectangleF[] boxes = new RectangleF[4];
            readonly float u;

            public PinForm(MainForm main)
            {
                owner = main;
                u = Math.Min(main.U * 1.2f, Math.Min(main.ClientSize.Width / 1000f, main.ClientSize.Height / 640f));
                Text = "PIN da TV";
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                TopMost = main.TopMost;
                Bounds = main.Bounds;
                BackColor = Color.FromArgb(9, 13, 24);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer, true);
                FormClosed += delegate
                {
                    if (owner.pinForm == this) owner.pinForm = null;
                    owner.homeInputAt = owner.time;
                    if (!owner.IsDisposed) owner.Activate();
                };
                // ja liga o Noah ao Sunshine, para saber se vai precisar de permissao
                Work(delegate { return SunshineApi.Connect(); }, delegate(SunshineApi.State s)
                {
                    if (s == SunshineApi.State.Locked) AskReset();
                    else if (s == SunshineApi.State.Offline) message = "O Sunshine não respondeu. Aperte F7 para ligar e tente de novo.";
                });
            }

            void AskReset()
            {
                askReset = true;
                message = "O Sunshine deste PC já tem uma senha. Para digitar o PIN aqui, o Noah precisa criar a dele. A senha antiga da página do Sunshine deixa de valer. O Windows vai pedir permissão: clique em Sim.";
            }

            void Work(Func<SunshineApi.State> job, Action<SunshineApi.State> then)
            {
                sending = true;
                var t = new Thread(delegate()
                {
                    SunshineApi.State s = SunshineApi.State.Offline;
                    try { s = job(); }
                    catch (Exception ex) { Log.Error("PIN da TV", ex); }
                    owner.Ui(delegate
                    {
                        if (IsDisposed) return;
                        sending = false;
                        then(s);
                        Invalidate();
                    });
                });
                t.IsBackground = true;
                t.Start();
            }

            void Send()
            {
                if (sending) return;
                if (done) { Close(); return; }
                if (askReset) { Reset(); return; }
                string pin = "" + digits[0] + digits[1] + digits[2] + digits[3];
                message = "Enviando...";
                Invalidate();
                Work(delegate { return SunshineApi.SendPin(pin); }, delegate(SunshineApi.State s)
                {
                    if (s == SunshineApi.State.Ok) { done = true; message = "Pronto! A TV está pareada com este PC."; owner.Sfx("confirmar"); }
                    else if (s == SunshineApi.State.Locked) AskReset();
                    else
                    {
                        owner.Sfx("erro");
                        message = s == SunshineApi.State.Offline ? "O Sunshine não respondeu. Aperte F7 e tente de novo."
                            : "Não deu certo. No Moonlight, escolha este PC de novo e digite aqui o número novo que aparecer.";
                    }
                });
            }

            // o Sunshine ja tinha senha: o Noah troca pela dele (pede permissao do Windows)
            void Reset()
            {
                string password = SunshineApi.NewPassword();
                message = "Se o Windows perguntar, clique em Sim.";
                TopMost = false;
                owner.LeaveTop();
                Invalidate();
                Work(delegate
                {
                    if (Tv.ResetLogin(password) != Tv.Ok) return SunshineApi.State.Refused;
                    SunshineApi.SaveLogin(password);
                    for (int i = 0; i < 20; i++) // o Sunshine esta religando
                    {
                        SunshineApi.State s = SunshineApi.Connect();
                        if (s == SunshineApi.State.Ok || s == SunshineApi.State.Old) return SunshineApi.State.Ok;
                        Thread.Sleep(1000);
                    }
                    return SunshineApi.State.Offline;
                }, delegate(SunshineApi.State s)
                {
                    owner.RestoreMain();
                    TopMost = owner.TopMost;
                    Activate();
                    if (s == SunshineApi.State.Ok) { askReset = false; message = "Pronto. No Moonlight, escolha este PC de novo e digite o número aqui."; }
                    else message = "Não consegui criar a senha. Aperte A para tentar de novo.";
                });
            }

            public void Navigate(Pad.Btn b)
            {
                if (b == Pad.Btn.B || b == Pad.Btn.Back) { owner.Sfx("voltar"); Close(); return; }
                if (b == Pad.Btn.A || b == Pad.Btn.Start) { Send(); return; }
                if (sending || askReset || done) return;
                if (b == Pad.Btn.Left) at = (at + 3) % 4;
                else if (b == Pad.Btn.Right) at = (at + 1) % 4;
                else if (b == Pad.Btn.Up) digits[at] = (digits[at] + 1) % 10;
                else if (b == Pad.Btn.Down) digits[at] = (digits[at] + 9) % 10;
                else return;
                message = "";
                Invalidate();
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys key)
            {
                int n = key >= Keys.D0 && key <= Keys.D9 ? key - Keys.D0 : key >= Keys.NumPad0 && key <= Keys.NumPad9 ? key - Keys.NumPad0 : -1;
                if (n >= 0)
                {
                    if (!sending && !askReset && !done) { digits[at] = n; if (at < 3) at++; message = ""; owner.UsedKeyboard(true); Invalidate(); }
                    return true;
                }
                switch (key)
                {
                    case Keys.Back: if (at > 0) at--; Invalidate(); return true;
                    case Keys.Up: Navigate(Pad.Btn.Up); return true;
                    case Keys.Down: Navigate(Pad.Btn.Down); return true;
                    case Keys.Left: Navigate(Pad.Btn.Left); return true;
                    case Keys.Right: Navigate(Pad.Btn.Right); return true;
                    case Keys.Enter: Navigate(Pad.Btn.A); return true;
                    case Keys.Escape: Navigate(Pad.Btn.B); return true;
                }
                return base.ProcessCmdKey(ref msg, key);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (ok.Contains(e.Location)) { Send(); return; }
                if (cancel.Contains(e.Location)) { Navigate(Pad.Btn.B); return; }
                for (int i = 0; i < 4; i++)
                    if (boxes[i].Contains(e.Location))
                    {
                        at = i; // metade de cima aumenta, a de baixo diminui
                        Navigate(e.Y < boxes[i].Y + boxes[i].Height / 2f ? Pad.Btn.Up : Pad.Btn.Down);
                    }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                panel = new RectangleF((ClientSize.Width - 900f * u) / 2f, (ClientSize.Height - 560f * u) / 2f, 900f * u, 560f * u);
                owner.DrawPanelBox(g, panel, 28f * u, Accent1);
                DrawText(g, "PIN da TV", owner.F("Segoe UI", 34f * u, FontStyle.Bold), TextMain,
                    new RectangleF(panel.X, panel.Y + 34f * u, panel.Width, 54f * u), StringAlignment.Center, StringAlignment.Center, true);
                DrawText(g, "No Moonlight, escolha este PC. Digite aqui o número de 4 dígitos que aparecer na TV.",
                    owner.F("Segoe UI", 17f * u, FontStyle.Regular), TextMain,
                    new RectangleF(panel.X + 50f * u, panel.Y + 100f * u, panel.Width - 100f * u, 60f * u), StringAlignment.Center, StringAlignment.Center, false);

                float bw = 110f * u, gap = 26f * u, x = panel.X + (panel.Width - 4 * bw - 3 * gap) / 2f;
                Font big = owner.F("Segoe UI", 62f * u, FontStyle.Bold), arrow = owner.F("Segoe UI", 15f * u, FontStyle.Regular);
                for (int i = 0; i < 4; i++)
                {
                    boxes[i] = new RectangleF(x + i * (bw + gap), panel.Y + 185f * u, bw, 150f * u);
                    bool on = i == at && !askReset && !done;
                    owner.DrawPanelBox(g, boxes[i], 18f * u, on ? Accent1 : Color.FromArgb(60, 255, 255, 255));
                    DrawText(g, digits[i].ToString(), big, on ? Accent1 : TextMain, boxes[i], StringAlignment.Center, StringAlignment.Center, true);
                    if (!on) continue;
                    DrawText(g, "▲", arrow, Accent1, new RectangleF(boxes[i].X, boxes[i].Y + 6f * u, bw, 22f * u), StringAlignment.Center, StringAlignment.Center, true);
                    DrawText(g, "▼", arrow, Accent1, new RectangleF(boxes[i].X, boxes[i].Bottom - 28f * u, bw, 22f * u), StringAlignment.Center, StringAlignment.Center, true);
                }
                DrawText(g, message, owner.F("Segoe UI", 15f * u, FontStyle.Regular), TextMain,
                    new RectangleF(panel.X + 50f * u, panel.Y + 348f * u, panel.Width - 100f * u, 96f * u), StringAlignment.Center, StringAlignment.Center, false);

                Font bold = owner.F("Segoe UI", 18f * u, FontStyle.Bold);
                ok = new RectangleF(panel.X + panel.Width / 2f - 250f * u, panel.Bottom - 92f * u, 240f * u, 54f * u);
                cancel = new RectangleF(panel.X + panel.Width / 2f + 10f * u, ok.Y, 240f * u, 54f * u);
                owner.DrawPanelBox(g, ok, 14f * u, Accent1);
                owner.DrawPanelBox(g, cancel, 14f * u, Color.FromArgb(60, 255, 255, 255));
                DrawText(g, done ? "Fechar (A / Enter)" : askReset ? "Criar (A / Enter)" : "Enviar (A / Enter)", bold, Accent1, ok, StringAlignment.Center, StringAlignment.Center, true);
                DrawText(g, "Voltar (B / Esc)", bold, TextMain, cancel, StringAlignment.Center, StringAlignment.Center, true);
            }
        }
    }
}
