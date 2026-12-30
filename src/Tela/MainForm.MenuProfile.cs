// ============================================================
//  NOAH PLAY - perfil do jogador: foto e nick
//  As fotos sao os arquivos da pasta catalogo\perfil: para trocar
//  ou acrescentar, basta mudar os arquivos. O nick e livre e pode
//  ser escrito com o controle. Tudo fica so neste PC (config.json).
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        const int MaxNick = 20, PhotoColumns = 4, PhotoRowsSeen = 3;
        static readonly string[] KeyRows = { "1234567890", "qwertyuiop", "asdfghjklç", "zxcvbnm._-", "áãâéêíóõôú" };
        static readonly string[] WideKeys = { "Maiúsculas", "Espaço", "Apagar", "Pronto" };
        static readonly float[] WideSizes = { 0.27f, 0.27f, 0.2f, 0.26f };

        List<string> photos;               // nomes dos arquivos; o primeiro ("") e a inicial do nick
        readonly Dictionary<string, Bitmap> photoFiles = new Dictionary<string, Bitmap>();
        readonly Dictionary<string, Bitmap> photoCircles = new Dictionary<string, Bitmap>();

        bool onNick;                       // foco no nick (senao, nas fotos)
        int photoAt;
        float photoScroll;
        string nickEdit;                   // texto sendo escrito; null = nao esta escrevendo
        bool capitals;
        int keyRow, keyCol;
        float keysT;                       // 0 = fotos, 1 = teclado

        bool caretShown;
        bool CaretOn { get { return time * 2f % 2f < 1.2f; } }
        bool NickEditing { get { return homeActive && nickEdit != null; } }

        // ================= fotos =================

        // fotos provisorias da primeira versao: a atualizacao so acrescenta arquivos, entao elas
        // continuam na pasta de quem ja tinha o Noah e precisam ficar de fora da lista
        static readonly string[] OldPhotos = { "01-astronauta.jpg", "02-raposa.jpg", "03-robo.jpg", "04-ninja.jpg", "05-gato.jpg",
            "06-cavaleiro.jpg", "07-fantasma.jpg", "08-dragao.jpg", "09-piloto.jpg", "10-maga.jpg", "11-panda.jpg" };

        static string PhotoFolder { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalogo", "perfil"); } }

        List<string> Photos()
        {
            if (photos != null) return photos;
            var list = new List<string>();
            try
            {
                foreach (string file in Directory.GetFiles(PhotoFolder))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    string name = Path.GetFileName(file);
                    if ((ext == ".jpg" || ext == ".jpeg" || ext == ".png") && Array.IndexOf(OldPhotos, name.ToLowerInvariant()) < 0) list.Add(name);
                }
            }
            catch { }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            list.Insert(0, "");
            return photos = list;
        }

        Bitmap PhotoFile(string name)
        {
            Bitmap photo;
            if (photoFiles.TryGetValue(name, out photo)) return photo;
            // o nome vem do arquivo de configuracao: so vale um arquivo que esteja mesmo na pasta
            photo = Photos().Contains(name) ? Scanner.LoadScaled(Path.Combine(PhotoFolder, name), 512) : null;
            photoFiles[name] = photo;
            return photo;
        }

        bool WarmAvatar()
        {
            foreach (string name in Photos())
                if (name.Length > 0 && !photoFiles.ContainsKey(name)) { PhotoFile(name); return true; }
            return false;
        }

        // foto redonda; sem foto, a inicial do nick nas cores da skin
        void DrawAvatar(Graphics g, string name, RectangleF r, bool ring)
        {
            int d = Math.Max(8, (int)Math.Round(r.Width));
            Bitmap photo = string.IsNullOrEmpty(name) ? null : PhotoFile(name);
            string letter = config.Nick.Length > 0 ? System.Globalization.StringInfo.GetNextTextElement(config.Nick).ToUpper() : "";
            string key = d + "|" + (photo != null ? name : "\n" + letter + Accent1.ToArgb());
            Bitmap circle;
            if (!photoCircles.TryGetValue(key, out circle))
            {
                if (photoCircles.Count > 90)
                {
                    foreach (Bitmap old in photoCircles.Values) old.Dispose();
                    photoCircles.Clear();
                }
                photoCircles[key] = circle = PaintAvatar(photo, letter, d);
            }
            g.DrawImageUnscaled(circle, (int)Math.Round(r.X), (int)Math.Round(r.Y));
            if (!ring) return;
            float w = Math.Max(1.4f, d * 0.022f), room = w * 1.9f;
            using (var light = new LinearGradientBrush(RectangleF.Inflate(r, room + 2f, room + 2f), Mix(Accent1, Color.White, 0.35f), Accent2, 60f))
            using (var pen = new Pen(light, w)) g.DrawEllipse(pen, RectangleF.Inflate(new RectangleF((int)Math.Round(r.X), (int)Math.Round(r.Y), d, d), room, room));
        }

        static Bitmap PaintAvatar(Bitmap photo, string letter, int d)
        {
            if (photo != null) return RoundedArt(photo, d, d, d / 2f);
            var bmp = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                HomeQuality(g);
                using (var fill = new LinearGradientBrush(new RectangleF(-1f, -1f, d + 2f, d + 2f), Mix(Accent1, Color.Black, 0.28f), Mix(Accent2, Color.Black, 0.62f), 60f))
                    g.FillEllipse(fill, 0.5f, 0.5f, d - 1f, d - 1f);
                if (letter.Length > 0)
                    using (var font = new Font("Segoe UI Semibold", d * 0.46f, FontStyle.Regular, GraphicsUnit.Pixel))
                        DrawText(g, letter, font, Color.White, new RectangleF(0f, 0f, d, d * 0.98f), StringAlignment.Center, StringAlignment.Center, true);
                else
                    using (var circle = new GraphicsPath())
                    using (var body = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                    {
                        circle.AddEllipse(0.5f, 0.5f, d - 1f, d - 1f);
                        g.FillEllipse(body, d * 0.36f, d * 0.22f, d * 0.28f, d * 0.28f);
                        g.SetClip(circle);
                        g.FillEllipse(body, d * 0.2f, d * 0.57f, d * 0.6f, d * 0.62f);
                    }
            }
            return bmp;
        }

        // foto e nick no alto do menu e da biblioteca. No menu, x e a borda direita.
        RectangleF DrawProfilePlate(Graphics g, float x, float top, bool toLeft)
        {
            float u = U, d = 62f * u, gap = 16f * u;
            string name = config.Nick.Length > 0 ? config.Nick : "Criar perfil";
            Font font = F("Segoe UI Semibold", 23f * u, FontStyle.Regular);
            float w = TextW(g, name, font) + 6f * u;
            var r = new RectangleF(toLeft ? x - d - gap - w : x + 4f * u, top, d + gap + w, d);
            DrawAvatar(g, config.Avatar, new RectangleF(r.X, r.Y, d, d), true);
            DrawText(g, name, font, TextMain, new RectangleF(r.X + d + gap, r.Y, w + 6f * u, d), StringAlignment.Near, StringAlignment.Center, true);
            if (!toLeft) profilePlateRect = r;
            return r;
        }

        // ================= navegacao =================

        void EnterProfile()
        {
            photos = null; // a pasta pode ter mudado
            photoAt = Math.Max(0, Photos().IndexOf(config.Avatar));
            onNick = config.Nick.Length == 0;
            nickEdit = null;
            keysT = 0f;
            photoScroll = ScrollWanted();
        }

        int ScrollWanted()
        {
            int rows = (Photos().Count + PhotoColumns - 1) / PhotoColumns;
            return Math.Max(0, Math.Min(rows - PhotoRowsSeen, photoAt / PhotoColumns - 1));
        }

        bool StepProfile(float step)
        {
            bool moving = Near(ref keysT, nickEdit != null ? 1f : 0f, step);
            return Near(ref photoScroll, ScrollWanted(), step) || moving;
        }

        KeyHint[] ProfileHints()
        {
            if (nickEdit != null)
                return new KeyHint[] { new KeyHint("Start", "Enter", "Pronto"), new KeyHint("X", "←", "Apagar"), new KeyHint("B", "Esc", "Cancelar") };
            return new KeyHint[] { new KeyHint("A", "Enter", onNick ? "Escrever" : "Usar foto"), new KeyHint("B", "Esc", "Voltar") };
        }

        void ProfileButton(Pad.Btn b)
        {
            if (nickEdit != null) { KeyboardButton(b); return; }
            int count = Photos().Count, before = photoAt;
            bool wasNick = onNick;
            switch (b)
            {
                case Pad.Btn.Left:
                    if (!onNick && photoAt % PhotoColumns == 0) onNick = true;
                    else if (!onNick) photoAt--;
                    break;
                case Pad.Btn.Right:
                    if (onNick) onNick = false;
                    else if (photoAt % PhotoColumns < PhotoColumns - 1 && photoAt + 1 < count) photoAt++;
                    break;
                case Pad.Btn.Up: if (!onNick && photoAt >= PhotoColumns) photoAt -= PhotoColumns; break;
                case Pad.Btn.Down:
                    if (!onNick && photoAt / PhotoColumns < (count - 1) / PhotoColumns) photoAt = Math.Min(count - 1, photoAt + PhotoColumns);
                    break;
                case Pad.Btn.A: if (onNick) StartNick(); else UsePhoto(photoAt); return;
                case Pad.Btn.B: case Pad.Btn.Back: case Pad.Btn.Start: ClosePanel(true); return;
            }
            if (photoAt != before || onNick != wasNick) Sfx("mover");
        }

        void UsePhoto(int index)
        {
            var list = Photos();
            if (index < 0 || index >= list.Count) return;
            photoAt = index;
            onNick = false;
            if (config.Avatar == list[index]) { Sfx("confirmar"); return; }
            config.Avatar = list[index];
            config.Save();
            sceneArtEpoch++; // a foto tambem aparece na biblioteca
            Sfx("favoritar");
            Invalidate();
        }

        // ================= nick =================

        void StartNick()
        {
            nickEdit = config.Nick;
            capitals = nickEdit.Length == 0;
            keyRow = 1; keyCol = 0;
            focusSnap = true;
            Sfx("confirmar");
            Invalidate();
        }

        void EndNick(bool keep)
        {
            if (nickEdit == null) return;
            if (keep)
            {
                config.Nick = nickEdit.Trim();
                config.Save();
                sceneArtEpoch++;
            }
            nickEdit = null;
            onNick = true;
            focusSnap = true;
            Sfx(keep ? "favoritar" : "voltar");
            Invalidate();
        }

        void TypeNick(string text)
        {
            foreach (char ch in text)
            {
                // um emoji ocupa dois lugares: ou entra inteiro, ou nao entra
                if (char.IsControl(ch) || nickEdit.Length >= (char.IsHighSurrogate(ch) ? MaxNick - 1 : MaxNick)) continue;
                if (char.IsLowSurrogate(ch) && (nickEdit.Length == 0 || !char.IsHighSurrogate(nickEdit[nickEdit.Length - 1]))) continue;
                nickEdit += ch;
            }
            capitals = false;
            Sfx("rapido");
            Invalidate();
        }

        void EraseNick()
        {
            if (nickEdit.Length == 0) return;
            int[] parts = System.Globalization.StringInfo.ParseCombiningCharacters(nickEdit);
            nickEdit = nickEdit.Substring(0, parts[parts.Length - 1]);
            if (nickEdit.Length == 0) capitals = true;
            Sfx("rapido");
            Invalidate();
        }

        // teclado de verdade: as letras chegam depois, em OnKeyPress
        bool NickKey(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            switch (e.KeyCode)
            {
                case Keys.Enter: EndNick(true); return true;
                case Keys.Escape: EndNick(false); return true;
                case Keys.Back: case Keys.Delete: EraseNick(); return true;
                case Keys.Left: KeyboardButton(Pad.Btn.Left); return true;
                case Keys.Right: KeyboardButton(Pad.Btn.Right); return true;
                case Keys.Up: KeyboardButton(Pad.Btn.Up); return true;
                case Keys.Down: KeyboardButton(Pad.Btn.Down); return true;
            }
            if (e.Control && !e.Alt && e.KeyCode == Keys.V)
            {
                try { TypeNick(Clipboard.GetText()); } catch { }
                return true;
            }
            e.SuppressKeyPress = false;
            return true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (!NickEditing || !HomeOn || showHelp || exitConfirm) return;
            e.Handled = true;
            if (!char.IsControl(e.KeyChar)) TypeNick(e.KeyChar.ToString());
        }

        void KeyboardButton(Pad.Btn b)
        {
            int row = keyRow, col = keyCol;
            switch (b)
            {
                case Pad.Btn.Left: keyCol = (keyCol + KeyCount(keyRow) - 1) % KeyCount(keyRow); break;
                case Pad.Btn.Right: keyCol = (keyCol + 1) % KeyCount(keyRow); break;
                case Pad.Btn.Up: case Pad.Btn.Down:
                    float x = KeyRect(keyRow, keyCol).X + KeyRect(keyRow, keyCol).Width / 2f;
                    keyRow = (keyRow + (b == Pad.Btn.Up ? KeyRows.Length : 1)) % (KeyRows.Length + 1);
                    keyCol = 0;
                    for (int i = 1; i < KeyCount(keyRow); i++)
                        if (Math.Abs(KeyRect(keyRow, i).X + KeyRect(keyRow, i).Width / 2f - x) < Math.Abs(KeyRect(keyRow, keyCol).X + KeyRect(keyRow, keyCol).Width / 2f - x)) keyCol = i;
                    break;
                case Pad.Btn.A: PressKey(); return;
                case Pad.Btn.X: EraseNick(); return;
                case Pad.Btn.Y: TypeNick(" "); return;
                case Pad.Btn.LB: case Pad.Btn.RB: capitals = !capitals; Sfx("mover"); break;
                case Pad.Btn.Start: EndNick(true); return;
                case Pad.Btn.B: case Pad.Btn.Back: EndNick(false); return;
            }
            if (row != keyRow || col != keyCol) Sfx("mover");
            Invalidate();
        }

        void PressKey()
        {
            if (keyRow < KeyRows.Length) { TypeNick(KeyText(keyRow, keyCol)); return; }
            if (keyCol == 0) { capitals = !capitals; Sfx("mover"); }
            else if (keyCol == 1) TypeNick(" ");
            else if (keyCol == 2) EraseNick();
            else EndNick(true);
            Invalidate();
        }

        static int KeyCount(int row) { return row < KeyRows.Length ? KeyRows[row].Length : WideKeys.Length; }

        string KeyText(int row, int col)
        {
            if (row >= KeyRows.Length) return WideKeys[col];
            string s = KeyRows[row][col].ToString();
            return capitals ? s.ToUpper(new System.Globalization.CultureInfo("pt-BR")) : s;
        }

        // ================= mouse =================

        bool PhotoUnder(Point p, out int index)
        {
            index = -1;
            if (!PhotoArea().Contains(p)) return false;
            for (int i = Photos().Count - 1; i >= 0; i--) if (PhotoRect(i).Contains(p)) { index = i; return true; }
            return false;
        }

        bool KeyUnder(Point p, out int row, out int col)
        {
            col = 0;
            for (row = 0; row <= KeyRows.Length; row++)
                for (col = 0; col < KeyCount(row); col++) if (KeyRect(row, col).Contains(p)) return true;
            return false;
        }

        void ProfileMouseMove(Point p)
        {
            int a, b;
            if (nickEdit != null)
            {
                if (KeyUnder(p, out a, out b) && (a != keyRow || b != keyCol)) { keyRow = a; keyCol = b; Invalidate(); }
            }
            else if (NickRect().Contains(p)) { if (!onNick) { onNick = true; Sfx("mover"); Invalidate(); } }
            else if (PhotoUnder(p, out a) && (onNick || a != photoAt)) { onNick = false; photoAt = a; Sfx("mover"); Invalidate(); }
        }

        void ProfileMouseDown(Point p)
        {
            int a, b;
            if (nickEdit != null)
            {
                if (KeyUnder(p, out a, out b)) { keyRow = a; keyCol = b; PressKey(); }
                return;
            }
            if (NickRect().Contains(p)) { onNick = true; StartNick(); }
            else if (PhotoUnder(p, out a)) UsePhoto(a);
        }

        void ProfileWheel(int dir)
        {
            if (nickEdit == null) ProfileButton(dir < 0 ? Pad.Btn.Up : Pad.Btn.Down);
        }

        // ================= medidas (dentro do painel) =================

        RectangleF PhotoArea()
        {
            float u = U, x = 392f * u;
            return new RectangleF(x, 122f * u, PanelRect().Width - x - PanelPad * u, PanelRect().Height - 122f * u - 40f * u);
        }

        RectangleF PhotoRect(int i)
        {
            RectangleF a = PhotoArea();
            float cellW = a.Width / PhotoColumns, cellH = a.Height / PhotoRowsSeen, d = Math.Min(Math.Min(cellW, cellH) - 26f * U, 168f * U);
            return new RectangleF(a.X + (i % PhotoColumns + 0.5f) * cellW - d / 2f, a.Y + (i / PhotoColumns + 0.5f - photoScroll) * cellH - d / 2f, d, d);
        }

        RectangleF NickRect() { float u = U; return new RectangleF(PanelPad * u, 392f * u, 304f * u, 68f * u); }

        RectangleF KeyRect(int row, int col)
        {
            float u = U, gap = 9f * u;
            RectangleF a = PhotoArea();
            float h = Math.Min(82f * u, (a.Height - gap * KeyRows.Length) / (KeyRows.Length + 1)), y = a.Y + (a.Height - h * (KeyRows.Length + 1) - gap * KeyRows.Length) / 2f + row * (h + gap);
            if (row < KeyRows.Length)
            {
                float w = (a.Width - gap * (KeyRows[row].Length - 1)) / KeyRows[row].Length;
                return new RectangleF(a.X + col * (w + gap), y, w, h);
            }
            float x = a.X, room = a.Width - gap * (WideKeys.Length - 1);
            for (int i = 0; i < col; i++) x += WideSizes[i] * room + gap;
            return new RectangleF(x, y, WideSizes[col] * room, h);
        }

        RectangleF ProfileFocusRect(out float rad)
        {
            rad = 14f * U;
            if (nickEdit != null) return KeyRect(keyRow, keyCol);
            if (onNick) { rad = 18f * U; return NickRect(); }
            // a posicao final da foto, para o realce nao correr atras da rolagem
            float now = photoScroll;
            photoScroll = ScrollWanted();
            RectangleF r = RectangleF.Inflate(PhotoRect(photoAt), 7f * U, 7f * U);
            photoScroll = now;
            rad = r.Width / 2f;
            return r;
        }

        // ================= desenho =================

        void DrawProfile(Graphics g, int w, int h)
        {
            float u = U;
            DrawPanelTitle(g, "Perfil");
            RectangleF nick = NickRect();
            float d = 220f * u;
            string preview = !onNick && nickEdit == null ? Photos()[Math.Min(photoAt, Photos().Count - 1)] : config.Avatar;
            DrawAvatar(g, preview, new RectangleF(nick.X + (nick.Width - d) / 2f, 134f * u, d, d), true);

            bool typing = nickEdit != null;
            FillRound(g, nick, 18f * u, Color.FromArgb(typing ? 26 : 13, 255, 255, 255));
            if (typing) StrokeRound(g, nick, 18f * u, Mix(Accent1, Color.White, 0.2f), 2.2f * u);
            else if (onNick) DrawFocus(g);
            string text = typing ? nickEdit : config.Nick;
            Font font = F("Segoe UI Semibold", 27f * u, FontStyle.Regular);
            float tw = TextW(g, text, font), fit = nick.Width - 36f * u;
            if (tw > fit) { font = F("Segoe UI Semibold", (float)Math.Floor(27f * u * fit / tw), FontStyle.Regular); tw = TextW(g, text, font); }
            DrawText(g, text.Length > 0 || typing ? text : "Escrever nick", font, text.Length > 0 ? Color.White : FooterColor, RectangleF.Inflate(nick, -10f * u, 0f), StringAlignment.Center, StringAlignment.Center, true);
            caretShown = CaretOn;
            if (typing && caretShown)
                using (var caret = new SolidBrush(Accent1)) g.FillRectangle(caret, nick.X + nick.Width / 2f + tw / 2f + 3f * u, nick.Y + 18f * u, 2.6f * u, nick.Height - 36f * u);
            DrawFooterText(g, typing ? (MaxNick - nickEdit.Length) + (MaxNick - nickEdit.Length == 1 ? " letra livre" : " letras livres") : "Fica guardado só neste PC", FooterFont(17f * u), TextSub,
                new RectangleF(nick.X, nick.Bottom + 10f * u, nick.Width, 28f * u), StringAlignment.Center);

            // as fotos saem para a esquerda e o teclado entra pela direita
            RectangleF area = PhotoArea();
            GraphicsState state = g.Save();
            g.SetClip(RectangleF.FromLTRB(area.X - 14f * u, area.Y - 14f * u, w, h));
            if (keysT < 0.5f)
            {
                g.TranslateTransform(-90f * u * keysT, 0f);
                DrawPhotos(g, area, 1f - keysT * 2f);
            }
            else
            {
                g.TranslateTransform(90f * u * (1f - keysT), 0f);
                DrawKeyboard(g, (int)(255 * (keysT * 2f - 1f)));
            }
            g.Restore(state);
        }

        void DrawPhotos(Graphics g, RectangleF area, float seen)
        {
            float u = U;
            if (!onNick && seen > 0.9f) DrawFocus(g);
            var list = Photos();
            for (int i = 0; i < list.Count; i++)
            {
                RectangleF r = PhotoRect(i);
                if (r.Bottom < area.Y - 14f * u || r.Y > area.Bottom + 40f * u) continue;
                bool used = list[i] == config.Avatar;
                DrawAvatar(g, list[i], r, used);
                if (used)
                {
                    float d = 38f * u, x = r.Right - d * 0.92f, y = r.Bottom - d * 0.92f;
                    using (var edge = new SolidBrush(Color.FromArgb(16, 24, 40))) g.FillEllipse(edge, x - 4f * u, y - 4f * u, d + 8f * u, d + 8f * u);
                    using (var fill = new SolidBrush(Accent1)) g.FillEllipse(fill, x, y, d, d);
                    using (var pen = new Pen(Color.FromArgb(10, 14, 36), 3.8f * u))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[] { new PointF(x + d * 0.28f, y + d * 0.52f), new PointF(x + d * 0.44f, y + d * 0.67f), new PointF(x + d * 0.73f, y + d * 0.35f) });
                    }
                }
            }
            if (seen < 1f)
                using (var dim = new SolidBrush(Color.FromArgb((int)(255 * (1f - seen)), 19, 28, 46))) g.FillRectangle(dim, area.X - 120f * u, area.Y - 14f * u, area.Width + 240f * u, area.Height + 28f * u);
        }

        void DrawKeyboard(Graphics g, int alpha)
        {
            float u = U;
            for (int row = 0; row <= KeyRows.Length; row++)
                for (int col = 0; col < KeyCount(row); col++)
                {
                    bool done = row == KeyRows.Length && col == 3, shift = row == KeyRows.Length && col == 0 && capitals;
                    FillRound(g, KeyRect(row, col), 14f * u, done ? A(Mix(Accent1, Color.Black, 0.45f), alpha) : Color.FromArgb(alpha * (shift ? 60 : 18) / 255, 255, 255, 255));
                }
            if (alpha > 200) DrawFocus(g);
            for (int row = 0; row <= KeyRows.Length; row++)
                for (int col = 0; col < KeyCount(row); col++)
                    DrawText(g, KeyText(row, col), F("Segoe UI Semibold", (row < KeyRows.Length ? 27f : 20f) * u, FontStyle.Regular), A(row == keyRow && col == keyCol ? Color.White : FooterColor, alpha),
                        KeyRect(row, col), StringAlignment.Center, StringAlignment.Center, true);
        }
    }
}
