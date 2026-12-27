using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        static GraphicsPath PremiumMark(RectangleF r)
        {
            // As tangentes dos Beziers agora se encontram sem mudanca brusca de direcao.
            // Pontas internas recebem uma volta arredondada, em vez de um vertice agudo.
            GraphicsPath p = new GraphicsPath(FillMode.Winding);
            p.StartFigure();
            p.AddLine(25, 620, 320, 45);
            p.AddLine(320, 45, 518, 273);
            p.AddBezier(518, 273, 532, 290, 544, 305, 535, 311);
            p.AddBezier(535, 311, 528, 318, 516, 306, 498, 296);
            p.AddBezier(498, 296, 461, 274, 437, 278, 417, 295);
            p.AddBezier(417, 295, 389, 320, 377, 371, 354, 404);
            p.AddLine(354, 404, 311, 492);
            p.AddLine(311, 492, 25, 620);
            p.CloseFigure();

            p.StartFigure();
            p.AddBezier(450, 378, 444, 373, 430, 375, 427, 383);
            p.AddBezier(427, 383, 422, 393, 435, 400, 450, 408);
            p.AddBezier(450, 408, 508, 435, 554, 390, 589, 335);
            p.AddLine(589, 335, 655, 231);
            p.AddLine(655, 231, 975, 25);
            p.AddLine(975, 25, 680, 600);
            p.AddLine(680, 600, 450, 378);
            p.CloseFigure();
            using (Matrix m = new Matrix(r.Width / 1000f, 0f, 0f, r.Height / 640f, r.X, r.Y)) p.Transform(m);
            return p;
        }

        void DrawPremiumMark(Graphics g, RectangleF r, float k)
        {
            using (GraphicsPath p = PremiumMark(r))
            {
                using (Pen halo = new Pen(Color.FromArgb(18, 54, 215, 239), Math.Max(2f, 17f * k)))
                using (Pen glow = new Pen(Color.FromArgb(45, 48, 196, 225), Math.Max(2f, 7f * k)))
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
                using (SolidBrush tint = new SolidBrush(Color.FromArgb(16, 0, 17, 26))) g.FillPath(tint, p);
                g.Restore(state);
                using (Pen shadow = new Pen(Color.FromArgb(225, 5, 18, 27), Math.Max(2f, 9f * k)))
                using (Pen metal = new Pen(Color.FromArgb(245, 28, 73, 89), Math.Max(1.5f, 5f * k)))
                using (Pen cyan = new Pen(Color.FromArgb(245, 78, 224, 238), Math.Max(1f, 2f * k)))
                using (Pen highlight = new Pen(Color.FromArgb(175, 198, 249, 255), Math.Max(0.8f, 0.8f * k)))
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
