// ============================================================
//  NOAH PLAY - botoes de dica do rodape (controle e teclado)
//  Com controle ligado aparecem os botoes dele, nas cores de
//  sempre; sem controle, as teclas. Cada botao e desenhado grande
//  uma vez e reduzido, para o contorno sair liso em qualquer tela.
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
        const float FooterSize = 16f, ButtonSize = 32f, ButtonGap = 5f, HintGap = 26f;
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
            float w = FooterTextW(g, b, FooterFont(14.5f * u)) + (onPad ? 26f : 20f) * u;
            return Math.Max(ButtonSize * u, w);
        }

        void DrawButton(Graphics g, string b, bool onPad, float x, float cy, float width, float u)
        {
            int w = (int)Math.Round(width), h = (int)Math.Round(ButtonSize * u), room = (int)Math.Ceiling(3f * u);
            int left = (int)Math.Round(x), top = (int)Math.Round(cy - h / 2f);
            g.DrawImageUnscaled(ButtonShape(b, onPad, w, h, room), left - room, top - room);
            if (onPad && b == "Dpad") return;
            bool face = onPad && IsFace(b);
            Color ink = face && b == "Y" ? Color.FromArgb(58, 40, 0) : Color.White;
            // a tecla tem a frente embaixo: a letra fica no meio da parte de cima
            var r = new RectangleF(left, top, w, onPad ? h : h - 3f * u);
            DrawFooterText(g, b, FooterFont((face ? 19f : 14.5f) * u), ink, r, StringAlignment.Center);
        }

        readonly Dictionary<string, Bitmap> buttonShapes = new Dictionary<string, Bitmap>();

        Bitmap ButtonShape(string b, bool onPad, int w, int h, int room)
        {
            string key = (onPad ? b : "tecla") + "|" + w + "x" + h;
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

        // contorno por dentro: uma forma cheia clara com outra um pouco menor por cima
        static void PaintBody(Graphics g, RectangleF r, Func<RectangleF, float, GraphicsPath> shape, float u,
            Color rimTop, Color rimBottom, Color top, Color bottom)
        {
            using (var p = shape(new RectangleF(r.X, r.Y + 1.8f * u, r.Width, r.Height), 0f))
            using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillPath(b, p);
            using (var p = shape(r, 0f)) FillShape(g, p, rimTop, rimBottom);
            using (var p = shape(RectangleF.Inflate(r, -1.5f * u, -1.5f * u), 1.5f * u)) FillShape(g, p, top, bottom);
        }

        static void PaintButton(Graphics g, string b, bool onPad, RectangleF r, float u)
        {
            Color steelTop = Color.FromArgb(70, 82, 110), steelBottom = Color.FromArgb(34, 42, 62);
            Color rimTop = Color.FromArgb(190, 204, 232), rimBottom = Color.FromArgb(84, 98, 130);

            if (!onPad)
            {
                // tecla: frente escura embaixo e tampa clara por cima
                PaintBody(g, r, delegate(RectangleF q, float inset) { return Round(q, 8f * u - inset); }, u,
                    rimTop, Color.FromArgb(70, 82, 110), Color.FromArgb(24, 30, 46), Color.FromArgb(18, 23, 36));
                using (var cap = Round(new RectangleF(r.X + 1.5f * u, r.Y + 1.5f * u, r.Width - 3f * u, r.Height - 6f * u), 6.5f * u))
                    FillShape(g, cap, steelTop, Color.FromArgb(44, 53, 77));
                return;
            }
            if (IsFace(b))
            {
                Color c = b == "A" ? Color.FromArgb(33, 128, 54) : b == "B" ? Color.FromArgb(206, 48, 52)
                    : b == "X" ? Color.FromArgb(36, 108, 212) : Color.FromArgb(246, 188, 40);
                PaintBody(g, r, delegate(RectangleF q, float inset) { return Round(q, q.Width / 2f); }, u,
                    Mix(c, Color.White, 0.62f), Mix(c, Color.White, 0.12f), Mix(c, Color.White, 0.14f), Mix(c, Color.Black, 0.2f));
                // reflexo de luz na metade de cima
                using (var shine = new GraphicsPath())
                {
                    shine.AddEllipse(r.X + r.Width * 0.2f, r.Y + r.Height * 0.09f, r.Width * 0.6f, r.Height * 0.36f);
                    FillShape(g, shine, Color.FromArgb(95, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                }
                return;
            }
            if (b == "Dpad")
            {
                PaintBody(g, r, delegate(RectangleF q, float inset) { return CrossPath(q, 11f * u - inset * 2f, 2.5f * u); }, u, rimTop, rimBottom, steelTop, steelBottom);
                float cy = r.Y + r.Height / 2f;
                using (var ink = new SolidBrush(Color.White))
                {
                    g.FillPolygon(ink, new PointF[] { new PointF(r.X + 3.6f * u, cy), new PointF(r.X + 9f * u, cy - 3.6f * u), new PointF(r.X + 9f * u, cy + 3.6f * u) });
                    g.FillPolygon(ink, new PointF[] { new PointF(r.Right - 3.6f * u, cy), new PointF(r.Right - 9f * u, cy - 3.6f * u), new PointF(r.Right - 9f * u, cy + 3.6f * u) });
                }
                return;
            }
            // LB e RB com o canto de fora arredondado, como no controle; os outros em pilula
            float left = b == "RB" ? 7f * u : 15f * u, right = b == "LB" ? 7f * u : 15f * u;
            float low = b == "LB" || b == "RB" ? 7f * u : 15f * u;
            PaintBody(g, r, delegate(RectangleF q, float inset) { return CornersPath(q, left - inset, right - inset, low - inset); }, u, rimTop, rimBottom, steelTop, steelBottom);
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
