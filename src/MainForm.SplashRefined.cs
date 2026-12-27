using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        // Duas laminas independentes, sem voltas ou cruzamentos na curva central.
        static GraphicsPath PremiumMark(RectangleF r)
        {
            GraphicsPath p = new GraphicsPath(FillMode.Winding);
            p.StartFigure();
            p.AddLine(25f, 620f, 320f, 45f);
            p.AddLine(320f, 45f, 535f, 300f);
            p.AddBezier(535f, 300f, 491f, 271f, 450f, 267f, 417f, 295f);
            p.AddBezier(417f, 295f, 388f, 320f, 377f, 371f, 354f, 404f);
            p.AddLine(354f, 404f, 311f, 492f);
            p.AddLine(311f, 492f, 25f, 620f);
            p.CloseFigure();
            p.StartFigure();
            p.AddBezier(440f, 390f, 493f, 425f, 550f, 396f, 589f, 335f);
            p.AddLine(589f, 335f, 655f, 231f);
            p.AddLine(655f, 231f, 975f, 25f);
            p.AddLine(975f, 25f, 680f, 600f);
            p.AddLine(680f, 600f, 440f, 390f);
            p.CloseFigure();
            using (Matrix m = new Matrix(r.Width / 1000f, 0f, 0f, r.Height / 640f, r.X, r.Y)) p.Transform(m);
            return p;
        }

        void DrawPremiumMark(Graphics g, RectangleF r, float k)
        {
            using (GraphicsPath p = PremiumMark(r))
            {
                for (int i = 9; i >= 1; i--)
                {
                    using (GraphicsPath cast = (GraphicsPath)p.Clone())
                    using (Matrix shift = new Matrix())
                    using (SolidBrush shade = new SolidBrush(Color.FromArgb(3 + (10 - i) * 2, 0, 5, 13)))
                    {
                        shift.Translate((8f + i * 1.7f) * k, (10f + i * 2.0f) * k);
                        cast.Transform(shift);
                        g.FillPath(shade, cast);
                    }
                }
                for (int i = 7; i >= 1; i--)
                {
                    using (GraphicsPath depth = (GraphicsPath)p.Clone())
                    using (Matrix shift = new Matrix())
                    using (SolidBrush side = new SolidBrush(Color.FromArgb(240, 7 + i, 26 + i * 2, 36 + i * 2)))
                    {
                        shift.Translate(i * 0.8f * k, i * 1.35f * k);
                        depth.Transform(shift);
                        g.FillPath(side, depth);
                    }
                }
                using (Pen halo = new Pen(Color.FromArgb(22, 42, 195, 224), Math.Max(2f, 16f * k)))
                using (Pen glow = new Pen(Color.FromArgb(48, 55, 206, 231), Math.Max(2f, 7f * k)))
                {
                    halo.LineJoin = glow.LineJoin = LineJoin.Round;
                    g.DrawPath(halo, p);
                    g.DrawPath(glow, p);
                }
                using (SolidBrush baseFill = new SolidBrush(Color.FromArgb(12, 21, 34))) g.FillPath(baseFill, p);
                GraphicsState state = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                var games = splashArt.Count > 0 ? splashArt : allGames;
                if (games != null && games.Count > 0) DrawTileGrid(g, r, k, null, games, 12f, 5f, time);
                else DrawEmptyWInterior(g, r, k);
                using (SolidBrush tint = new SolidBrush(Color.FromArgb(23, 1, 12, 23))) g.FillPath(tint, p);
                g.Restore(state);
                using (Pen shadow = new Pen(Color.FromArgb(245, 4, 16, 26), Math.Max(2f, 12f * k)))
                using (Pen metal = new Pen(Color.FromArgb(250, 26, 70, 86), Math.Max(2f, 7f * k)))
                using (Pen cyan = new Pen(Color.FromArgb(245, 76, 221, 236), Math.Max(1f, 3f * k)))
                using (Pen highlight = new Pen(Color.FromArgb(200, 205, 251, 255), Math.Max(0.8f, 1f * k)))
                {
                    shadow.LineJoin = metal.LineJoin = cyan.LineJoin = highlight.LineJoin = LineJoin.Round;
                    g.DrawPath(shadow, p);
                    g.DrawPath(metal, p);
                    g.DrawPath(cyan, p);
                    g.DrawPath(highlight, p);
                }
            }
        }

        void DrawSplashRefined(Graphics g)
        {
            DrawBackground(g);
            float k = SceneScale();
            float cx = W / 2f, cy = H / 2f;
            float mk = k * 0.68f;
            RectangleF mark = new RectangleF(cx - 495f * mk, cy - 250f * k, 990f * mk, 634f * mk);
            DrawPremiumMark(g, mark, mk);
            string status = SplashStatusText();
            bool busy = scanning || artLoading;
            Font sf = F("Segoe UI", Math.Max(9f, 14f * k), FontStyle.Regular);
            float sw = TextW(g, status, sf);
            float dot = Math.Max(3f, 4f * k), gap = 12f * k;
            float x = cx - (sw + 2f * dot + gap) / 2f;
            float sy = cy + 235f * k;
            float pulse = 0.65f + 0.35f * (float)Math.Sin(time * 5.5f);
            using (SolidBrush brush = new SolidBrush(A(Accent1, busy ? (int)(165 + 90f * pulse) : 230)))
                g.FillEllipse(brush, x, sy + 9f * k - dot, dot * 2f, dot * 2f);
            DrawText(g, status, sf, Color.FromArgb(225, 210, 224, 243),
                new RectangleF(x + dot * 2f + gap, sy - 4f * k, sw + 12f * k, 26f * k),
                StringAlignment.Near, StringAlignment.Center, true);
            float fy = H - Math.Max(34f * k, 24f);
            Font footer = F("Segoe UI", Math.Max(9f, 12f * k), FontStyle.Bold);
            using (SolidBrush ink = new SolidBrush(Color.FromArgb(175, 160, 205, 225)))
                DrawTracked(g, "NOAH PLAY", footer, ink, cx, fy, 2.5f * k);
        }
    }
}
