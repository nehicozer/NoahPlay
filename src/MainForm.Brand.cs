using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        static GraphicsPath MirageFrame(RectangleF r, float u, float inset)
        {
            r.Inflate(-inset, -inset);
            float c = Math.Min(12f * u, Math.Min(r.Width, r.Height) * 0.14f);
            var p = new GraphicsPath();
            p.AddPolygon(new PointF[] {
                new PointF(r.Left+c, r.Top), new PointF(r.Right-c, r.Top),
                new PointF(r.Right, r.Top+c), new PointF(r.Right, r.Bottom-c),
                new PointF(r.Right-c, r.Bottom), new PointF(r.Left+c, r.Bottom),
                new PointF(r.Left, r.Bottom-c), new PointF(r.Left, r.Top+c) });
            return p;
        }

        void DrawMirageFrame(Graphics g, RectangleF r, float u, bool selected)
        {
            if ((markSkin != 2 && markSkin < 5) || r.Width < 40f*u || r.Height < 40f*u) return;
            Color gold = markSkin == 2 ? Color.FromArgb(223, 181, 107) : Accent1;
            using (var outer = MirageFrame(r, u, 1.5f*u))
            using (var inner = MirageFrame(r, u, 5f*u))
            using (var pen = new Pen(Color.FromArgb(selected ? 225 : 83, gold), Math.Max(1f, (selected ? 1.8f : 1.0f)*u)))
            using (var fine = new Pen(Color.FromArgb(selected ? 115 : 42, gold), Math.Max(1f, 0.8f*u)))
            {
                g.DrawPath(pen, outer); g.DrawPath(fine, inner);
                if (selected)
                {
                    float x = r.Left + 15f*u, y = r.Top + 5f*u;
                    g.DrawLine(pen, x, y, x + 13f*u, y);
                    x = r.Right - 15f*u;
                    g.DrawLine(pen, x, y, x - 13f*u, y);
                }
            }
        }

        void DrawMiragePattern(Graphics g, float w, float h)
        {
            // Rosetas e arcos geométricos discretos, renderizados no cache do fundo.
            float unit = Math.Max(28f, h * 0.095f);
            using (var pen = new Pen(Color.FromArgb(28, 204, 169, 111), Math.Max(1f, h/1200f)))
            {
                for (float y = -unit; y < h + unit; y += unit * 1.42f)
                    for (float x = w * 0.43f; x < w + unit; x += unit * 1.42f)
                    {
                        PointF[] star = new PointF[16];
                        for (int i = 0; i < 16; i++)
                        {
                            double a = i * Math.PI / 8;
                            float radius = unit * (i % 2 == 0 ? 0.52f : 0.27f);
                            star[i] = new PointF(x + (float)Math.Cos(a)*radius, y + (float)Math.Sin(a)*radius);
                        }
                        g.DrawPolygon(pen, star);
                    }
            }
        }

        void DrawFuturePattern(Graphics g, float w, float h)
        {
            var area = new RectangleF(0, 0, w, h);
            using (var bg = new LinearGradientBrush(area, Color.FromArgb(13, 23, 35),
                (activeSkin == 7 || activeSkin == 8) ? Color.FromArgb(35, 19, 36) : Color.FromArgb(9, 24, 30), 32f))
                g.FillRectangle(bg, area);
            using (var glow = new SolidBrush(Color.FromArgb(14, Accent1)))
                g.FillEllipse(glow, w * 0.67f, -h * 0.48f, w * 0.52f, h * 0.9f);
            float step = Math.Max(32f, h * 0.085f);
            using (var grid = new Pen(Color.FromArgb(23, Accent1), Math.Max(1f, h / 1200f)))
            using (var fine = new Pen(Color.FromArgb(13, Accent2), Math.Max(1f, h / 1200f)))
            {
                for (float x = w * 0.48f; x < w + step; x += step)
                    g.DrawLine(fine, x, 0, x, h);
                for (float y = 0; y < h; y += step)
                    g.DrawLine(fine, w * 0.48f, y, w, y);
                for (float x = w * 0.60f; x < w + h; x += step * 2.4f)
                    g.DrawLine(grid, x, 0, x - h * 0.55f, h);
                for (int i = 0; i < 4; i++)
                {
                    float x = w * 0.92f - i * step * 0.35f;
                    g.DrawLine(grid, x, h * 0.08f, x - step * 0.45f, h * 0.08f);
                }
            }
        }
    }
}
