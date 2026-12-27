using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        bool brandHover;

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (brandHover) { brandHover = false; Invalidate(); }
        }

        RectangleF HeaderBrandRect(LayoutInfo l)
        {
            float u = U, cx = l.Margin + 25f*u, cy = l.Header.Y + 35f*u, r = 24f*u;
            return new RectangleF(cx-r, cy-r, 2*r, 2*r);
        }

        struct BrandSegment
        {
            public PointF A, B;
            public float Start, Length;
        }

        // Geometria normalizada, reutilizada para animar a luz sobre o contorno.
        static readonly Dictionary<int, List<BrandSegment>> brandSegments = new Dictionary<int, List<BrandSegment>>();
        static readonly Dictionary<int, float> brandLengths = new Dictionary<int, float>();

        static List<BrandSegment> BrandSegments()
        {
            List<BrandSegment> result;
            if (brandSegments.TryGetValue(markSkin, out result)) return result;
            result = new List<BrandSegment>();
            float total = 0;
            using (var path = MakeNPath(new RectangleF(0, 0, 1000, 640)))
            {
                path.Flatten(null, 2f);
                PointF[] points = path.PathPoints;
                byte[] types = path.PathTypes;
                PointF first = PointF.Empty, last = PointF.Empty;
                for (int i = 0; i < points.Length; i++)
                {
                    if ((types[i] & 7) == 0) { first = last = points[i]; }
                    else { AddBrandSegment(result, last, points[i], ref total); last = points[i]; }
                    if ((types[i] & 128) != 0) AddBrandSegment(result, last, first, ref total);
                }
            }
            brandSegments[markSkin] = result;
            brandLengths[markSkin] = total;
            return result;
        }

        static void AddBrandSegment(List<BrandSegment> list, PointF a, PointF b, ref float total)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.01f) return;
            list.Add(new BrandSegment { A = a, B = b, Start = total, Length = len });
            total += len;
        }

        static PointF BrandPoint(BrandSegment s, float distance, RectangleF r)
        {
            float t = Math.Max(0f, Math.Min(1f, (distance - s.Start) / s.Length));
            return new PointF(r.X + (s.A.X + (s.B.X - s.A.X) * t) * r.Width / 1000f,
                r.Y + (s.A.Y + (s.B.Y - s.A.Y) * t) * r.Height / 640f);
        }

        void DrawBrandLight(Graphics g, RectangleF r, float scale, bool hover)
        {
            if (r.Width < 8 || r.Height < 8) return;
            var segments = BrandSegments();
            float length = brandLengths[markSkin];
            if (length <= 0) return;
            float head = (time * (hover ? 0.34f : 0.19f) % 1f) * length;
            float tail = length * (hover ? 0.22f : 0.13f);
            Color light = markSkin == 2 ? Color.FromArgb(255, 226, 166) : Color.White;
            using (var pen = new Pen(light, Math.Max(1f, (hover ? 3.0f : 2.1f) * scale)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                for (int pass = 0; pass < 2; pass++)
                {
                    float end = head + (pass == 0 ? 0 : length);
                    float start = end - tail;
                    foreach (var s in segments)
                    {
                        float a = Math.Max(start, s.Start), b = Math.Min(end, s.Start + s.Length);
                        if (b <= a) continue;
                        float strength = 1f - (end - (a + b) * 0.5f) / tail;
                        pen.Color = Color.FromArgb((int)(220 * Math.Max(0, strength)), light);
                        g.DrawLine(pen, BrandPoint(s, a, r), BrandPoint(s, b, r));
                    }
                    if (head >= tail) break;
                }
            }
        }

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
            using (var mark = MakeNPath(new RectangleF(w * 0.58f, h * 0.08f, w * 0.36f, h * 0.65f)))
            using (var fill = new SolidBrush(Color.FromArgb(12, Accent1)))
            using (var edge = new Pen(Color.FromArgb(23, Accent1), Math.Max(1f, h/1000f)))
            { g.FillPath(fill, mark); g.DrawPath(edge, mark); }
        }
    }
}
