// ============================================================
//  NOAH PLAY - tela de feedback (menu inicial, F9, ou RB na ajuda)
//  Janela por cima da biblioteca: tipo, nota, opcoes prontas e
//  texto livre. Funciona com mouse, teclado e controle; o que a
//  pessoa ja marcou fica guardado se ela fechar sem enviar.
//  Guardar e enviar e com src/Nucleo/Feedback.cs.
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
        FeedbackForm feedback;
        readonly FeedbackDraft feedbackDraft = new FeedbackDraft();

        class FeedbackDraft
        {
            public int Kind = -1, Rating;
            public string Text = "";
            public readonly HashSet<string> Tags = new HashSet<string>(); // "tipo opcao"
            public void Clear() { Kind = -1; Rating = 0; Text = ""; Tags.Clear(); }
        }

        void OpenFeedback()
        {
            if (feedback != null || launching != null || splashActive || assist != null) return;
            showHelp = false;
            exitConfirm = false;
            Sfx("confirmar");
            feedback = new FeedbackForm(this);
            feedback.Show(this);
            feedback.Activate();
        }

        class FeedbackForm : Form
        {
            const float PanelW = 1180f, PanelH = 900f, Side = 44f;
            const float OpenSeconds = 0.2f, CloseSeconds = 0.13f, SendLimit = 10f;
            // fileiras da tela, de cima para baixo
            const int RowKind = 0, RowStars = 1, RowTags = 2, RowTags2 = 3, RowText = 4, RowEnd = 5;

            enum Step { Form, Typing, Sending, Finished }

            readonly MainForm owner;
            readonly FeedbackDraft draft;
            readonly RectangleF panel;
            readonly float u;
            readonly TextBox box = new TextBox();
            readonly OnScreenKeyboard keys;
            Bitmap backdrop;
            Step step = Step.Form;
            Feedback.Result result;
            int row, col;
            string warning = "";

            // ---------- movimento ----------
            readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
            readonly Stopwatch clock = Stopwatch.StartNew();
            double lastTick, openedAt = -1, closingAt = -1, stepAt;
            float lift;                        // 0 = so os tres tipos, no meio; 1 = subiram e o resto aparece
            readonly float[] focusGlow = new float[48], markGlow = new float[48]; // uma posicao por item

            public FeedbackForm(MainForm main)
            {
                owner = main;
                draft = main.feedbackDraft;
                u = Math.Min(main.U, Math.Min(main.W / (PanelW + 40f), main.H / (PanelH + 40f)));
                float w = PanelW * u, h = PanelH * u;
                panel = new RectangleF((int)((main.W - w) / 2f), (int)((main.H - h) / 2f), (int)w, (int)h);
                if (draft.Kind >= 0) { col = draft.Kind; lift = 1f; }
                for (int i = 0; i < markGlow.Length; i++) markGlow[i] = Marked(i / 8, i % 8) ? 1f : 0f;

                Text = "Feedback do Noah Play";
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                TopMost = main.TopMost;
                Bounds = main.Bounds;
                Opacity = 0;
                BackColor = Color.FromArgb(13, 20, 34);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer, true);

                box.Multiline = true;
                box.BorderStyle = BorderStyle.None;
                box.BackColor = FieldColor;
                box.ForeColor = TextMain;
                box.Font = new Font("Segoe UI", 19f * u, FontStyle.Regular, GraphicsUnit.Pixel);
                box.MaxLength = Feedback.MaxText;
                box.Text = draft.Text;
                box.Visible = false;
                box.TextChanged += delegate { draft.Text = box.Text; warning = ""; Wake(); };
                Controls.Add(box);

                keys = new OnScreenKeyboard(main);
                keys.Typed += delegate(string s) { if (box.TextLength < box.MaxLength) box.SelectedText = s; SuggestUpper(); };
                keys.Erased += EraseLetter;
                keys.Finished += delegate { StopTyping(); };

                motion.Interval = ActiveInterval;
                motion.Tick += delegate { Tick(); };
                FormClosed += delegate { Release(); };
            }

            static Color FieldColor { get { return Mix(Look.PanelBottom, Color.Black, 0.35f); } }
            float ClockSince(double at) { return (float)(clock.Elapsed.TotalSeconds - at); }

            void Release()
            {
                motion.Stop();
                motion.Dispose();
                if (backdrop != null) { backdrop.Dispose(); backdrop = null; }
                box.Font.Dispose();
                if (owner.feedback == this) owner.feedback = null;
                owner.homeInputAt = owner.time; // o menu volta a se mexer
                if (!owner.IsDisposed) owner.Activate();
            }

            // ================= movimento =================

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                openedAt = clock.Elapsed.TotalSeconds;
                lastMouse = PointToClient(Cursor.Position); // mouse parado nao muda a escolha
                Wake();
            }

            void Wake()
            {
                if (IsDisposed) return;
                if (!motion.Enabled) { lastTick = clock.Elapsed.TotalSeconds; motion.Start(); }
                Repaint();
            }

            void Repaint() { Invalidate(Rectangle.Ceiling(RectangleF.Inflate(panel, 30f * u, 30f * u))); }

            void Tick()
            {
                if (closingAt >= 0)
                {
                    float t = ClockSince(closingAt) / CloseSeconds;
                    if (t >= 1f) { Close(); return; }
                    Opacity = 1f - t;
                    return;
                }
                double now = clock.Elapsed.TotalSeconds;
                float k = 1f - (float)Math.Exp(-Math.Min(0.05, now - lastTick) * 16.0);
                lastTick = now;
                bool moving = Slide(ref lift, draft.Kind >= 0 ? 1f : 0f, k * 0.8f);
                if (Opacity < 1.0) { Opacity = Math.Min(1f, ClockSince(openedAt) / OpenSeconds); moving = true; }
                for (int i = 0; i < focusGlow.Length; i++)
                {
                    moving |= Slide(ref focusGlow[i], step == Step.Form && i == row * 8 + col ? 1f : 0f, k);
                    moving |= Slide(ref markGlow[i], Marked(i / 8, i % 8) ? 1f : 0f, k);
                }
                if (step == Step.Sending)
                {
                    moving = true;
                    // a resposta ja esta gravada no PC: nao prende a pessoa esperando a internet
                    if (ClockSince(stepAt) > SendLimit) Finish(Feedback.Result.Saved);
                }
                if (step == Step.Finished && ClockSince(stepAt) < 1.6f) moving = true;
                Repaint();
                if (!moving) motion.Stop();
            }

            static bool Slide(ref float value, float target, float k)
            {
                if (Math.Abs(target - value) < 0.01f) { value = target; return false; }
                value += (target - value) * k;
                return true;
            }

            // ================= escolhas =================

            Feedback.Kind Kind { get { return draft.Kind < 0 ? null : Feedback.Kinds[draft.Kind]; } }
            string TagKey(int index) { return Kind.Id + " " + Kind.Tags[index].Id; }

            bool Marked(int r, int c)
            {
                if (r == RowKind) return c == draft.Kind;
                if (r == RowStars) return c < draft.Rating;
                if ((r == RowTags || r == RowTags2) && Kind != null && c < 4) return draft.Tags.Contains(TagKey((r - RowTags) * 4 + c));
                return false;
            }

            static int Count(int r) { return r == RowKind ? 3 : r == RowStars ? 5 : r == RowText ? 1 : r == RowEnd ? 2 : 4; }

            RectangleF Area(float x, float y, float w, float h)
            {
                return new RectangleF(panel.X + x * u, panel.Y + y * u, w * u, h * u);
            }

            RectangleF ItemRect(int r, int c)
            {
                const float inner = PanelW - Side * 2f;
                if (r == RowKind) { float w = (inner - 32f) / 3f; return Area(Side + c * (w + 16f), 124f + 270f * (1f - lift), w, 104f); }
                if (r == RowStars) return Area(PanelW - Side - 5 * 62f + c * 62f, 250f, 62f, 58f);
                if (r == RowTags || r == RowTags2) { float w = (inner - 36f) / 4f; return Area(Side + c * (w + 12f), (r == RowTags ? 366f : 426f), w, 50f); }
                if (r == RowText) return Area(Side, 536f, inner, 176f);
                return c == 0 ? Area(Side, 768f, 200f, 56f) : Area(PanelW - Side - 280f, 768f, 280f, 56f);
            }

            void Focus(int r, int c, bool sound)
            {
                if (r == row && c == col) return;
                row = r; col = c;
                if (sound) owner.Sfx("mover");
                Wake();
            }

            void MoveFocus(int dx, int dy)
            {
                if (dx != 0) { Focus(row, Math.Max(0, Math.Min(Count(row) - 1, col + dx)), true); return; }
                int next = row + dy;
                if (Kind == null) next = dy > 0 ? RowEnd : RowKind; // o resto so aparece depois de escolher o tipo
                if (next < 0 || next > RowEnd || next == row) return;
                int c;
                if (next == RowEnd) c = Kind == null ? 0 : 1;
                else if (next == RowStars) c = draft.Rating > 0 ? draft.Rating - 1 : 4;
                else if (next == RowKind) c = Math.Max(0, draft.Kind);
                else if ((row == RowTags || row == RowTags2) && Count(next) == 4) c = col;
                else c = 0;
                Focus(next, c, true);
            }

            void Choose(int r, int c, bool pad, bool advance)
            {
                warning = "";
                if (r == RowKind)
                {
                    draft.Kind = c;
                    owner.Sfx("confirmar");
                    if (advance) Focus(RowStars, draft.Rating > 0 ? draft.Rating - 1 : 4, false);
                }
                else if (Kind == null && !(r == RowEnd && c == 0)) return;
                else if (r == RowStars) { draft.Rating = draft.Rating == c + 1 ? 0 : c + 1; owner.Sfx("favoritar"); }
                else if (r == RowTags || r == RowTags2)
                {
                    string key = TagKey((r - RowTags) * 4 + c);
                    if (!draft.Tags.Remove(key)) draft.Tags.Add(key);
                    owner.Sfx("mover");
                }
                else if (r == RowText) StartTyping(pad);
                else if (c == 0) Dismiss();
                else SendNow();
                Wake();
            }

            void Dismiss()
            {
                if (closingAt >= 0) return;
                if (step == Step.Typing) StopTyping();
                owner.Sfx("voltar");
                closingAt = clock.Elapsed.TotalSeconds;
                if (!motion.Enabled) motion.Start();
            }

            // ================= texto =================

            bool padTyping;

            void StartTyping(bool pad)
            {
                step = Step.Typing;
                padTyping = pad;
                stepAt = clock.Elapsed.TotalSeconds;
                RectangleF f = pad ? Area(Side, 124f, PanelW - Side * 2f, 196f) : ItemRect(RowText, 0);
                box.Bounds = Rectangle.Round(RectangleF.Inflate(f, -18f * u, -14f * u));
                keys.Place(Area(Side, 350f, PanelW - Side * 2f, 470f));
                box.Visible = true;
                box.Focus();
                box.SelectionStart = box.TextLength;
                box.SelectionLength = 0;
                if (pad) SuggestUpper();
                Wake();
            }

            void StopTyping()
            {
                step = Step.Form;
                box.Visible = false;
                ActiveControl = null;
                base.Focus();
                owner.Sfx("voltar");
                Focus(RowEnd, 1, false);
                Wake();
            }

            // letra maiuscula no comeco e depois de ponto
            void SuggestUpper()
            {
                string before = box.Text.Substring(0, box.SelectionStart).TrimEnd(' ');
                keys.Upper = before.Length == 0 || ".!?\n".IndexOf(before[before.Length - 1]) >= 0;
                Wake();
            }

            void EraseLetter()
            {
                if (box.SelectionLength == 0)
                {
                    if (box.SelectionStart == 0) return;
                    int at = box.SelectionStart, n = at > 1 && box.Text[at - 1] == '\n' && box.Text[at - 2] == '\r' ? 2 : 1;
                    box.Select(at - n, n);
                }
                box.SelectedText = "";
                owner.Sfx("mover");
                SuggestUpper();
            }

            // ================= enviar =================

            void SendNow()
            {
                if (step != Step.Form || Kind == null) return;
                var tags = new List<string>();
                for (int i = 0; i < Kind.Tags.Length; i++) if (draft.Tags.Contains(TagKey(i))) tags.Add(Kind.Tags[i].Id);
                if (draft.Rating == 0 && tags.Count == 0 && draft.Text.Trim().Length == 0)
                {
                    warning = "Dê uma nota, marque uma opção ou escreva algo antes de enviar.";
                    owner.Sfx("erro");
                    return;
                }
                step = Step.Sending;
                stepAt = clock.Elapsed.TotalSeconds;
                Feedback.Submit(Kind, draft.Rating, tags, draft.Text, Width + "x" + Height, owner.pad.Connected, delegate(Feedback.Result r)
                {
                    try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate { Finish(r); }); } catch { }
                });
            }

            void Finish(Feedback.Result r)
            {
                if (step != Step.Sending) return;
                if (r == Feedback.Result.Failed)
                {
                    step = Step.Form;
                    warning = "Não consegui guardar sua resposta neste PC. Tente de novo.";
                    owner.Sfx("erro");
                    Wake();
                    return;
                }
                result = r;
                step = Step.Finished;
                stepAt = clock.Elapsed.TotalSeconds;
                draft.Clear();
                owner.Sfx("favoritar");
                Wake();
            }

            // ================= controle, teclado e mouse =================

            public void Navigate(Pad.Btn b) { Navigate(b, true); }

            void Navigate(Pad.Btn b, bool pad)
            {
                if (closingAt >= 0 || step == Step.Sending) return;
                if (step == Step.Finished)
                {
                    if (b == Pad.Btn.A || b == Pad.Btn.B || b == Pad.Btn.Start || b == Pad.Btn.Back) Dismiss();
                    return;
                }
                if (step == Step.Typing)
                {
                    if (padTyping) keys.Navigate(b);
                    else if (b == Pad.Btn.B) StopTyping();
                    else StartTyping(true); // pegou o controle no meio do texto
                    Wake();
                    return;
                }
                switch (b)
                {
                    case Pad.Btn.Up: MoveFocus(0, -1); break;
                    case Pad.Btn.Down: MoveFocus(0, 1); break;
                    case Pad.Btn.Left: MoveFocus(-1, 0); break;
                    case Pad.Btn.Right: MoveFocus(1, 0); break;
                    case Pad.Btn.A: Choose(row, col, pad, true); break;
                    case Pad.Btn.Start: SendNow(); Wake(); break;
                    case Pad.Btn.B: case Pad.Btn.Back: Dismiss(); break;
                }
            }

            // aqui e nao no KeyDown: o campo de texto e as setas nao chegam nele
            protected override bool ProcessCmdKey(ref Message msg, Keys data)
            {
                if (RealKey(data)) owner.UsedKeyboard(true);
                if (step == Step.Typing)
                {
                    if (data == Keys.Escape || data == Keys.Tab) { StopTyping(); return true; }
                    if (data == (Keys.Control | Keys.Enter)) { StopTyping(); SendNow(); Wake(); return true; }
                    if (data == (Keys.Control | Keys.A)) { box.SelectAll(); return true; }
                    return base.ProcessCmdKey(ref msg, data);
                }
                if (data == (Keys.Control | Keys.Enter)) { Navigate(Pad.Btn.Start, false); return true; }
                switch (data)
                {
                    case Keys.Up: case Keys.W: Navigate(Pad.Btn.Up, false); return true;
                    case Keys.Down: case Keys.S: case Keys.Tab: Navigate(Pad.Btn.Down, false); return true;
                    case Keys.Shift | Keys.Tab: Navigate(Pad.Btn.Up, false); return true;
                    case Keys.Left: case Keys.A: Navigate(Pad.Btn.Left, false); return true;
                    case Keys.Right: case Keys.D: Navigate(Pad.Btn.Right, false); return true;
                    case Keys.Enter: case Keys.Space: Navigate(Pad.Btn.A, false); return true;
                    case Keys.Escape: case Keys.F9: Navigate(Pad.Btn.B, false); return true;
                    case Keys.Alt | Keys.F4: Dismiss(); return true;
                }
                return base.ProcessCmdKey(ref msg, data);
            }

            bool Find(Point p, out int r, out int c)
            {
                for (r = 0; r <= RowEnd; r++)
                    for (c = 0; c < Count(r); c++)
                        if (ItemRect(r, c).Contains(p)) return Kind != null || r == RowKind || (r == RowEnd && c == 0);
                r = c = 0;
                return false;
            }

            Point lastMouse;

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (e.Location == lastMouse) return; // o Windows repete o aviso com o mouse parado
                lastMouse = e.Location;
                int r, c;
                if (step == Step.Typing && padTyping) { keys.Hover(e.Location); Wake(); }
                else if (step == Step.Form && Find(e.Location, out r, out c)) Focus(r, c, false);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || closingAt >= 0 || step == Step.Sending) return;
                if (step == Step.Finished) { Dismiss(); return; }
                if (step == Step.Typing)
                {
                    if (padTyping) { keys.Click(e.Location); box.Focus(); Wake(); return; }
                    if (ItemRect(RowText, 0).Contains(e.Location)) return;
                    StopTyping(); // clicou fora do texto: vale o clique
                }
                int r, c;
                if (!Find(e.Location, out r, out c)) return;
                Focus(r, c, false);
                Choose(r, c, false, false);
            }

            // ================= desenho =================

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                if (backdrop == null) BuildBackdrop();
                g.DrawImage(backdrop, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
                Quality(g);
                float old = owner.uOverride;
                owner.uOverride = u;
                try
                {
                    if (step == Step.Finished) DrawFinished(g);
                    else if (step == Step.Typing && padTyping) DrawTyping(g);
                    else DrawForm(g);
                }
                finally { owner.uOverride = old; }
            }

            static void Quality(Graphics g)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            }

            // a biblioteca escurecida e o painel vazio, prontos uma vez so
            void BuildBackdrop()
            {
                backdrop = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(backdrop))
                {
                    // aberto pelo menu inicial, o menu continua atras
                    if (owner.HomeOnScreen) owner.PaintHome(g, new Rectangle(0, 0, Width, Height));
                    else owner.PaintScene(g);
                    Quality(g);
                    using (var dim = new SolidBrush(Color.FromArgb(196, 5, 7, 18))) g.FillRectangle(dim, 0, 0, Width, Height);
                    float old = owner.uOverride;
                    owner.uOverride = u;
                    try { owner.DrawPanelBox(g, panel, 28f * u, Accent1); }
                    finally { owner.uOverride = old; }
                }
            }

            Font Bold(float px) { return owner.F("Segoe UI", px * u, FontStyle.Bold); }
            Font Plain(float px) { return owner.F("Segoe UI", px * u, FontStyle.Regular); }

            void Header(Graphics g, string title, string sub)
            {
                using (var spark = SparkPath(panel.X + (Side + 14f) * u, panel.Y + 58f * u, 15f * u, 4f * u))
                using (var b = new SolidBrush(Accent1)) g.FillPath(b, spark);
                DrawText(g, title, Bold(31f), TextMain, Area(Side + 42f, 26f, 900f, 42f), StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, sub, Plain(17f), TextSub, Area(Side + 42f, 68f, 980f, 28f), StringAlignment.Near, StringAlignment.Center, true);
            }

            void Hints(Graphics g, params KeyHint[] hints)
            {
                owner.DrawKeyHints(g, hints, Area(Side, 842f, PanelW - Side * 2f, 44f), u);
            }

            // caixa que acende com o foco e fica preenchida quando marcada
            void Box(Graphics g, RectangleF r, float rad, float focus, float mark)
            {
                rad *= u;
                for (int i = 4; i >= 1 && focus > 0.01f; i--)
                {
                    float halo = i * 2.6f * u;
                    FillRound(g, RectangleF.Inflate(r, halo, halo), rad + halo, A(Accent1, (int)(20 * focus)));
                }
                using (var path = Round(r, rad))
                using (var fill = new LinearGradientBrush(RectangleF.Inflate(r, 1f, 1f),
                    Mix(Color.FromArgb(16, 255, 255, 255), A(Accent1, 92), mark), Mix(Color.FromArgb(9, 255, 255, 255), A(Accent2, 58), mark), 30f))
                    g.FillPath(fill, path);
                Color edge = Mix(Color.FromArgb(40, 255, 255, 255), A(Accent1, 190), mark);
                StrokeRound(g, r, rad, Mix(edge, Mix(Accent1, Color.White, 0.35f), focus), (1.2f + 1.2f * focus) * u);
            }

            void DrawForm(Graphics g)
            {
                Header(g, "O que você achou do Noah?", "Leva menos de um minuto e ajuda a decidir o que melhora primeiro.");
                for (int c = 0; c < 3; c++) DrawKind(g, c);
                if (Kind == null)
                    DrawText(g, "Escolha uma opção para começar", Bold(23f), TextMain,
                        Area(Side, 322f, PanelW - Side * 2f, 44f), StringAlignment.Center, StringAlignment.Center, true);
                else if (lift > 0.9f)
                {
                    DrawText(g, "Que nota você dá ao Noah hoje?", Bold(20f), TextMain, Area(Side, 250f, 640f, 58f), StringAlignment.Near, StringAlignment.Center, true);
                    for (int c = 0; c < 5; c++) DrawStar(g, c);
                    Question(g, Kind.Question, "Marque quantas quiser", 322f);
                    for (int i = 0; i < 8; i++) DrawTag(g, i);
                    Question(g, "Quer contar mais?", "Opcional", 492f);
                    DrawField(g);
                    DrawText(g, "Vai junto só: versão do Noah e do Windows, tamanho da tela, se usa controle e um código sorteado deste PC. Não escreva senhas nem dados pessoais.",
                        Plain(14.5f), TextSub, Area(Side, 720f, PanelW - Side * 2f, 40f), StringAlignment.Near, StringAlignment.Near, false);
                }
                DrawEnd(g);
                var choose = new KeyHint("A", "Enter", row == RowText ? "Escrever" : row == RowTags || row == RowTags2 ? "Marcar" : "Escolher");
                var move = new KeyHint("Dpad", "← →", "Navegar");
                var send = new KeyHint("Start", "Ctrl Enter", "Enviar");
                var back = new KeyHint("B", "Esc", "Voltar");
                if (step == Step.Typing) Hints(g, new KeyHint(null, "Ctrl Enter", "Enviar"), new KeyHint("B", "Esc", "Terminar o texto"));
                else if (Kind == null) Hints(g, choose, move, back);
                else Hints(g, choose, move, send, back);
            }

            void Question(Graphics g, string text, string note, float y)
            {
                Font f = Bold(20f);
                DrawText(g, text, f, TextMain, Area(Side, y, 700f, 34f), StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, note, Plain(16f), TextSub, Area(Side + TextW(g, text, f) / u + 14f, y + 1f, 400f, 34f), StringAlignment.Near, StringAlignment.Center, true);
            }

            void DrawKind(Graphics g, int c)
            {
                RectangleF r = ItemRect(RowKind, c);
                float mark = markGlow[c];
                Box(g, r, 18f, focusGlow[c], mark);
                Color ink = Mix(Mix(Accent1, Color.White, 0.1f), Color.White, mark * 0.6f);
                KindIcon(g, c, r.X + 46f * u, r.Y + r.Height / 2f, 17f * u, ink);
                float x = r.X + 86f * u, w = r.Right - x - 12f * u;
                DrawText(g, Feedback.Kinds[c].Title, Bold(20.5f), TextMain, new RectangleF(x, r.Y + 22f * u, w, 32f * u), StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, Feedback.Kinds[c].Hint, Plain(15.5f), TextSub, new RectangleF(x, r.Y + 53f * u, w, 26f * u), StringAlignment.Near, StringAlignment.Center, true);
            }

            // coracao, lampada e aviso, em traco
            void KindIcon(Graphics g, int c, float x, float y, float s, Color ink)
            {
                using (var p = new GraphicsPath())
                using (var pen = new Pen(ink, 2.6f * u))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    if (c == 0)
                    {
                        p.AddBezier(x, y - s * 0.45f, x - s * 0.35f, y - s * 1.15f, x - s * 1.25f, y - s * 0.85f, x - s, y - s * 0.05f);
                        p.AddBezier(x - s, y - s * 0.05f, x - s * 0.85f, y + s * 0.4f, x - s * 0.35f, y + s * 0.7f, x, y + s);
                        p.AddBezier(x, y + s, x + s * 0.35f, y + s * 0.7f, x + s * 0.85f, y + s * 0.4f, x + s, y - s * 0.05f);
                        p.AddBezier(x + s, y - s * 0.05f, x + s * 1.25f, y - s * 0.85f, x + s * 0.35f, y - s * 1.15f, x, y - s * 0.45f);
                        p.CloseFigure();
                    }
                    else if (c == 1)
                    {
                        float d = s * 1.4f;
                        p.AddArc(x - d / 2f, y - s, d, d, 125, 290);
                        p.AddLine(x + s * 0.32f, y + s * 0.52f, x - s * 0.32f, y + s * 0.52f);
                        p.CloseFigure();
                        p.AddLine(x - s * 0.26f, y + s * 0.95f, x + s * 0.26f, y + s * 0.95f);
                    }
                    else
                    {
                        p.AddPolygon(new PointF[] { new PointF(x, y - s * 0.9f), new PointF(x + s * 1.05f, y + s * 0.85f), new PointF(x - s * 1.05f, y + s * 0.85f) });
                        p.StartFigure();
                        p.AddLine(x, y - s * 0.25f, x, y + s * 0.22f);
                        p.StartFigure();
                        p.AddLine(x, y + s * 0.54f, x, y + s * 0.55f);
                    }
                    g.DrawPath(pen, p);
                }
            }

            void DrawStar(Graphics g, int c)
            {
                RectangleF r = ItemRect(RowStars, c);
                int i = RowStars * 8 + c;
                float focus = focusGlow[i], mark = markGlow[i], cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                float size = (19f + 3f * focus) * u;
                if (focus > 0.01f)
                    for (int k = 4; k >= 1; k--)
                        using (var halo = new SolidBrush(A(Accent1, (int)(16 * focus))))
                            g.FillEllipse(halo, cx - size - k * 2.5f * u, cy - size - k * 2.5f * u, (size + k * 2.5f * u) * 2f, (size + k * 2.5f * u) * 2f);
                using (var star = StarPath(cx, cy + 1f * u, size, size * 0.47f))
                using (var fill = new SolidBrush(Mix(Color.FromArgb(16, 255, 255, 255), Color.FromArgb(255, 255, 200, 70), mark)))
                using (var pen = new Pen(Mix(Mix(Color.FromArgb(120, 200, 210, 235), Color.FromArgb(255, 255, 214, 110), mark), Color.White, focus * 0.6f), 1.8f * u))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.FillPath(fill, star);
                    g.DrawPath(pen, star);
                }
            }

            void DrawTag(Graphics g, int index)
            {
                int r = RowTags + index / 4, c = index % 4, i = r * 8 + c;
                RectangleF a = ItemRect(r, c);
                Box(g, a, 14f, focusGlow[i], markGlow[i]);
                // caixinha de marcar: mostra que da para escolher varias
                var tick = new RectangleF(a.X + 16f * u, a.Y + (a.Height - 20f * u) / 2f, 20f * u, 20f * u);
                FillRound(g, tick, 6f * u, A(Accent1, (int)(255 * markGlow[i])));
                StrokeRound(g, tick, 6f * u, Mix(Color.FromArgb(120, 200, 210, 235), Accent1, markGlow[i]), 1.5f * u);
                Check(g, tick.X + 10f * u, tick.Y + 10f * u, 5.6f * u, 2.4f * u, A(Color.FromArgb(8, 14, 28), (int)(255 * markGlow[i])), 1f);
                DrawText(g, Kind.Tags[index].Label, Bold(17f), Mix(Color.FromArgb(222, 230, 248), Color.White, markGlow[i]),
                    new RectangleF(a.X + 48f * u, a.Y, a.Width - 56f * u, a.Height), StringAlignment.Near, StringAlignment.Center, true);
            }

            // V desenhado ate a fracao done
            static void Check(Graphics g, float cx, float cy, float s, float width, Color ink, float done)
            {
                if (ink.A == 0 || done <= 0f) return;
                var a = new PointF(cx - s, cy + s * 0.05f);
                var b = new PointF(cx - s * 0.25f, cy + s * 0.75f);
                var c = new PointF(cx + s, cy - s * 0.7f);
                const float bend = 0.35f;
                float t = Clamp01(done / bend), k = Clamp01((done - bend) / (1f - bend));
                using (var pen = new Pen(ink, width))
                using (var p = new GraphicsPath())
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    p.AddLine(a, new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                    if (k > 0f) p.AddLine(b, new PointF(b.X + (c.X - b.X) * k, b.Y + (c.Y - b.Y) * k));
                    g.DrawPath(pen, p);
                }
            }

            void DrawField(Graphics g)
            {
                RectangleF r = ItemRect(RowText, 0);
                bool typing = step == Step.Typing;
                Field(g, r, typing ? 1f : focusGlow[RowText * 8]);
                if (typing) return;
                var inner = RectangleF.Inflate(r, -20f * u, -14f * u);
                bool empty = draft.Text.Trim().Length == 0;
                DrawText(g, empty ? "Escreva à vontade: o que aconteceu, o que faltou, o que você mudaria..." : draft.Text, Plain(19f), empty ? TextMuted : TextMain,
                    new RectangleF(inner.X, inner.Y, inner.Width, inner.Height), StringAlignment.Near, StringAlignment.Near, false);
            }

            void Field(Graphics g, RectangleF r, float focus)
            {
                Box(g, r, 16f, focus, 0f);
                FillRound(g, RectangleF.Inflate(r, -2f * u, -2f * u), 14f * u, FieldColor);
                if (draft.Text.Length > 0)
                    DrawText(g, draft.Text.Length + " / " + Feedback.MaxText, Plain(14.5f), draft.Text.Length >= Feedback.MaxText ? Warn : TextSub,
                        new RectangleF(r.Right - 220f * u, r.Y - 30f * u, 216f * u, 26f * u), StringAlignment.Far, StringAlignment.Center, true);
            }

            void DrawEnd(Graphics g)
            {
                int i = RowEnd * 8;
                RectangleF no = ItemRect(RowEnd, 0), yes = ItemRect(RowEnd, 1);
                Box(g, no, 16f, focusGlow[i], 0f);
                DrawText(g, "Agora não", Bold(18f), TextMain, no, StringAlignment.Center, StringAlignment.Center, true);
                if (warning.Length > 0)
                    DrawText(g, warning, Bold(16f), Warn, RectangleF.FromLTRB(no.Right + 20f * u, no.Y, yes.X - 20f * u, no.Bottom), StringAlignment.Center, StringAlignment.Center, false);
                if (Kind == null) return;
                Box(g, yes, 16f, focusGlow[i + 1], 1f);
                using (var path = Round(yes, 16f * u))
                using (var fill = new LinearGradientBrush(RectangleF.Inflate(yes, 1f, 1f), Accent1, Accent2, 20f)) g.FillPath(fill, path);
                if (focusGlow[i + 1] > 0.01f) StrokeRound(g, yes, 16f * u, A(Color.White, (int)(230 * focusGlow[i + 1])), 2.4f * u);
                Color ink = Color.FromArgb(8, 14, 30);
                bool sending = step == Step.Sending;
                DrawText(g, sending ? "Enviando..." : "Enviar", Bold(20.5f), ink, yes, StringAlignment.Center, StringAlignment.Center, true);
                if (!sending) return;
                using (var pen = new Pen(ink, 3f * u))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, yes.X + 30f * u, yes.Y + 18f * u, 20f * u, 20f * u, ClockSince(stepAt) * 420f % 360f, 250f);
                }
            }

            void DrawTyping(Graphics g)
            {
                Header(g, "Conte do seu jeito", "Escolha as letras com o direcional. O texto fica guardado se você voltar.");
                Field(g, Area(Side, 124f, PanelW - Side * 2f, 196f), 1f);
                keys.Draw(g);
                Hints(g, keys.Hints());
            }

            void DrawFinished(Graphics g)
            {
                float t = ClockSince(stepAt), cx = panel.X + panel.Width / 2f, cy = panel.Y + 320f * u;
                float grow = 1f - (float)Math.Pow(1f - Clamp01(t / 0.45f), 3), size = 74f * u * grow;
                // brilho e faiscas que se abrem uma vez
                for (int k = 6; k >= 1; k--)
                    using (var halo = new SolidBrush(A(Accent1, 13))) g.FillEllipse(halo, cx - size - k * 9f * u, cy - size - k * 9f * u, (size + k * 9f * u) * 2f, (size + k * 9f * u) * 2f);
                float burst = Clamp01((t - 0.15f) / 1.1f);
                if (burst > 0f && burst < 1f)
                    for (int k = 0; k < 14; k++)
                    {
                        double angle = k * Math.PI * 2.0 / 14.0 + 0.2;
                        float far = (90f + (k % 3 * 34f + 120f) * (1f - (float)Math.Pow(1f - burst, 3))) * u, s = (k % 2 == 0 ? 12f : 8f) * u * (1f - burst);
                        if (s < 0.5f || Math.Sin(angle) > 0.4) continue; // sem passar por cima do texto
                        using (var spark = SparkPath(cx + (float)Math.Cos(angle) * far, cy + (float)Math.Sin(angle) * far, s, s * 0.28f))
                        using (var b = new SolidBrush(k % 2 == 0 ? Accent1 : Accent2)) g.FillPath(b, spark);
                    }
                if (size > 2f)
                {
                    var disc = new RectangleF(cx - size, cy - size, size * 2f, size * 2f);
                    using (var fill = new LinearGradientBrush(RectangleF.Inflate(disc, 1f, 1f), Accent1, Accent2, 45f)) g.FillEllipse(fill, disc);
                }
                Check(g, cx, cy, 34f * u, 10f * u, Color.FromArgb(8, 14, 30), Clamp01((t - 0.25f) / 0.35f));

                int show = (int)(255 * Clamp01((t - 0.3f) / 0.3f));
                bool sent = result == Feedback.Result.Sent;
                DrawText(g, sent ? "Recebemos. Obrigado!" : "Guardado. Obrigado!", Bold(36f), A(TextMain, show), Area(Side, 446f, PanelW - Side * 2f, 54f), StringAlignment.Center, StringAlignment.Center, true);
                DrawText(g, sent ? "Sua resposta chegou e vai ajudar a escolher o que melhora primeiro." :
                        "Não consegui falar com o servidor agora. Sua resposta está neste PC e o Noah envia sozinho em uma próxima abertura.",
                    Plain(20f), A(TextSub, show), Area(190f, 508f, PanelW - 380f, 84f), StringAlignment.Center, StringAlignment.Near, false);
                Hints(g, new KeyHint("A", "Enter", "Voltar ao Noah"));
            }
        }
    }
}
