// ============================================================
//  NOAH PLAY - botoes de dica do rodape (controle e teclado)
//  Com controle ligado aparecem os botoes dele, nas cores de
//  sempre; sem controle, as teclas. Cada botao e desenhado grande
//  uma vez e reduzido, para o contorno sair liso em qualquer tela.
//  O botao e escuro e a cor fica so na letra, como um neon fino:
//  A, B, X e Y nas cores de sempre, o resto na cor da skin.
// ============================================================
using System;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NoahPlay
{
    public partial class MainForm
    {
        // O que um botao faz. Sem botao no controle (null), a tecla aparece sempre.
        class KeyHint
        {
            public readonly string Pad, Keys, Label;
            public KeyHint(string pad, string keys, string label) { Pad = pad; Keys = keys; Label = label; }
        }

        // Letra pequena, fina e acinzentada fica embacada, ainda mais na TV. Aqui ela e maior,
        // mais grossa, quase branca e encaixada nos pontos da tela.
        const float FooterSize = 16f, ButtonSize = 35f, ButtonDepth = 3.4f, ButtonGap = 6f, HintGap = 26f;
        static readonly Color FooterColor = Color.FromArgb(232, 238, 252);

        Font FooterFont(float px) { return F("Segoe UI Semibold", px, FontStyle.Regular); }

        static float FooterTextW(Graphics g, string text, Font font)
        {
            var before = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float w = TextW(g, text, font);
            g.TextRenderingHint = before;
            return w;
        }

        static void DrawFooterText(Graphics g, string text, Font font, Color color, RectangleF r, StringAlignment align)
        {
            var before = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            DrawText(g, text, font, color, r, align, StringAlignment.Center, true);
            g.TextRenderingHint = before;
        }

        // ================= medidas do desenho das letras =================

        static readonly Dictionary<string, RectangleF> inkBoxes = new Dictionary<string, RectangleF>();

        // caixa do desenho de um texto, em partes do tamanho da fonte
        static RectangleF InkBox(string text, Font font)
        {
            string key = font.Name + "|" + (int)font.Style + "|" + text;
            RectangleF box;
            if (inkBoxes.TryGetValue(key, out box)) return box;
            using (var path = new GraphicsPath())
            {
                path.AddString(text, font.FontFamily, (int)font.Style, 200f, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF b = path.GetBounds();
                box = new RectangleF(b.X / 200f, b.Y / 200f, b.Width / 200f, b.Height / 200f);
            }
            inkBoxes[key] = box;
            return box;
        }

        // folga entre o ponto de escrita e o comeco da primeira letra
        static float InkLeft(string text, Font font)
        {
            return text.Length == 0 ? 0f : InkBox(text.Substring(0, 1), font).X * font.Size;
        }

        // quanto descer o texto para o meio das maiusculas cair no meio da area
        static float CapsShift(Font font)
        {
            RectangleF h = InkBox("H", font);
            return font.GetHeight(96f) / 2f - (h.Y + h.Height / 2f) * font.Size;
        }

        // ================= fileiras =================

        // As dicas seguem o ultimo aparelho usado: controle ou teclado.
        bool keyboardLast;

        bool PadHints { get { return pad.Connected && !keyboardLast; } }

        void UsedKeyboard(bool keyboard)
        {
            if (keyboardLast == keyboard) return;
            keyboardLast = keyboard;
            Invalidate();
            if (assist != null) assist.Wake();
        }

        // Ctrl, Shift, Alt e Windows sozinhas nao contam
        static bool RealKey(Keys k)
        {
            k &= Keys.KeyCode;
            return k != Keys.ControlKey && k != Keys.ShiftKey && k != Keys.Menu && k != Keys.LWin && k != Keys.RWin;
        }

        bool ShowsPad(KeyHint hint) { return hint.Pad != null && PadHints; }

        string[] HintButtons(KeyHint hint) { return (ShowsPad(hint) ? hint.Pad : hint.Keys).Split(' '); }

        float KeyHintWidth(Graphics g, KeyHint hint, float u)
        {
            float w = 4f * u + FooterTextW(g, hint.Label, FooterFont(FooterSize * u));
            foreach (string b in HintButtons(hint)) w += ButtonWidth(g, b, ShowsPad(hint), u) + ButtonGap * u;
            return w;
        }

        // os botoes e o que eles fazem; devolve onde comeca a proxima dica
        float DrawKeyHint(Graphics g, KeyHint hint, float x, float cy, float u)
        {
            foreach (string b in HintButtons(hint))
            {
                float w = ButtonWidth(g, b, ShowsPad(hint), u);
                DrawButton(g, b, ShowsPad(hint), x, cy, w, u);
                x += w + ButtonGap * u;
            }
            x += 4f * u;
            Font font = FooterFont(FooterSize * u);
            float lw = FooterTextW(g, hint.Label, font);
            // na mesma altura da letra do botao, que fica no meio da tampa
            float dy = CapsShift(font) - ButtonDepth * u / 2f;
            DrawFooterText(g, hint.Label, font, FooterColor, new RectangleF(x, cy - 15f * u + dy, lw + 8f * u, 30f * u), StringAlignment.Near);
            return x + lw + HintGap * u;
        }

        // fileira no meio da area; em telas estreitas diminui para caber inteira
        void DrawKeyHints(Graphics g, KeyHint[] hints, RectangleF area, float u)
        {
            float total = -HintGap * u;
            foreach (KeyHint hint in hints) total += KeyHintWidth(g, hint, u) + HintGap * u;
            if (total > area.Width) { u *= area.Width / total; total = area.Width; }
            float x = area.X + (area.Width - total) / 2f;
            foreach (KeyHint hint in hints) x = DrawKeyHint(g, hint, x, area.Y + area.Height / 2f, u);
        }

        // ================= um botao =================

        static bool IsFace(string b) { return b == "A" || b == "B" || b == "X" || b == "Y"; }

        float ButtonWidth(Graphics g, string b, bool onPad, float u)
        {
            if (onPad && (IsFace(b) || b == "Dpad")) return ButtonSize * u;
            float w = FooterTextW(g, b, FooterFont(14.5f * u)) + (onPad ? 28f : 24f) * u;
            return Math.Max(ButtonSize * u, w);
        }

        void DrawButton(Graphics g, string b, bool onPad, float x, float cy, float width, float u)
        {
            int w = (int)Math.Round(width), h = (int)Math.Round(ButtonSize * u), room = (int)Math.Ceiling(6f * u);
            int left = (int)Math.Round(x), top = (int)Math.Round(cy - h / 2f);
            g.DrawImageUnscaled(ButtonShape(b, onPad, w, h, room), left - room, top - room);
        }

        readonly Dictionary<string, Bitmap> buttonShapes = new Dictionary<string, Bitmap>();

        Bitmap ButtonShape(string b, bool onPad, int w, int h, int room)
        {
            string key = (onPad ? "" : "tecla ") + b + "|" + w + "x" + h + "|" + Accent1.ToArgb();
            Bitmap ready;
            if (buttonShapes.TryGetValue(key, out ready)) return ready;
            if (buttonShapes.Count > 120)
            {
                foreach (Bitmap old in buttonShapes.Values) old.Dispose();
                buttonShapes.Clear();
            }
            const int Big = 4;
            int fullW = w + room * 2, fullH = h + room * 2;
            ready = new Bitmap(fullW, fullH, PixelFormat.Format32bppPArgb);
            using (var large = new Bitmap(fullW * Big, fullH * Big, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(large))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    PaintButton(g, b, onPad, new RectangleF(room * Big, room * Big, w * Big, h * Big), h * Big / ButtonSize);
                }
                ShrinkInto(large, ready, Big);
            }
            buttonShapes[key] = ready;
            return ready;
        }

        // media de cada bloco de pontos: a reducao mais lisa possivel
        static void ShrinkInto(Bitmap large, Bitmap small, int times)
        {
            var from = large.LockBits(new Rectangle(0, 0, large.Width, large.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            var src = new byte[from.Stride * large.Height];
            System.Runtime.InteropServices.Marshal.Copy(from.Scan0, src, 0, src.Length);
            large.UnlockBits(from);
            var to = small.LockBits(new Rectangle(0, 0, small.Width, small.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var dst = new byte[to.Stride * small.Height];
            for (int y = 0; y < small.Height; y++)
                for (int x = 0; x < small.Width; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int sum = 0;
                        for (int j = 0; j < times; j++)
                            for (int i = 0; i < times; i++) sum += src[(y * times + j) * from.Stride + (x * times + i) * 4 + c];
                        dst[y * to.Stride + x * 4 + c] = (byte)((sum + times * times / 2) / (times * times));
                    }
            System.Runtime.InteropServices.Marshal.Copy(dst, 0, to.Scan0, dst.Length);
            small.UnlockBits(to);
        }

        static void FillShape(Graphics g, GraphicsPath path, Color top, Color bottom)
        {
            RectangleF b = path.GetBounds();
            using (var brush = new LinearGradientBrush(RectangleF.Inflate(b, 1f, 1f), top, bottom, 90f)) g.FillPath(brush, path);
        }

        // De baixo para cima: sombra, encaixe na cor da skin, vao escuro, lateral do botao e tampa.
        // shape recebe o retangulo e quanto ele encolheu, para os cantos continuarem paralelos.
        static void PaintBody(Graphics g, RectangleF r, Func<RectangleF, float, GraphicsPath> shape, float u, Color cap)
        {
            for (int k = 5; k >= 1; k--)
                using (var p = shape(RectangleF.Inflate(new RectangleF(r.X, r.Y + 2f * u, r.Width, r.Height), k * 0.7f * u, k * 0.7f * u), -k * 0.7f * u))
                using (var soft = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillPath(soft, p);
            using (var p = shape(r, 0f)) FillShape(g, p, Mix(Accent1, Color.White, 0.3f), Mix(Accent1, Color.Black, 0.55f));
            using (var p = shape(Inside(r, 1.4f * u, 0f), 1.4f * u)) FillShape(g, p, Color.FromArgb(4, 6, 12), Color.FromArgb(20, 26, 40));
            using (var p = shape(Inside(r, 2.3f * u, 0f), 2.3f * u)) FillShape(g, p, Mix(cap, Color.Black, 0.35f), Mix(cap, Color.Black, 0.68f));

            float raise = ButtonDepth * u;
            using (var p = shape(Inside(r, 2.3f * u, raise), 2.3f * u)) FillShape(g, p, Mix(cap, Color.White, 0.5f), Mix(cap, Color.Black, 0.12f));
            using (var p = shape(Inside(r, 3.3f * u, raise), 3.3f * u))
            {
                FillShape(g, p, Mix(cap, Color.White, 0.1f), Mix(cap, Color.Black, 0.3f));
                // tampa abaulada: luz de cima, um pouco a esquerda
                RectangleF b = p.GetBounds();
                GraphicsState state = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                using (var light = new GraphicsPath())
                {
                    light.AddEllipse(b.X - b.Width * 0.12f, b.Y - b.Height * 0.55f, b.Width * 1.05f, b.Height * 1.25f);
                    using (var glow = new PathGradientBrush(light))
                    {
                        glow.CenterPoint = new PointF(b.X + b.Width * 0.38f, b.Y + b.Height * 0.08f);
                        glow.CenterColor = Color.FromArgb(58, 255, 255, 255);
                        glow.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                        g.FillPath(glow, light);
                    }
                }
                g.Restore(state);
            }
        }

        static RectangleF Inside(RectangleF r, float inset, float raise)
        {
            return new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f - raise);
        }

        static void PaintButton(Graphics g, string b, bool onPad, RectangleF r, float u)
        {
            // tampa escura e neutra, com um toque da skin, para o neon aparecer
            Color cap = Mix(Color.FromArgb(34, 38, 50), Accent1, 0.08f);
            var top = Inside(r, 3.3f * u, ButtonDepth * u);
            if (!onPad)
            {
                PaintBody(g, r, delegate(RectangleF q, float inset) { return Round(q, Math.Max(2f * u, 9.5f * u - inset)); }, u, cap);
                PaintNeonText(g, b, top, u, Accent1);
                return;
            }
            if (IsFace(b))
            {
                PaintBody(g, r, delegate(RectangleF q, float inset) { var p = new GraphicsPath(); p.AddEllipse(q); return p; }, u, cap);
                Color neon = b == "A" ? Color.FromArgb(48, 240, 110) : b == "B" ? Color.FromArgb(255, 52, 66)
                    : b == "X" ? Color.FromArgb(46, 146, 255) : Color.FromArgb(255, 196, 40);
                using (var letter = FaceLetter(b, top.X + top.Width / 2f, top.Y + top.Height / 2f, 13.4f * u)) PaintNeonTube(g, letter, top, u, neon);
                return;
            }
            if (b == "Dpad")
            {
                PaintBody(g, r, delegate(RectangleF q, float inset) { return CrossPath(q, 15f * u - inset * 2f, Math.Max(1.2f * u, 4f * u - inset * 0.8f)); }, u, cap);
                float cy = top.Y + top.Height / 2f, near = 2.8f * u, far = 6.2f * u, half = 3f * u;
                using (var arrows = new GraphicsPath())
                {
                    arrows.AddLines(new PointF[] { new PointF(top.X + far, cy - half), new PointF(top.X + near, cy), new PointF(top.X + far, cy + half) });
                    arrows.StartFigure();
                    arrows.AddLines(new PointF[] { new PointF(top.Right - far, cy - half), new PointF(top.Right - near, cy), new PointF(top.Right - far, cy + half) });
                    PaintNeonTube(g, arrows, RectangleF.Empty, u, Accent1);
                }
                return;
            }
            // LB e RB com o canto de fora arredondado, como no controle; os outros em pilula
            float left = b == "RB" ? 8f * u : 15f * u, right = b == "LB" ? 8f * u : 15f * u;
            float low = b == "LB" || b == "RB" ? 8f * u : 15f * u;
            PaintBody(g, r, delegate(RectangleF q, float inset)
            {
                return CornersPath(q, Math.Max(2f * u, left - inset), Math.Max(2f * u, right - inset), Math.Max(2f * u, low - inset));
            }, u, cap);
            PaintNeonText(g, b, top, u, Accent1);
        }

        // ================= neon =================

        // luz que o neon espalha na tampa
        static void PaintSpill(Graphics g, RectangleF area, Color neon)
        {
            if (area.Width <= 0f) return;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(area);
                using (var light = new PathGradientBrush(path))
                {
                    light.CenterColor = A(neon, 62);
                    light.SurroundColors = new Color[] { A(neon, 0) };
                    g.FillPath(light, path);
                }
            }
        }

        static void StrokeNeon(Graphics g, GraphicsPath path, Color c, float width)
        {
            using (var pen = new Pen(c, width))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawPath(pen, path);
            }
        }

        // tubo fino: brilho em volta, vidro colorido e um fio quase branco no meio
        static void PaintNeonTube(Graphics g, GraphicsPath path, RectangleF spill, float u, Color neon)
        {
            PaintSpill(g, spill, neon);
            for (int k = 5; k >= 1; k--) StrokeNeon(g, path, A(neon, 24), (2.2f + k * 1.15f) * u);
            StrokeNeon(g, path, neon, 2.2f * u);
            StrokeNeon(g, path, Mix(neon, Color.White, 0.78f), 0.85f * u);
        }

        // palavras (LB, Start, Enter...): a letra acesa, com o mesmo brilho em volta
        static void PaintNeonText(Graphics g, string text, RectangleF top, float u, Color neon)
        {
            float cx = top.X + top.Width / 2f, cy = top.Y + top.Height / 2f;
            if (text == "←" || text == "→")
            {
                float side = text == "→" ? 1f : -1f, half = 5.4f * u, head = 4.2f * u;
                using (var arrow = new GraphicsPath())
                {
                    arrow.AddLine(cx - half * side, cy, cx + half * side, cy);
                    arrow.StartFigure();
                    arrow.AddLines(new PointF[] { new PointF(cx + (half - head) * side, cy - head), new PointF(cx + half * side, cy), new PointF(cx + (half - head) * side, cy + head) });
                    PaintNeonTube(g, arrow, top, u, neon);
                }
                return;
            }
            using (var word = new GraphicsPath())
            using (var tall = new GraphicsPath())
            using (var font = new Font("Segoe UI Semibold", 14.5f * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var move = new Matrix())
            {
                word.AddString(text, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
                // a altura vem da letra H: palavras com e sem "g" ficam na mesma linha
                tall.AddString("H", font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF b = word.GetBounds(), h = tall.GetBounds();
                move.Translate(cx - b.X - b.Width / 2f, cy - h.Y - h.Height / 2f);
                word.Transform(move);
                PaintSpill(g, top, neon);
                for (int k = 4; k >= 1; k--) StrokeNeon(g, word, A(neon, 26), k * 1.3f * u);
                using (var ink = new SolidBrush(Mix(neon, Color.White, 0.72f))) g.FillPath(ink, word);
            }
        }

        // A, B, X e Y em linha unica, como um tubo dobrado
        static GraphicsPath FaceLetter(string b, float cx, float cy, float h)
        {
            var p = new GraphicsPath();
            float w = h * (b == "B" ? 0.66f : 0.86f), x = cx - w / 2f, y = cy - h / 2f;
            if (b == "A")
            {
                p.AddLines(new PointF[] { new PointF(x, y + h), new PointF(cx, y), new PointF(x + w, y + h) });
                p.StartFigure();
                p.AddLine(x + w * 0.18f, y + h * 0.66f, x + w * 0.82f, y + h * 0.66f);
            }
            else if (b == "X")
            {
                p.AddLine(x, y, x + w, y + h);
                p.StartFigure();
                p.AddLine(x + w, y, x, y + h);
            }
            else if (b == "Y")
            {
                p.AddLines(new PointF[] { new PointF(x, y), new PointF(cx, y + h * 0.52f), new PointF(x + w, y) });
                p.StartFigure();
                p.AddLine(cx, y + h * 0.52f, cx, y + h);
            }
            else
            {
                float mid = h * 0.47f, small = mid, big = h - mid;
                p.AddLine(x, y + mid, x, y);
                p.AddArc(x + w * 0.92f - small, y, small, small, 270, 180);
                p.AddLine(x + w * 0.5f, y + mid, x, y + mid);
                p.StartFigure();
                p.AddLine(x + w * 0.5f, y + mid, x + w * 0.5f, y + mid);
                p.AddArc(x + w - big, y + mid, big, big, 270, 180);
                p.AddLine(x, y + h, x, y + mid);
            }
            return p;
        }

        static GraphicsPath CornersPath(RectangleF r, float topLeft, float topRight, float bottom)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, topLeft * 2f, topLeft * 2f, 180, 90);
            p.AddArc(r.Right - topRight * 2f, r.Y, topRight * 2f, topRight * 2f, 270, 90);
            p.AddArc(r.Right - bottom * 2f, r.Bottom - bottom * 2f, bottom * 2f, bottom * 2f, 0, 90);
            p.AddArc(r.X, r.Bottom - bottom * 2f, bottom * 2f, bottom * 2f, 90, 90);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath CrossPath(RectangleF r, float arm, float rad)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, a = arm / 2f, d = rad * 2f;
            var p = new GraphicsPath();
            p.AddArc(cx - a, r.Y, d, d, 180, 90);
            p.AddArc(cx + a - d, r.Y, d, d, 270, 90);
            p.AddLine(cx + a, cy - a, cx + a, cy - a);
            p.AddArc(r.Right - d, cy - a, d, d, 270, 90);
            p.AddArc(r.Right - d, cy + a - d, d, d, 0, 90);
            p.AddLine(cx + a, cy + a, cx + a, cy + a);
            p.AddArc(cx + a - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(cx - a, r.Bottom - d, d, d, 90, 90);
            p.AddLine(cx - a, cy + a, cx - a, cy + a);
            p.AddArc(r.X, cy + a - d, d, d, 90, 90);
            p.AddArc(r.X, cy - a, d, d, 180, 90);
            p.AddLine(cx - a, cy - a, cx - a, cy - a);
            p.CloseFigure();
            return p;
        }
    }
}
