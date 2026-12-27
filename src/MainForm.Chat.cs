// ============================================================
//  NOAH PLAY - assistente dentro do app (barra de busca/chat)
//  A barra no topo abre um chat que fica por cima da biblioteca.
//  Aceita digitacao e voz, guarda o historico e usa o OpenCode
//  que ja esta aberto neste PC.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        const int EM_SETCUEBANNER = 0x1501;

        static readonly Color ChatInputBg = Color.FromArgb(19, 26, 43);

        class ChatMsg
        {
            public string Role = "assistant";
            public string Text = "";
            public long Time;
            public bool Error;
            public bool Pending;
        }

        class ChatBubbleLayout
        {
            public ChatMsg Msg;
            public RectangleF Rect;
            public float TextX, TextY, TextW;
        }

        readonly List<ChatMsg> chatMsgs = new List<ChatMsg>();
        readonly OpenCodeChat chatClient = new OpenCodeChat();
        readonly List<ChatBubbleLayout> chatBubbles = new List<ChatBubbleLayout>();
        readonly List<RectangleF> chatChipRects = new List<RectangleF>();
        readonly List<string> chatChipTexts = new List<string>();
        readonly string[] chatSuggestions = new string[] {
            "O que dá para fazer no Noah Play?",
            "Como jogar na TV?",
            "Como trocar a skin?",
            "Para que serve o assistente?"
        };

        TextBox chatInput;
        bool chatOpen, chatBusy, voiceBusy, chatUnread, chatWarmStarted, chatReturnToGame;
        string chatNotice = "";
        float chatScroll, chatScrollTarget, chatMaxScroll;
        int chatHover = -1;
        RectangleF chatPanel = RectangleF.Empty;
        RectangleF chatCloseRect = RectangleF.Empty, chatMicRect = RectangleF.Empty, chatSendRect = RectangleF.Empty;
        RectangleF chatInputFrame = RectangleF.Empty, chatViewport = RectangleF.Empty;

        // ================= historico =================

        string ChatStorePath { get { return Path.Combine(config.Dir, "chat.json"); } }

        void LoadChatStore()
        {
            try
            {
                chatMsgs.Clear();
                if (!File.Exists(ChatStorePath)) return;
                Dictionary<string, object> root = Json.Obj(File.ReadAllText(ChatStorePath, Encoding.UTF8));
                if (root == null) return;
                chatClient.SessionId = Json.S(root, "sessionId", "");
                List<object> arr = Json.GetList(root, "messages");
                if (arr == null) return;
                foreach (object o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string role = Json.S(d, "role", "");
                    string text = Json.S(d, "text", "");
                    if ((role != "user" && role != "assistant") || text.Length == 0) continue;
                    chatMsgs.Add(new ChatMsg
                    {
                        Role = role,
                        Text = text,
                        Time = Json.L(d, "time", 0),
                        Error = Json.I(d, "error", 0) != 0
                    });
                }
                if (chatMsgs.Count > 40) chatMsgs.RemoveRange(0, chatMsgs.Count - 40);
            }
            catch { chatMsgs.Clear(); }
        }

        void SaveChatStore()
        {
            try
            {
                Directory.CreateDirectory(config.Dir);
                var arr = new List<object>();
                int start = Math.Max(0, chatMsgs.Count - 40);
                for (int i = start; i < chatMsgs.Count; i++)
                {
                    ChatMsg m = chatMsgs[i];
                    if (m.Pending || string.IsNullOrEmpty(m.Text)) continue;
                    var d = new Dictionary<string, object>();
                    d["role"] = m.Role;
                    d["text"] = m.Text;
                    d["time"] = m.Time;
                    d["error"] = m.Error ? 1 : 0;
                    arr.Add(d);
                }
                var root = new Dictionary<string, object>();
                root["sessionId"] = chatClient.SessionId;
                root["messages"] = arr;
                File.WriteAllText(ChatStorePath, Json.Stringify(root), new UTF8Encoding(false));
            }
            catch { }
        }

        // ================= barra dentro da cena =================

        RectangleF AiBarRect(LayoutInfo l)
        {
            float u = U;
            return new RectangleF(l.Detail.X, l.Tabs.Y + 4f * u, l.Detail.Width, 36f * u);
        }

        // fica no cache da cena (muda so quando a tela/categoria/skin mudam)
        void DrawAiBar(Graphics g, LayoutInfo l)
        {
            float u = U;
            RectangleF r = AiBarRect(l);
            float rad = r.Height / 2f;
            using (GraphicsPath path = Round(r, rad))
            {
                using (var bg = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(4f, r.Width), r.Height),
                    Color.FromArgb(40, 255, 255, 255), Color.FromArgb(16, 255, 255, 255), 0f))
                    g.FillPath(bg, path);
                using (var pen = new Pen(A(Accent1, 95), Math.Max(1f, 1.2f * u))) g.DrawPath(pen, path);
            }
            float cx = r.X + 23f * u, cy = r.Y + r.Height / 2f;
            using (GraphicsPath sp = SparkPath(cx, cy, 9f * u, 2.6f * u))
            using (var sb = new SolidBrush(Accent1)) g.FillPath(sb, sp);

            var hintFont = F("Segoe UI", 12f * u, FontStyle.Regular);
            string hint = "abrir";
            float hintW = TextW(g, hint, hintFont);
            float chipW = 28f * u, chipH = 23f * u;
            float groupW = chipW + 6f * u + hintW;
            float gx = r.Right - 15f * u - groupW;
            DrawText(g, "Pergunte ou fale com o assistente", F("Segoe UI", 13.5f * u, FontStyle.Bold),
                Color.FromArgb(238, 226, 234, 255),
                new RectangleF(r.X + 40f * u, r.Y, Math.Max(10f, gx - 10f * u - (r.X + 40f * u)), r.Height),
                StringAlignment.Near, StringAlignment.Center, true);
            var kr = new RectangleF(gx, cy - chipH / 2f, chipW, chipH);
            FillRound(g, kr, 7f * u, Color.FromArgb(36, 255, 255, 255));
            StrokeRound(g, kr, 7f * u, Color.FromArgb(72, 255, 255, 255), Math.Max(1f, 1.1f * u));
            DrawText(g, "/", F("Segoe UI", 13f * u, FontStyle.Bold), Color.FromArgb(240, 235, 240, 255), kr,
                StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, hint, hintFont, TextSub, new RectangleF(kr.Right + 6f * u, r.Y, hintW + 4f * u, r.Height),
                StringAlignment.Near, StringAlignment.Center, true);
        }

        // desenhado por cima da cena: pulsa quando o assistente esta pensando ou ouvindo
        void DrawAiBarStatus(Graphics g, LayoutInfo l)
        {
            if (chatOpen || (!chatBusy && !chatUnread && !voiceBusy)) return;
            float u = U;
            RectangleF bar = AiBarRect(l);
            string text = voiceBusy ? "Ouvindo..." : (chatBusy ? "Pensando..." : "Nova resposta");
            var font = F("Segoe UI", 12.5f * u, FontStyle.Bold);
            float tw = TextW(g, text, font);
            float w = Math.Min(bar.Width - 30f * u, tw + 54f * u);
            float h = bar.Height - 2f * u;
            var pill = new RectangleF(bar.Right - w, bar.Y + 1f * u, w, h);
            FillRound(g, pill, h / 2f, Color.FromArgb(250, 22, 30, 48));
            Color line = voiceBusy ? Warn : (chatBusy ? Accent1 : Good);
            StrokeRound(g, pill, h / 2f, A(line, 150), Math.Max(1f, 1.1f * u));
            float pulse = (chatBusy || voiceBusy) ? (0.55f + 0.45f * (float)Math.Sin(time * 6f)) : 1f;
            float ds = 8f * u;
            using (var b = new SolidBrush(A(line, (int)(255 * pulse)))) g.FillEllipse(b, pill.X + 16f * u, pill.Y + (h - ds) / 2f, ds, ds);
            DrawText(g, text, font, Color.FromArgb(240, 240, 247, 255), new RectangleF(pill.X + 30f * u, pill.Y, tw + 6f * u, h),
                StringAlignment.Near, StringAlignment.Center, true);
        }

        // ================= abrir / fechar =================

        RectangleF ChatPanelBounds()
        {
            float u = U;
            float pw = Math.Min(W - 80f * u, 1000f * u);
            float ph = Math.Min(H - 70f * u, 780f * u);
            return new RectangleF((W - pw) / 2f, (H - ph) / 2f, Math.Max(240f * u, pw), Math.Max(260f * u, ph));
        }

        Rectangle ChatInvalidateRect()
        {
            RectangleF p = ChatPanelBounds();
            Rectangle r = Rectangle.Round(RectangleF.Inflate(p, 44f * U, 44f * U));
            r.Intersect(ClientRectangle);
            if (r.Width <= 0 || r.Height <= 0) r = ClientRectangle;
            return r;
        }

        void EnsureChatInput()
        {
            if (chatInput != null) return;
            chatInput = new TextBox();
            chatInput.BorderStyle = BorderStyle.None;
            chatInput.AutoSize = false;
            chatInput.Multiline = false;
            chatInput.MaxLength = 1200;
            chatInput.BackColor = ChatInputBg;
            chatInput.ForeColor = Color.FromArgb(244, 246, 255);
            chatInput.Visible = false;
            chatInput.TabStop = false;
            chatInput.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter)
                {
                    ke.Handled = true;
                    ke.SuppressKeyPress = true;
                    SendChatFromBox();
                }
            };
            chatInput.MouseWheel += delegate(object s, MouseEventArgs me) { ScrollChat(me.Delta > 0 ? 1 : -1); };
            // atualiza o botao de enviar (aceso/apagado) conforme o texto digitado
            chatInput.TextChanged += delegate { if (chatOpen && chatInput != null) Invalidate(); };
            chatInput.HandleCreated += delegate
            {
                try { SendMessage(chatInput.Handle, EM_SETCUEBANNER, new IntPtr(1), "Digite ou fale com o assistente..."); } catch { }
            };
            Controls.Add(chatInput);
        }

        void LayoutChatInput()
        {
            if (chatInput == null) return;
            float u = U;
            RectangleF p = ChatPanelBounds();
            float pad = 26f * u;
            float inputH = 56f * u;
            float hintH = 26f * u;
            float bottomPad = 18f * u;
            float frameY = p.Bottom - bottomPad - hintH - inputH;
            var frame = new RectangleF(p.X + pad, frameY, p.Width - pad * 2f, inputH);
            float btn = 40f * u, gap = 10f * u;
            float sendX = frame.Right - 10f * u - btn;
            float micX = sendX - gap - btn;
            float textX = frame.X + 22f * u;
            float textW = Math.Max(20f, micX - 16f * u - textX);
            int h = Math.Max(18, (int)Math.Round(28f * u));
            int y = (int)Math.Round(frame.Y + (frame.Height - h) / 2f);
            var r = new Rectangle((int)Math.Round(textX), y, (int)Math.Round(textW), h);
            try
            {
                Font f = F("Segoe UI", 15.5f * u, FontStyle.Regular);
                if (chatInput.Font != f) chatInput.Font = f;
                if (chatInput.Bounds != r) chatInput.Bounds = r;
            }
            catch { }
        }

        void FocusChatInput()
        {
            if (chatInput == null || !chatOpen) return;
            try { chatInput.Focus(); } catch { }
        }

        void StartChatWarmUp()
        {
            if (chatWarmStarted) return;
            chatWarmStarted = true;
            Thread t = new Thread(delegate()
            {
                try
                {
                    string err = chatClient.EnsureSession();
                    if (err == null) Ui(delegate { if (!IsDisposed) SaveChatStore(); });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OpenChat(string draft)
        {
            if (chatOpen)
            {
                if (chatInput != null)
                {
                    if (!string.IsNullOrEmpty(draft)) chatInput.Text = draft;
                    FocusChatInput();
                }
                return;
            }
            EnsureChatInput();
            chatOpen = true;
            chatUnread = false;
            chatNotice = "";
            chatHover = -1;
            chatScroll = 0;
            chatScrollTarget = 0;
            brandHover = false;
            lastMouseMove = time;
            ShowCursorNow();
            if (chatInput != null)
            {
                chatInput.Text = draft ?? "";
                chatInput.Visible = true;
                chatInput.BringToFront();
                LayoutChatInput();
            }
            StartChatWarmUp();
            try { Activate(); } catch { }
            FocusChatInput();
            Invalidate();
            try { Update(); } catch { }
        }

        void CloseChat()
        {
            if (!chatOpen) return;
            chatOpen = false;
            chatHover = -1;
            chatNotice = "";
            chatScroll = 0;
            chatScrollTarget = 0;
            chatScroll = 0;
            if (chatInput != null)
            {
                try { chatInput.Visible = false; } catch { }
            }
            bool backToGame = chatReturnToGame;
            chatReturnToGame = false;
            Invalidate();
            try { Update(); } catch { }
            if (backToGame && launching != null) ReturnToCurrentGame();
        }

        // chamado pelo menu do assistente (Y) enquanto um jogo esta aberto ou na biblioteca
        void OpenChatFromAssistant()
        {
            CloseAssist();
            if (launching != null) RestoreMain();
            OpenChat("");
            chatReturnToGame = launching != null && launchPresented;
        }

        // ================= enviar / receber =================

        void SendChatFromBox()
        {
            if (chatInput == null) return;
            string text = (chatInput.Text ?? "").Trim();
            if (text.Length == 0)
            {
                chatNotice = "Digite ou fale algo primeiro.";
                return;
            }
            if (chatBusy)
            {
                chatNotice = "Espere a resposta anterior terminar.";
                return;
            }
            if (voiceBusy)
            {
                chatNotice = "Aguarde o microfone terminar de ouvir.";
                return;
            }
            chatInput.Text = "";
            SendChat(text);
        }

        void SendChat(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || chatBusy) return;
            chatNotice = "";
            ChatMsg placeholder = new ChatMsg { Role = "assistant", Text = "", Time = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds, Pending = true };
            chatMsgs.Add(new ChatMsg { Role = "user", Text = text, Time = placeholder.Time });
            chatMsgs.Add(placeholder);
            while (chatMsgs.Count > 80) chatMsgs.RemoveAt(0);
            chatBusy = true;
            chatUnread = false;
            chatScrollTarget = 0;
            SaveChatStore();
            FocusChatInput();
            Invalidate();
            try { Update(); } catch { }

            string prompt = text;
            Thread t = new Thread(delegate()
            {
                ChatReply reply = null;
                string fatal = null;
                try
                {
                    reply = chatClient.Send(prompt,
                        delegate(string partial)
                        {
                            Ui(delegate
                            {
                                if (IsDisposed) return;
                                if (partial == null) partial = "";
                                placeholder.Text = partial;
                                placeholder.Pending = partial.Length == 0;
                                chatScrollTarget = 0;
                            });
                        },
                        delegate(string sid)
                        {
                            Ui(delegate { if (!IsDisposed) SaveChatStore(); });
                        });
                }
                catch
                {
                    fatal = "Não consegui falar com o assistente agora. Tente de novo.";
                }
                string err = fatal;
                string okText = null;
                if (err == null)
                {
                    if (reply == null) err = "Não consegui falar com o assistente agora. Tente de novo.";
                    else if (reply.Ok) okText = reply.Text;
                    else err = string.IsNullOrEmpty(reply.Error) ? "Não consegui falar com o assistente agora. Tente de novo." : reply.Error;
                }
                Ui(delegate { if (!IsDisposed) FinishChatReply(placeholder, okText, err); });
            });
            t.IsBackground = true;
            t.Start();
        }

        void FinishChatReply(ChatMsg placeholder, string text, string error)
        {
            chatBusy = false;
            placeholder.Pending = false;
            if (error != null)
            {
                placeholder.Error = true;
                placeholder.Text = error;
            }
            else
            {
                placeholder.Error = false;
                placeholder.Text = string.IsNullOrEmpty(text) ? "Pronto." : text;
            }
            chatScrollTarget = 0;
            if (!chatOpen)
            {
                chatUnread = true;
                Toast("Assistente respondeu. Pressione / para ler.");
            }
            SaveChatStore();
            Invalidate();
        }

        void ToggleVoice()
        {
            if (voiceBusy) return;
            if (chatBusy)
            {
                chatNotice = "Espere a resposta terminar para falar de novo.";
                return;
            }
            if (!chatOpen) return;
            voiceBusy = true;
            chatNotice = "";
            ShowCursorNow();
            FocusChatInput();
            Invalidate();
            try { Update(); } catch { }

            Thread t = new Thread(delegate()
            {
                string text = null;
                string err = null;
                try
                {
                    text = VoiceInput.Listen();
                    if (string.IsNullOrEmpty(text)) err = "Não entendi o que você falou. Clique no microfone e fale de novo.";
                }
                catch (VoiceException vex) { err = vex.Message; }
                catch { err = "Não consegui ouvir agora. Confira o microfone e tente de novo."; }
                Ui(delegate
                {
                    if (IsDisposed) return;
                    voiceBusy = false;
                    if (text != null && text.Length > 0)
                    {
                        if (chatBusy) { if (chatInput != null) chatInput.Text = text; chatNotice = "O microfone captou. Envie quando a resposta atual terminar."; }
                        else { chatNotice = ""; SendChat(text); }
                    }
                    else
                    {
                        chatNotice = err ?? "Não entendi o que você falou. Clique no microfone e fale de novo.";
                        FocusChatInput();
                        Invalidate();
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // ================= mouse / controle no chat =================

        void ScrollChat(int steps)
        {
            if (!chatOpen) return;
            chatScrollTarget = Math.Max(0f, Math.Min(chatMaxScroll, chatScrollTarget + steps * 96f * U));
            // acorda o timer para a rolagem suave comecar na hora
            if (timer != null && timer.Interval > ActiveInterval) timer.Interval = ActiveInterval;
        }

        void UpdateChatPointer(Point pt)
        {
            int h = -1;
            if (chatCloseRect.Contains(pt)) h = 1;
            else if (chatMicRect.Contains(pt)) h = 2;
            else if (chatSendRect.Contains(pt)) h = 3;
            else
            {
                for (int i = 0; i < chatChipRects.Count; i++)
                    if (chatChipRects[i].Contains(pt)) { h = 4 + i; break; }
            }
            chatHover = h;
        }

        void HandleChatClick(MouseEventArgs e)
        {
            if (!chatOpen) return;
            UpdateChatPointer(e.Location);
            if (e.Button == MouseButtons.Right) return;
            if (chatCloseRect.Contains(e.Location)) { CloseChat(); return; }
            if (chatMicRect.Contains(e.Location)) { ToggleVoice(); return; }
            if (chatSendRect.Contains(e.Location)) { SendChatFromBox(); FocusChatInput(); return; }
            for (int i = 0; i < chatChipRects.Count; i++)
            {
                if (chatChipRects[i].Contains(e.Location))
                {
                    if (i < chatChipTexts.Count) { chatNotice = ""; SendChat(chatChipTexts[i]); }
                    return;
                }
            }
            if (!chatPanel.Contains(e.Location)) { CloseChat(); return; }
            FocusChatInput();
        }

        void HandleChatButton(Pad.Btn b)
        {
            if (b == Pad.Btn.B || b == Pad.Btn.Back || b == Pad.Btn.Assistant || b == Pad.Btn.Ai) { CloseChat(); return; }
            if (b == Pad.Btn.X) { ToggleVoice(); return; }
            if (b == Pad.Btn.Up) { ScrollChat(1); return; }
            if (b == Pad.Btn.Down) { ScrollChat(-1); return; }
            if (b == Pad.Btn.LB) { ScrollChat(3); return; }
            if (b == Pad.Btn.RB) { ScrollChat(-3); return; }
            if (b == Pad.Btn.Y) { FocusChatInput(); return; }
        }

        // ================= desenho do chat =================

        void DrawChat(Graphics g)
        {
            float u = U;
            RectangleF p = ChatPanelBounds();
            chatPanel = p;
            using (var dim = new SolidBrush(Color.FromArgb(182, 5, 7, 20))) g.FillRectangle(dim, 0, 0, W, H);
            DrawPanelBox(g, p, 28f * u, Accent1);

            float pad = 26f * u;
            float headerH = 68f * u;
            float iconX = p.X + pad + 15f * u, iconY = p.Y + pad + 10f * u;
            using (var halo = new SolidBrush(A(Accent1, 34))) g.FillEllipse(halo, iconX - 21f * u, iconY - 21f * u, 42f * u, 42f * u);
            using (GraphicsPath sp = SparkPath(iconX, iconY, 13f * u, 3.6f * u))
            using (var sb = new SolidBrush(Accent1)) g.FillPath(sb, sp);

            DrawText(g, "Assistente", F("Segoe UI", 20f * u, FontStyle.Bold), TextMain,
                new RectangleF(p.X + pad + 48f * u, p.Y + pad - 2f * u, 240f * u, 30f * u), StringAlignment.Near, StringAlignment.Center, true);

            string status;
            Color statusCol;
            bool pulsing = false;
            if (voiceBusy) { status = "Ouvindo... fale agora"; statusCol = Warn; pulsing = true; }
            else if (chatBusy) { status = "Pensando na resposta..."; statusCol = Accent1; pulsing = true; }
            else if (!string.IsNullOrEmpty(chatNotice)) { status = chatNotice; statusCol = Warn; }
            else { status = "Digite ou use o microfone · respostas do OpenCode neste PC"; statusCol = TextSub; }
            float pulse = pulsing ? (0.5f + 0.5f * (float)Math.Sin(time * 6.5f)) : 1f;
            float subX = p.X + pad + 48f * u, subY = p.Y + pad + 28f * u;
            float subW = Math.Max(20f, p.Right - pad - 54f * u - subX);
            using (var b = new SolidBrush(A(statusCol, (int)(255 * (pulsing ? (0.45f + 0.55f * pulse) : 1f)))))
                g.FillEllipse(b, subX, subY + 9f * u, 7f * u, 7f * u);
            DrawText(g, status, F("Segoe UI", 11.8f * u, FontStyle.Regular), Mix(statusCol, TextSub, 0.3f),
                new RectangleF(subX + 14f * u, subY, Math.Max(10f, subW - 14f * u), 25f * u), StringAlignment.Near, StringAlignment.Center, true);

            // botao fechar
            float cb = 36f * u;
            chatCloseRect = new RectangleF(p.Right - pad - cb, p.Y + pad + 1f * u, cb, cb);
            bool closeHot = chatHover == 1;
            FillRound(g, chatCloseRect, cb / 2f, closeHot ? A(Accent1, 46) : Color.FromArgb(18, 255, 255, 255));
            StrokeRound(g, chatCloseRect, cb / 2f, closeHot ? A(Accent1, 150) : Color.FromArgb(56, 255, 255, 255), Math.Max(1f, 1.1f * u));
            using (var xp = new Pen(Color.FromArgb(232, 232, 240, 255), Math.Max(1.4f, 1.8f * u)))
            {
                float q = 7f * u, ccx = chatCloseRect.X + cb / 2f, ccy = chatCloseRect.Y + cb / 2f;
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                g.DrawLine(xp, ccx - q, ccy - q, ccx + q, ccy + q);
                g.DrawLine(xp, ccx + q, ccy - q, ccx - q, ccy + q);
            }

            // divisor + area de mensagens
            float divY = p.Y + headerH + 6f * u;
            using (var lp = new Pen(Color.FromArgb(24, 255, 255, 255), Math.Max(1f, 1f * u)))
                g.DrawLine(lp, p.X + pad, divY, p.Right - pad, divY);

            float inputH = 56f * u, hintH = 26f * u, bottomPad = 18f * u;
            float frameY = p.Bottom - bottomPad - hintH - inputH;
            chatInputFrame = new RectangleF(p.X + pad, frameY, p.Width - pad * 2f, inputH);
            float btn = 40f * u, gap = 10f * u;
            float sendX = chatInputFrame.Right - 10f * u - btn;
            float micX = sendX - gap - btn;
            chatSendRect = new RectangleF(sendX, frameY + (inputH - btn) / 2f, btn, btn);
            chatMicRect = new RectangleF(micX, frameY + (inputH - btn) / 2f, btn, btn);
            chatViewport = new RectangleF(p.X + pad, divY + 8f * u, p.Width - pad * 2f, Math.Max(20f, frameY - 10f * u - (divY + 8f * u)));

            DrawChatMessages(g, chatViewport, u, pulse);

            // caixa de digitacao (o TextBox de verdade fica por cima desta area)
            bool inputFocus = chatInput != null && chatInput.Focused;
            using (GraphicsPath path = Round(chatInputFrame, 16f * u))
            {
                using (var fill = new SolidBrush(ChatInputBg)) g.FillPath(fill, path);
                Color border = voiceBusy ? A(Warn, (int)(150 + 90 * pulse)) : (inputFocus ? A(Accent1, 150) : Color.FromArgb(56, 255, 255, 255));
                using (var pen = new Pen(border, Math.Max(1f, 1.2f * u))) g.DrawPath(pen, path);
            }

            // microfone
            bool micHot = chatHover == 2;
            Color micCol = voiceBusy ? Warn : (chatBusy ? Color.FromArgb(110, 124, 152) : (micHot ? Accent1 : Color.FromArgb(210, 224, 232, 252)));
            if (voiceBusy)
            {
                using (var halo = new SolidBrush(A(Warn, (int)(34 + 40 * pulse))))
                    g.FillEllipse(halo, chatMicRect.X - 3f * u, chatMicRect.Y - 3f * u, chatMicRect.Width + 6f * u, chatMicRect.Height + 6f * u);
            }
            else if (micHot && !chatBusy)
            {
                using (var halo = new SolidBrush(A(Accent1, 40))) g.FillEllipse(halo, chatMicRect.X, chatMicRect.Y, chatMicRect.Width, chatMicRect.Height);
            }
            DrawMicIcon(g, chatMicRect, micCol, u);

            // enviar
            bool canSend = chatInput != null && chatInput.TextLength > 0 && !chatBusy && !voiceBusy;
            bool sendHot = chatHover == 3;
            using (GraphicsPath sp2 = Round(chatSendRect, chatSendRect.Height / 2f))
            {
                if (canSend)
                {
                    using (var br = new LinearGradientBrush(new RectangleF(chatSendRect.X - 1f, chatSendRect.Y, chatSendRect.Width + 2f, chatSendRect.Height), Accent1, Accent2, 0f))
                        g.FillPath(br, sp2);
                }
                else FillRound(g, chatSendRect, chatSendRect.Height / 2f, Color.FromArgb(24, 255, 255, 255));
            }
            Color arrowCol = canSend ? Color.FromArgb(255, 10, 14, 40) : Color.FromArgb(110, 170, 182, 210);
            using (var ap = new Pen(arrowCol, Math.Max(1.8f, 2.2f * u)))
            {
                float acx = chatSendRect.X + chatSendRect.Width / 2f, acy = chatSendRect.Y + chatSendRect.Height / 2f, a = 8f * u;
                ap.StartCap = LineCap.Round; ap.EndCap = LineCap.Round;
                g.DrawLine(ap, acx, acy + a, acx, acy - a);
                g.DrawLine(ap, acx - a * 0.72f, acy - a * 0.2f, acx, acy - a);
                g.DrawLine(ap, acx + a * 0.72f, acy - a * 0.2f, acx, acy - a);
            }

            DrawText(g, "Enter envia  ·  Esc fecha  ·  botão X fala pelo microfone", F("Segoe UI", 10.8f * u, FontStyle.Regular), TextMuted,
                new RectangleF(p.X + pad + 4f * u, frameY + inputH + 4f * u, p.Width - pad * 2f - 8f * u, hintH - 4f * u),
                StringAlignment.Center, StringAlignment.Center, true);

            LayoutChatInput();
        }

        void DrawMicIcon(Graphics g, RectangleF r, Color col, float u)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float cw = 8f * u, ch = 15f * u;
            using (var pen = new Pen(col, Math.Max(1.6f, 2f * u)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                var cap = new RectangleF(cx - cw / 2f, cy - ch * 0.78f, cw, ch);
                using (GraphicsPath path = Round(cap, cw / 2f)) g.DrawPath(pen, path);
                var arcR = new RectangleF(cx - 8.5f * u, cy - 9f * u, 17f * u, 18f * u);
                g.DrawArc(pen, arcR, 24f, 132f);
                g.DrawLine(pen, cx, cy + 9.5f * u, cx, cy + 13.5f * u);
                g.DrawLine(pen, cx - 5f * u, cy + 13.5f * u, cx + 5f * u, cy + 13.5f * u);
            }
        }

        void DrawChatMessages(Graphics g, RectangleF view, float u, float pulse)
        {
            chatBubbles.Clear();
            chatChipRects.Clear();
            chatChipTexts.Clear();
            if (chatMsgs.Count == 0)
            {
                chatMaxScroll = 0f;
                chatScroll = 0f;
                chatScrollTarget = 0f;
                DrawChatWelcome(g, view, u);
                return;
            }

            Font bodyFont = F("Segoe UI", 14.5f * u, FontStyle.Regular);
            float padX = 16f * u, padY = 11f * u, gap = 10f * u;
            float maxBubble = view.Width * 0.78f;
            float y = 0f;
            for (int i = 0; i < chatMsgs.Count; i++)
            {
                ChatMsg msg = chatMsgs[i];
                bool dots = msg.Pending && string.IsNullOrEmpty(msg.Text);
                float bw, bh;
                if (dots)
                {
                    bw = 152f * u;
                    bh = 42f * u;
                }
                else
                {
                    float natural = TextW(g, msg.Text, bodyFont) + padX * 2f;
                    bw = Math.Min(maxBubble, Math.Max(76f * u, natural));
                    float wrapW = Math.Max(20f, bw - padX * 2f);
                    float th = MeasureWrapped(g, msg.Text, bodyFont, wrapW);
                    if (th <= 0f) th = bodyFont.GetHeight(g);
                    bh = th + padY * 2f;
                }
                float x = msg.Role == "user" ? view.Right - bw : view.X;
                var b = new ChatBubbleLayout();
                b.Msg = msg;
                b.Rect = new RectangleF(x, y, bw, bh);
                b.TextX = x + padX;
                b.TextY = y + padY;
                b.TextW = Math.Max(20f, bw - padX * 2f);
                chatBubbles.Add(b);
                y += bh + gap;
            }
            float total = y - gap;
            chatMaxScroll = Math.Max(0f, total - view.Height);
            if (chatScrollTarget > chatMaxScroll) chatScrollTarget = chatMaxScroll;
            if (chatScroll > chatMaxScroll) chatScroll = chatMaxScroll;
            float startY = total <= view.Height ? view.Y : view.Y + view.Height - total + chatScroll;

            GraphicsState st = g.Save();
            g.SetClip(view, CombineMode.Intersect);
            Font dotsFont = F("Segoe UI", 13f * u, FontStyle.Bold);
            for (int i = 0; i < chatBubbles.Count; i++)
            {
                ChatBubbleLayout b = chatBubbles[i];
                RectangleF r = b.Rect;
                r.Y = startY + b.Rect.Y;
                if (r.Bottom < view.Y - 2f || r.Top > view.Bottom + 2f) continue;
                ChatMsg msg = b.Msg;
                bool dots = msg.Pending && string.IsNullOrEmpty(msg.Text);
                if (dots)
                {
                    FillRound(g, r, 16f * u, Color.FromArgb(30, 255, 255, 255));
                    StrokeRound(g, r, 16f * u, A(Accent1, 80), Math.Max(1f, 1.1f * u));
                    int nd = 1 + ((int)(time * 2.6f)) % 3;
                    string txt = "Pensando" + new string('.', nd);
                    DrawText(g, txt, dotsFont, Color.FromArgb(220, 220, 232, 253), r, StringAlignment.Center, StringAlignment.Center, true);
                }
                else if (msg.Role == "user")
                {
                    using (GraphicsPath path = Round(r, 16f * u))
                    using (var br = new LinearGradientBrush(new RectangleF(r.X - 4f, r.Y, r.Width + 8f, r.Height), Accent1, Accent2, 0f))
                        g.FillPath(br, path);
                    DrawWrapped(g, msg.Text, bodyFont, Color.FromArgb(255, 10, 14, 40), b.TextX, startY + b.TextY, b.TextW);
                }
                else
                {
                    Color fill = msg.Error ? Color.FromArgb(30, 251, 191, 36) : Color.FromArgb(28, 255, 255, 255);
                    Color border = msg.Error ? A(Warn, 120) : Color.FromArgb(44, 255, 255, 255);
                    FillRound(g, r, 16f * u, fill);
                    StrokeRound(g, r, 16f * u, border, Math.Max(1f, 1.1f * u));
                    Color tc = msg.Error ? Color.FromArgb(255, 253, 231, 186) : Color.FromArgb(240, 236, 242, 255);
                    DrawWrapped(g, msg.Text, bodyFont, tc, b.TextX, startY + b.TextY, b.TextW);
                }
            }
            g.Restore(st);
        }

        void DrawChatWelcome(Graphics g, RectangleF view, float u)
        {
            float cx = view.X + view.Width / 2f;
            float cy = view.Y + view.Height * 0.30f;
            using (var halo2 = new SolidBrush(A(Accent1, 18))) g.FillEllipse(halo2, cx - 62f * u, cy - 62f * u, 124f * u, 124f * u);
            using (var halo = new SolidBrush(A(Accent1, 32))) g.FillEllipse(halo, cx - 44f * u, cy - 44f * u, 88f * u, 88f * u);
            using (GraphicsPath sp = SparkPath(cx, cy, 28f * u, 8f * u))
            using (var sb = new SolidBrush(Accent1)) g.FillPath(sb, sp);
            DrawText(g, "Pergunte ou fale com o assistente", F("Segoe UI", 24f * u, FontStyle.Bold), TextMain,
                new RectangleF(view.X + 10f * u, cy + 52f * u, view.Width - 20f * u, 40f * u), StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, "Ele responde aqui dentro, sem sair do Noah Play.\nUsa o OpenCode que já está aberto neste PC.",
                F("Segoe UI", 13f * u, FontStyle.Regular), TextSub,
                new RectangleF(view.X + view.Width * 0.06f, cy + 96f * u, view.Width * 0.88f, 50f * u), StringAlignment.Center, StringAlignment.Near, false);

            // sugestoes clicaveis
            var chipFont = F("Segoe UI", 12.5f * u, FontStyle.Bold);
            float chipH = 36f * u, cgap = 10f * u, cpad = 16f * u;
            float maxW = view.Width - 12f * u;
            float[] widths = new float[chatSuggestions.Length];
            for (int i = 0; i < widths.Length; i++) widths[i] = Math.Min(maxW, TextW(g, chatSuggestions[i], chipFont) + cpad * 2f);
            float yy = cy + 164f * u;
            int idx = 0;
            while (idx < chatSuggestions.Length && yy + chipH <= view.Bottom - 4f * u)
            {
                var row = new List<int>();
                float rw = 0f;
                while (idx < chatSuggestions.Length)
                {
                    float cw = widths[idx];
                    if (row.Count > 0 && rw + cgap + cw > maxW) break;
                    row.Add(idx);
                    rw += (row.Count > 1 ? cgap : 0f) + cw;
                    idx++;
                }
                float xx = view.X + Math.Max(6f * u, (view.Width - rw) / 2f);
                for (int k = 0; k < row.Count; k++)
                {
                    int si = row[k];
                    var r = new RectangleF(xx, yy, widths[si], chipH);
                    bool hot = chatHover == 4 + chatChipRects.Count;
                    FillRound(g, r, chipH / 2f, hot ? A(Accent1, 44) : Color.FromArgb(20, 255, 255, 255));
                    StrokeRound(g, r, chipH / 2f, hot ? A(Accent1, 150) : Color.FromArgb(60, 255, 255, 255), Math.Max(1f, 1.1f * u));
                    DrawText(g, chatSuggestions[si], chipFont, hot ? Color.FromArgb(250, 240, 247, 255) : Color.FromArgb(224, 214, 224, 250),
                        new RectangleF(r.X + cpad, r.Y, r.Width - cpad * 2f, r.Height), StringAlignment.Center, StringAlignment.Center, true);
                    chatChipRects.Add(r);
                    chatChipTexts.Add(chatSuggestions[si]);
                    xx += widths[si] + cgap;
                }
                yy += chipH + cgap;
            }
        }
    }
}
