// ============================================================
//  NOAH PLAY - assistente da TV
//  Guia o cliente: prepara o PC, prepara a TV (instala o Moonlight
//  e o atalho do Noah) e recebe o PIN aqui mesmo. A tela do PIN
//  abre sozinha quando o Moonlight pede. Teclado, controle e mouse.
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
        TvForm tvForm;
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
                        if (pinSeen.Contains(id) || tvForm != null) return;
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

        bool preparingTv; // o assistente esta instalando alguma coisa

        void OpenPin() { OpenTv(TvForm.Page.Pin); }

        // F7, Configuracoes e o manual: o assistente do comeco ao fim
        void PrepareTv() { OpenTv(TvForm.Page.Intro); }

        void OpenTv(TvForm.Page page)
        {
            if (!Licenca.Plus) { OfferPlus("Jogar na TV"); return; }
            string service, root;
            if (tvForm != null || launching != null || splashActive || feedback != null || assist != null) return;
            if (preparingTv) { Toast("A TV ainda está sendo preparada."); return; }
            if (page == TvForm.Page.Pin && !Tv.FindSunshine(out service, out root)) page = TvForm.Page.Intro;
            showHelp = false;
            exitConfirm = false;
            Sfx("confirmar");
            tvForm = new TvForm(this, page);
            tvForm.Show(this);
            tvForm.Activate();
        }

        class TvForm : Form
        {
            public enum Page { Intro, Pc, Box, Pin, Done }
            static readonly string[] Steps = { "PC", "TV", "PIN", "Pronto" };

            readonly MainForm owner;
            readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
            readonly int[] digits = { 0, 0, 0, 0 };
            Page page;
            int at;                     // casa do PIN escolhida
            bool sending, askReset;
            float spin;
            string message = "";
            RectangleF ok, other, cancel;
            readonly RectangleF[] boxes = new RectangleF[4];
            readonly float u;

            public TvForm(MainForm main, Page first)
            {
                owner = main;
                u = Math.Min(main.U * 1.2f, Math.Min(main.ClientSize.Width / 1180f, main.ClientSize.Height / 780f));
                Text = "Jogar na TV";
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                TopMost = main.TopMost;
                Bounds = main.Bounds;
                BackColor = Color.FromArgb(9, 13, 24);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer, true);
                motion.Interval = 50; // so anda enquanto ha algo sendo feito
                motion.Tick += delegate { spin += 0.05f; Invalidate(); };
                FormClosed += delegate
                {
                    motion.Dispose();
                    if (owner.tvForm == this) owner.tvForm = null;
                    owner.homeInputAt = owner.time;
                    if (!owner.IsDisposed) owner.Activate();
                };
                Go(first);
            }

            void Go(Page next)
            {
                page = next;
                message = "";
                askReset = false;
                if (page == Page.Pin) ConnectForPin();
                Invalidate();
            }

            // ja liga o Noah ao Sunshine, para saber se vai precisar de permissao
            void ConnectForPin()
            {
                Work(delegate { return SunshineApi.Connect(); }, delegate(SunshineApi.State s)
                {
                    if (s == SunshineApi.State.Locked) AskReset();
                    else if (s == SunshineApi.State.Offline) message = "O Sunshine não respondeu. Feche esta tela, aperte F7 e tente de novo.";
                });
            }

            void Busy(bool on)
            {
                sending = on;
                if (IsDisposed) return;
                if (on) motion.Start(); else motion.Stop();
                Invalidate();
            }

            // ---------- passo 1: o PC ----------
            void InstallPc()
            {
                owner.preparingTv = true;
                Busy(true);
                message = "Preparando o PC. Se o Windows perguntar, clique em Sim.";
                TopMost = false;
                owner.LeaveTop(); // a pergunta do Windows precisa aparecer na frente
                var t = new Thread(delegate()
                {
                    int result = Tv.Failed;
                    try
                    {
                        if (TvSetup.Needed)
                        {
                            result = Tv.Assist(delegate(string step) { Say(step); });
                            if (result == Tv.Ok) TvScreen.Remember(true);
                        }
                        else result = Tv.Prepare();
                        if (result == Tv.Ok) SunshineApi.Connect(); // cria a conta do Sunshine sem a pessoa ver
                    }
                    catch (Exception ex) { Log.Error("preparar a TV", ex); }
                    owner.Ui(delegate
                    {
                        owner.preparingTv = false;
                        owner.sunshineOn = DetectSunshine();
                        Back();
                        if (IsDisposed) { owner.Toast(result == Tv.Ok ? "O PC está pronto para a TV." : "A preparação da TV não terminou. Aperte F7."); return; }
                        Busy(false);
                        if (result == Tv.Ok) { owner.Sfx("confirmar"); Go(Page.Box); return; }
                        owner.Sfx("erro");
                        message = result == Tv.Cancelled ? "Sem a permissão do Windows não dá para instalar. Tente de novo e clique em Sim." :
                            result == TvSetup.NoDownload ? "Não consegui baixar o que falta. Confira a internet e tente de novo." :
                            result == TvSetup.NoSunshine || result == Tv.NotInstalled ? "O Sunshine não instalou. Tente de novo." :
                            result == TvSetup.NoDriver || result == TvScreen.NoScreen ? "A tela virtual não ficou pronta. Reinicie o PC e tente de novo." :
                            "Não consegui configurar o PC. Tente de novo.";
                    });
                });
                t.IsBackground = true;
                t.Start();
            }

            // ---------- passo 2: a TV ----------
            void InstallBox()
            {
                owner.preparingTv = true;
                Busy(true);
                message = "Procurando o Fire TV na rede...";
                bool padStart = owner.config.TvPadStart;
                var t = new Thread(delegate()
                {
                    int result = FireTv.Failed;
                    try
                    {
                        result = Tv.SetupFireTv(padStart,
                            delegate { Say("Olhe para a TV: marque \"Sempre permitir\" e aperte OK."); },
                            delegate(string step) { Say(step); });
                        if (result == FireTv.Ready) FireTv.OpenMoonlight();
                    }
                    catch (Exception ex) { Log.Error("preparar o Fire TV", ex); }
                    owner.Ui(delegate
                    {
                        owner.preparingTv = false;
                        if (IsDisposed) { owner.Toast(result == FireTv.Ready ? "TV pronta!" : "A TV não ficou pronta. Aperte F7."); return; }
                        Busy(false);
                        if (result == FireTv.Ready) { owner.Sfx("confirmar"); Go(Page.Pin); return; }
                        owner.Sfx("erro");
                        message = result == FireTv.Denied ? "A TV não deu permissão. Tente de novo, marque \"Sempre permitir\" e aperte OK." :
                            result == FireTv.NoMoonlight ? "Não consegui instalar o Moonlight. Instale pela loja da TV e tente de novo." :
                            result == FireTv.NotFound ? "Não achei a TV. Confira a Depuração ADB e se a TV está ligada, na mesma rede do PC." :
                            "Não consegui instalar na TV. Tente de novo.";
                    });
                });
                t.IsBackground = true;
                t.Start();
            }

            void Say(string text)
            {
                owner.Ui(delegate { if (!IsDisposed) { message = text; Invalidate(); } });
            }

            void Back()
            {
                if (IsDisposed) return;
                owner.RestoreMain();
                TopMost = owner.TopMost;
                Activate();
            }

            void AskReset()
            {
                askReset = true;
                message = "O Sunshine deste PC já tem uma senha. Para digitar o PIN aqui, o Noah precisa criar a dele. A senha antiga da página do Sunshine deixa de valer. O Windows vai pedir permissão: clique em Sim.";
            }

            void Work(Func<SunshineApi.State> job, Action<SunshineApi.State> then)
            {
                Busy(true);
                var t = new Thread(delegate()
                {
                    SunshineApi.State s = SunshineApi.State.Offline;
                    try { s = job(); }
                    catch (Exception ex) { Log.Error("PIN da TV", ex); }
                    owner.Ui(delegate
                    {
                        if (IsDisposed) return;
                        Busy(false);
                        then(s);
                        Invalidate();
                    });
                });
                t.IsBackground = true;
                t.Start();
            }

            void Primary()
            {
                if (sending) return;
                if (page == Page.Intro) Go(Page.Pc);
                else if (page == Page.Pc) InstallPc();
                else if (page == Page.Box) InstallBox();
                else if (page == Page.Done) Close();
                else if (askReset) Reset();
                else SendPin();
            }

            // TV que nao e Fire TV, ou passo ja feito antes
            void Secondary()
            {
                if (sending) return;
                if (page == Page.Box) Go(Page.Pin);
                else if (page == Page.Pin) Go(Page.Done);
                else if (page == Page.Pc && !TvSetup.Needed) Go(Page.Box);
            }

            void SendPin()
            {
                string pin = "" + digits[0] + digits[1] + digits[2] + digits[3];
                message = "Enviando...";
                Work(delegate { return SunshineApi.SendPin(pin); }, delegate(SunshineApi.State s)
                {
                    if (s == SunshineApi.State.Ok) { owner.Sfx("confirmar"); Go(Page.Done); }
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
                    Back();
                    if (s == SunshineApi.State.Ok) { askReset = false; message = "Pronto. No Moonlight, escolha este PC de novo e digite o número aqui."; }
                    else message = "Não consegui criar a senha. Aperte A para tentar de novo.";
                });
            }

            public void Navigate(Pad.Btn b)
            {
                if (b == Pad.Btn.B || b == Pad.Btn.Back) { owner.Sfx("voltar"); Close(); return; }
                if (b == Pad.Btn.A || b == Pad.Btn.Start) { Primary(); return; }
                if (b == Pad.Btn.Y) { Secondary(); return; }
                if (page != Page.Pin || sending || askReset) return;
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
                    if (page == Page.Pin && !sending && !askReset) { digits[at] = n; if (at < 3) at++; message = ""; owner.UsedKeyboard(true); Invalidate(); }
                    return true;
                }
                switch (key)
                {
                    case Keys.Back: if (at > 0) at--; Invalidate(); return true;
                    case Keys.Up: Navigate(Pad.Btn.Up); return true;
                    case Keys.Down: Navigate(Pad.Btn.Down); return true;
                    case Keys.Left: Navigate(Pad.Btn.Left); return true;
                    case Keys.Right: Navigate(Pad.Btn.Right); return true;
                    case Keys.R: Navigate(Pad.Btn.Y); return true;
                    case Keys.Enter: Navigate(Pad.Btn.A); return true;
                    case Keys.Escape: Navigate(Pad.Btn.B); return true;
                }
                return base.ProcessCmdKey(ref msg, key);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (ok.Contains(e.Location)) { Primary(); return; }
                if (other.Contains(e.Location)) { Secondary(); return; }
                if (cancel.Contains(e.Location)) { Navigate(Pad.Btn.B); return; }
                if (page != Page.Pin) return;
                for (int i = 0; i < 4; i++)
                    if (boxes[i].Contains(e.Location))
                    {
                        at = i; // metade de cima aumenta, a de baixo diminui
                        Navigate(e.Y < boxes[i].Y + boxes[i].Height / 2f ? Pad.Btn.Up : Pad.Btn.Down);
                    }
            }

            // ================= desenho =================

            void Say(Graphics g, string text, float size, bool bold, Color color, RectangleF area, StringAlignment align)
            {
                using (var brush = new SolidBrush(color))
                using (var format = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Near })
                    g.DrawString(text, owner.F("Segoe UI", size * u, bold ? FontStyle.Bold : FontStyle.Regular), brush, area, format);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var p = new RectangleF((ClientSize.Width - 1080f * u) / 2f, (ClientSize.Height - 700f * u) / 2f, 1080f * u, 700f * u);
                owner.DrawPanelBox(g, p, 28f * u, Accent1);
                Color soft = Color.FromArgb(190, TextMain);

                // caminho: PC > TV > PIN > Pronto
                int now = page == Page.Box ? 1 : page == Page.Pin ? 2 : page == Page.Done ? 3 : page == Page.Pc ? 0 : -1;
                float cell = 180f * u, sx = p.X + (p.Width - cell * 4) / 2f, cy = p.Y + 62f * u, r = 20f * u;
                for (int i = 0; i < 4; i++)
                {
                    float cx = sx + cell * i + cell / 2f;
                    bool past = i < now || page == Page.Done;
                    if (i < 3)
                        using (var line = new Pen(i < now ? Accent1 : Color.FromArgb(50, 255, 255, 255), 3f * u))
                            g.DrawLine(line, cx + r + 8f * u, cy, cx + cell - r - 8f * u, cy);
                    using (var fill = new SolidBrush(past ? Accent1 : Color.FromArgb(i == now ? 45 : 18, 255, 255, 255))) g.FillEllipse(fill, cx - r, cy - r, r * 2, r * 2);
                    if (i == now) using (var ring = new Pen(Accent1, 3f * u)) g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                    if (past)
                        using (var tick = new Pen(BackColor, 3.5f * u)) // desenhado: nem toda fonte tem o sinal
                            g.DrawLines(tick, new[] { new PointF(cx - 8f * u, cy), new PointF(cx - 2f * u, cy + 6f * u), new PointF(cx + 9f * u, cy - 7f * u) });
                    else DrawText(g, (i + 1).ToString(), owner.F("Segoe UI", 15f * u, FontStyle.Bold), TextMain,
                        new RectangleF(cx - r, cy - r, r * 2, r * 2), StringAlignment.Center, StringAlignment.Center, true);
                    Say(g, Steps[i], 13f, i == now, i == now ? Accent1 : soft, new RectangleF(cx - cell / 2f, cy + 28f * u, cell, 26f * u), StringAlignment.Center);
                }

                string title, text;
                string primary = null, secondary = null;
                if (page == Page.Intro)
                {
                    title = "Jogar na TV";
                    text = "O Noah prepara quase tudo sozinho. Tenha em mãos a TV ligada e o controle remoto, com o PC e a TV na mesma rede.\n\n" +
                        "Você só vai: clicar em Sim no Windows, ligar uma opção na TV e digitar um número de 4 dígitos aqui.";
                    primary = "Começar";
                }
                else if (page == Page.Pc)
                {
                    title = "Preparando o PC";
                    text = "O Noah instala o que falta para mandar o jogo à TV (Sunshine e a tela virtual) e já configura tudo.\n\n" +
                        "O Windows vai pedir permissão: clique em Sim. Se perguntar sobre um driver, clique em Instalar.";
                    primary = TvSetup.Needed ? "Instalar" : "Configurar";
                    if (!TvSetup.Needed) secondary = "Já fiz";
                }
                else if (page == Page.Box)
                {
                    title = "Preparando a TV";
                    text = "No Fire TV, com o controle remoto:\n" +
                        "1.  Configurações > Minha Fire TV > Sobre. Clique 7 vezes no nome do aparelho.\n" +
                        "2.  Volte e abra Opções do desenvolvedor.\n" +
                        "3.  Ligue a Depuração ADB.\n\n" +
                        "Depois o Noah instala o Moonlight e o atalho do Noah na TV. Quando ela perguntar, marque \"Sempre permitir\".";
                    primary = "Procurar a TV";
                    secondary = "Outra TV";
                }
                else if (page == Page.Pin)
                {
                    title = "Digite o número da TV";
                    text = "No Moonlight, na TV, escolha o PC " + Environment.MachineName + ". Digite aqui os 4 dígitos que aparecerem lá.";
                    primary = askReset ? "Criar senha" : "Enviar";
                    secondary = "Já pareei";
                }
                else
                {
                    title = "Tudo pronto!";
                    text = "Na TV, abra o Noah Play na tela inicial (ou Noah Play dentro do Moonlight) e jogue.\n\n" +
                        "Para refazer qualquer passo: aperte F7 ou vá em Configurações > Tela e TV.";
                    primary = "Concluir";
                }
                float left = p.X + 90f * u, width = p.Width - 180f * u;
                Say(g, title, 34f, true, TextMain, new RectangleF(left, p.Y + 135f * u, width, 58f * u), StringAlignment.Center);
                bool list = page == Page.Box;
                Say(g, text, 18f, false, TextMain, new RectangleF(left, p.Y + 210f * u, width, page == Page.Pin ? 70f * u : 270f * u),
                    list ? StringAlignment.Near : StringAlignment.Center);

                for (int i = 0; i < 4; i++) boxes[i] = RectangleF.Empty;
                if (page == Page.Pin)
                {
                    float bw = 104f * u, gap = 24f * u, x = p.X + (p.Width - 4 * bw - 3 * gap) / 2f;
                    Font big = owner.F("Segoe UI", 56f * u, FontStyle.Bold), arrow = owner.F("Segoe UI", 14f * u, FontStyle.Regular);
                    for (int i = 0; i < 4; i++)
                    {
                        boxes[i] = new RectangleF(x + i * (bw + gap), p.Y + 300f * u, bw, 140f * u);
                        bool on = i == at && !askReset;
                        owner.DrawPanelBox(g, boxes[i], 18f * u, on ? Accent1 : Color.FromArgb(60, 255, 255, 255));
                        DrawText(g, digits[i].ToString(), big, on ? Accent1 : TextMain, boxes[i], StringAlignment.Center, StringAlignment.Center, true);
                        if (!on) continue;
                        DrawText(g, "▲", arrow, Accent1, new RectangleF(boxes[i].X, boxes[i].Y + 5f * u, bw, 22f * u), StringAlignment.Center, StringAlignment.Center, true);
                        DrawText(g, "▼", arrow, Accent1, new RectangleF(boxes[i].X, boxes[i].Bottom - 27f * u, bw, 22f * u), StringAlignment.Center, StringAlignment.Center, true);
                    }
                }

                Say(g, message, 16f, false, Accent1, new RectangleF(left, p.Y + 485f * u, width, 80f * u), StringAlignment.Center);
                if (sending)
                {
                    var track = new RectangleF(p.X + p.Width / 2f - 200f * u, p.Y + 568f * u, 400f * u, 6f * u);
                    FillRound(g, track, track.Height / 2f, Color.FromArgb(30, 255, 255, 255));
                    float t = (float)(Math.Sin(spin * 2.2) + 1) / 2f;
                    FillRound(g, new RectangleF(track.X + t * 290f * u, track.Y, 110f * u, track.Height), track.Height / 2f, Accent1);
                }

                // botoes, centralizados
                float bh = 54f * u, pad = 16f * u, total = 0;
                string[] labels = { sending ? null : primary + "  (A / Enter)", sending || secondary == null ? null : secondary + "  (Y / R)", page == Page.Done ? null : "Voltar depois  (B / Esc)" };
                var widths = new float[3];
                Font bold = owner.F("Segoe UI", 17f * u, FontStyle.Bold);
                for (int i = 0; i < 3; i++)
                    if (labels[i] != null) { widths[i] = g.MeasureString(labels[i], bold).Width + 54f * u; total += widths[i] + pad; }
                float bx = p.X + (p.Width - total + pad) / 2f, by = p.Bottom - 90f * u;
                var rects = new RectangleF[3];
                for (int i = 0; i < 3; i++)
                {
                    if (labels[i] == null) continue;
                    rects[i] = new RectangleF(bx, by, widths[i], bh);
                    owner.DrawPanelBox(g, rects[i], 14f * u, i == 0 ? Accent1 : Color.FromArgb(60, 255, 255, 255));
                    DrawText(g, labels[i], bold, i == 0 ? Accent1 : TextMain, rects[i], StringAlignment.Center, StringAlignment.Center, true);
                    bx += widths[i] + pad;
                }
                ok = rects[0]; other = rects[1]; cancel = rects[2];
            }
        }
    }
}
