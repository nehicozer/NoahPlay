// ============================================================
//  NOAH PLAY - botoes de dica do rodape (controle e teclado)
//  Com controle ligado aparecem os botoes dele, nas cores de
//  sempre; sem controle, as teclas. Cada botao e desenhado grande
//  uma vez e reduzido, para o contorno sair liso em qualquer tela.
//  O encaixe e o metal seguem a cor da skin; A, B, X e Y nao mudam.
// ============================================================
using System;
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

        // ================= fileiras =================

        bool ShowsPad(KeyHint hint) { return hint.Pad != null && pad.Connected; }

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
            DrawFooterText(g, hint.Label, font, FooterColor, new RectangleF(x, cy - 15f * u, lw + 8f * u, 30f * u), StringAlignment.Near);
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
            if (onPad && b == "Dpad") return;
            bool face = onPad && IsFace(b);
            Color ink = face && b == "Y" ? Color.FromArgb(58, 40, 0) : Color.White;
            // letra no meio da tampa (que fica acima da lateral), com um sulco por baixo
            Font font = FooterFont((face ? 19f : 14.5f) * u);
            var r = new RectangleF(left, top, w, h - ButtonDepth * u);
            DrawFooterText(g, b, font, face && b == "Y" ? Color.FromArgb(120, 255, 240, 190) : Color.FromArgb(150, 0, 0, 0),
                new RectangleF(r.X, r.Y + 1.1f * u, r.Width, r.Height), StringAlignment.Center);
            DrawFooterText(g, b, font, ink, r, StringAlignment.Center);
        }

        readonly Dictionary<string, Bitmap> buttonShapes = new Dictionary<string, Bitmap>();

        Bitmap ButtonShape(string b, bool onPad, int w, int h, int room)
        {
            string key = (onPad ? b : "tecla") + "|" + w + "x" + h + "|" + Accent1.ToArgb();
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
        static void PaintBody(Graphics g, RectangleF r, Func<RectangleF, float, GraphicsPath> shape, float u, Color cap, int shine)
        {
            for (int k = 5; k >= 1; k--)
                using (var p = shape(RectangleF.Inflate(new RectangleF(r.X, r.Y + 2f * u, r.Width, r.Height), k * 0.7f * u, k * 0.7f * u), -k * 0.7f * u))
                using (var soft = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillPath(soft, p);
            using (var p = shape(r, 0f)) FillShape(g, p, Mix(Accent1, Color.White, 0.3f), Mix(Accent1, Color.Black, 0.55f));
            using (var p = Inside(r, shape, 1.4f * u, 0f)) FillShape(g, p, Color.FromArgb(4, 6, 12), Color.FromArgb(20, 26, 40));
            using (var p = Inside(r, shape, 2.3f * u, 0f)) FillShape(g, p, Mix(cap, Color.Black, 0.35f), Mix(cap, Color.Black, 0.68f));

            float raise = ButtonDepth * u;
            using (var p = Inside(r, shape, 2.3f * u, raise)) FillShape(g, p, Mix(cap, Color.White, 0.72f), Mix(cap, Color.Black, 0.12f));
            using (var p = Inside(r, shape, 3.3f * u, raise))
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
                        glow.CenterColor = Color.FromArgb(shine, 255, 255, 255);
                        glow.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                        g.FillPath(glow, light);
                    }
                }
                g.Restore(state);
            }
        }

        static GraphicsPath Inside(RectangleF r, Func<RectangleF, float, GraphicsPath> shape, float inset, float raise)
        {
            return shape(new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f - raise), inset);
        }

        static void PaintButton(Graphics g, string b, bool onPad, RectangleF r, float u)
        {
            // metal escuro com um toque da skin
            Color metal = Mix(Color.FromArgb(50, 57, 76), Accent1, 0.16f);
            if (!onPad)
            {
                PaintBody(g, r, delegate(RectangleF q, float inset) { return Round(q, Math.Max(2f * u, 9.5f * u - inset)); }, u, metal, 72);
                return;
            }
            if (IsFace(b))
            {
                Color c = b == "A" ? Color.FromArgb(33, 128, 54) : b == "B" ? Color.FromArgb(206, 48, 52)
                    : b == "X" ? Color.FromArgb(36, 108, 212) : Color.FromArgb(246, 188, 40);
                PaintBody(g, r, delegate(RectangleF q, float inset) { var p = new GraphicsPath(); p.AddEllipse(q); return p; }, u, c, 105);
                return;
            }
            if (b == "Dpad")
            {
                PaintBody(g, r, delegate(RectangleF q, float inset) { return CrossPath(q, 15f * u - inset * 2f, Math.Max(1.2f * u, 4f * u - inset * 0.8f)); }, u, metal, 72);
                float cy = r.Y + (r.Height - ButtonDepth * u) / 2f, near = 5f * u, far = 10f * u, half = 3.2f * u;
                using (var ink = new SolidBrush(Color.White))
                {
                    g.FillPolygon(ink, new PointF[] { new PointF(r.X + near, cy), new PointF(r.X + far, cy - half), new PointF(r.X + far, cy + half) });
                    g.FillPolygon(ink, new PointF[] { new PointF(r.Right - near, cy), new PointF(r.Right - far, cy - half), new PointF(r.Right - far, cy + half) });
                }
                return;
            }
            // LB e RB com o canto de fora arredondado, como no controle; os outros em pilula
            float left = b == "RB" ? 8f * u : 15f * u, right = b == "LB" ? 8f * u : 15f * u;
            float low = b == "LB" || b == "RB" ? 8f * u : 15f * u;
            PaintBody(g, r, delegate(RectangleF q, float inset)
            {
                return CornersPath(q, Math.Max(2f * u, left - inset), Math.Max(2f * u, right - inset), Math.Max(2f * u, low - inset));
            }, u, metal, 72);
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
