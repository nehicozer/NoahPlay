// ============================================================
//  NOAH PLAY - paisagens das skins: ceu do norte e fundo do mar
//  Desenhadas uma vez junto com o fundo. Ocupam o que os cartoes
//  deixam livre: o topo, as laterais e os cantos do rodape.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        // ================= Verde: aurora boreal =================

        // cortinas de luz com a borda de baixo bem marcada e raios finos subindo, violeta la no alto
        static void AuroraShade(float x, float y, float[] c)
        {
            Set(c, 4f + 1f * y, 12f + 10f * y, 26f + 2f * y);
            for (int i = 0; i < 3; i++)
            {
                float bend = 0.045f * Sin(x * (2.6f - i * 0.4f) + i * 2.4f + 0.4f) + 0.018f * Sin(x * (7.5f + i) + i * 1.7f);
                float edge = 0.112f + i * 0.030f + bend + 0.03f * (Fbm(x * 3f + i * 11f, 4f) - 0.5f);
                float d = edge - y;
                float body = d > 0f ? Exp(-d * (9f + i * 3f)) * Math.Min(1f, 0.3f + d * 46f) : 0.3f * Exp(d * 42f);
                float at = x * 19f + 8f * Noise(x * 2.5f, i * 5f);
                float rays = 0.12f + 0.8f * Noise(at, y * 1.1f + i * 9f) + 0.55f * Noise(at * 3.1f, i * 4f + 1f);
                float along = 0.3f + 0.95f * Noise(x * 1.7f + i * 5.3f + 2f, i * 3f);
                float k = body * rays * along * (1f - i * 0.2f), up = Clamp01(d * 9f);
                Add(c, 26f + 104f * up, 226f - 150f * up, 138f + 46f * up, k * 0.86f);
            }
            // a claridade da aurora cai sobre a neve e o resto da noite
            Add(c, 8f, 66f, 54f, 0.44f * Exp(-y * 2.1f) * (0.5f + 0.7f * Noise(x * 1.4f, y * 1.4f)));
            Add(c, 10f, 62f, 52f, 0.42f * Exp(-(1f - y) * 7f));
        }

        void DrawNorth(Graphics g, float w, float h)
        {
            float u = h / 1080f;
            var rnd = new Random(77);
            using (var b = new SolidBrush(Color.White))
                for (int i = 0; i < 210; i++)
                {
                    float r = (float)(0.45 + Math.Pow(rnd.NextDouble(), 5) * 1.25) * u, x = (float)rnd.NextDouble() * w, y = (float)Math.Pow(rnd.NextDouble(), 1.6) * h * 0.9f;
                    b.Color = Color.FromArgb(50 + rnd.Next(120), 222, 246, 255);
                    g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
                }
            Ridge(g, w, h, 0.862f, 0.085f, 2.3f, 3, Color.FromArgb(26, 78, 82), Color.FromArgb(8, 34, 42), true);
            Ridge(g, w, h, 0.925f, 0.050f, 3.4f, 9, Color.FromArgb(12, 48, 53), Color.FromArgb(5, 24, 31), false);
            Forest(g, w, h, 0.985f, 0.055f, 0.20f, 46, 5, Color.FromArgb(6, 33, 38));
            Forest(g, w, h, 1.012f, 0.085f, 0.40f, 30, 21, Color.FromArgb(2, 15, 19));
        }

        // serra ao longe; com neve, o lado virado para a aurora fica claro
        static void Ridge(Graphics g, float w, float h, float level, float height, float detail, int seed, Color top, Color bottom, bool snow)
        {
            var line = new List<PointF>();
            float step = h / 180f;
            for (float x = -step; x <= w + step; x += step)
            {
                float n = 0f, scale = 1f, part = 0.55f;
                for (int k = 0; k < 5; k++) { n += part * (1f - Math.Abs(2f * Noise(x / h * detail * scale + seed * 13f, seed + k) - 1f)); scale *= 2.05f; part *= 0.5f; }
                line.Add(new PointF(x, h * (level + height * (0.62f - n))));
            }
            var shape = new List<PointF>(line);
            shape.Add(new PointF(w + step, h + 2f)); shape.Add(new PointF(-step, h + 2f));
            using (var b = new LinearGradientBrush(new RectangleF(0, h * (level - height), w, h * (1f - level + height) + 4f), top, bottom, 90f))
                g.FillPolygon(b, shape.ToArray());
            if (!snow) return;
            for (int i = 1; i < line.Count; i++)
            {
                float slope = line[i].Y - line[i - 1].Y;
                if (slope <= 0f) continue; // so o lado iluminado
                float deep = Math.Min(h * 0.022f, slope * 5f);
                using (var b = new SolidBrush(Color.FromArgb(58, 164, 236, 214)))
                    g.FillPolygon(b, new PointF[] { line[i - 1], line[i], new PointF(line[i].X + step * 0.8f, line[i].Y + deep), new PointF(line[i - 1].X, line[i - 1].Y + deep * 0.4f) });
            }
        }

        // pinheiros: baixos no meio, altos nas laterais, como uma moldura
        static void Forest(Graphics g, float w, float h, float ground, float low, float tall, int count, int seed, Color c)
        {
            var rnd = new Random(seed);
            using (var b = new SolidBrush(c))
                for (int i = 0; i < count; i++)
                {
                    float at = (i + (float)rnd.NextDouble() * 0.8f) / count, side = Math.Abs(at * 2f - 1f);
                    float size = h * (low * (0.55f + 0.6f * (float)rnd.NextDouble()) + (tall - low) * (float)Math.Pow(side, 14) * (0.7f + 0.3f * (float)rnd.NextDouble()));
                    Pine(g, b, at * w, h * ground, size, rnd);
                }
        }

        static void Pine(Graphics g, Brush b, float x, float foot, float size, Random rnd)
        {
            int tiers = Math.Max(6, (int)(size / 11f));
            var left = new List<PointF>(); var right = new List<PointF>();
            float half = size * 0.17f;
            for (int i = 0; i <= tiers; i++)
            {
                float t = i / (float)tiers, y = foot - size * (1f - t), reach = half * (0.06f + 0.94f * t);
                float a = reach * (0.75f + 0.35f * (float)rnd.NextDouble()), c = reach * (0.75f + 0.35f * (float)rnd.NextDouble());
                left.Add(new PointF(x - a, y + size / tiers * 0.55f)); left.Add(new PointF(x - a * 0.42f, y + size / tiers * 0.38f));
                right.Add(new PointF(x + c, y + size / tiers * 0.55f)); right.Add(new PointF(x + c * 0.42f, y + size / tiers * 0.38f));
            }
            var p = new List<PointF>();
            p.Add(new PointF(x, foot - size * 1.06f));
            p.AddRange(right);
            left.Reverse(); p.AddRange(left);
            g.FillPolygon(b, p.ToArray(), FillMode.Winding);
        }

        // ================= Oceano: fundo do mar =================

        static float SandLine(float x) { return 0.948f + 0.012f * Sin(x * 3.1f + 0.7f) + 0.006f * Sin(x * 7.3f); }

        // desenho de luz que a agua projeta: riscos claros que se cruzam
        static float Caustic(float x, float y)
        {
            float bx = x + 0.5f * Noise(x * 1.3f, y * 1.3f), by = y + 0.5f * Noise(x * 1.3f + 9f, y * 1.3f + 4f);
            float a = 1f - Math.Abs(2f * Noise(bx, by) - 1f), b = 1f - Math.Abs(2f * Noise(bx * 1.6f + 5f, by * 1.6f + 8f) - 1f);
            return (float)(Math.Pow(a, 7) * 0.6 + Math.Pow(b, 8) * 0.5);
        }

        static void OceanShade(float x, float y, float[] c)
        {
            float deep = Exp(-y * 2.7f), sand = SandLine(x);
            Set(c, 2f + 5f * deep, 16f + 60f * deep, 36f + 86f * deep);
            // superficie iluminada e feixes de sol descendo
            Add(c, 90f, 214f, 232f, 0.62f * Exp(-y * 19f) * (0.25f + Caustic(x * 7f, y * 26f + 3f)));
            float fan = (x - 0.62f) / (y + 0.5f);
            float beam = Noise(fan * 6f + 20f, 1.5f), fine = Noise(fan * 19f + 40f, 7f);
            Add(c, 44f, 158f, 198f, Clamp01(beam * beam * 0.95f + fine * 0.3f - 0.24f) * 0.85f * Exp(-y * 2f));
            if (y < sand) { Add(c, 10f, 60f, 78f, 0.55f * Exp(-(sand - y) * 13f)); return; }
            // areia: ondinhas e a luz da superficie dancando por cima
            float near = (y - sand) * 14f, ripple = 0.5f + 0.5f * Sin(near * near * 7f + near * 22f + 5f * Noise(x * 6f, near * 1.5f));
            Set(c, 10f, 50f, 68f);
            Add(c, 18f, 32f, 28f, ripple * 0.5f);
            Add(c, 96f, 168f, 160f, Caustic(x * 9f, near * 3.4f) * 0.22f);
        }

        void DrawSeabed(Graphics g, float w, float h)
        {
            float u = h / 1080f;
            var rnd = new Random(41);
            Color far = Color.FromArgb(9, 70, 98), mid = Color.FromArgb(5, 44, 68), near = Color.FromArgb(2, 20, 36);

            // vida no topo: uma arraia de um lado e cardumes contra a luz
            Manta(g, 300f * u, 66f * u, 92f * u, -9f, Color.FromArgb(4, 44, 74));
            School(g, new RectangleF(520f * u, 34f * u, 330f * u, 92f * u), 19, 9f * u, 1f, Color.FromArgb(5, 56, 88), rnd);
            School(g, new RectangleF(1050f * u, 34f * u, 400f * u, 46f * u), 11, 7f * u, -1f, Color.FromArgb(8, 72, 106), rnd);

            // laterais e cantos: algas, corais e pedras, do mais longe para o mais perto
            float[] sides = { 0f, w };
            foreach (float side in sides)
            {
                float dir = side == 0f ? 1f : -1f;
                for (int i = 0; i < 5; i++) Kelp(g, side + dir * (6f + i * 17f) * u, h * 0.97f, (330f + rnd.Next(260)) * u, 7f * u, far, rnd);
                Rock(g, side + dir * 250f * u, h * 0.985f, 150f * u, 44f * u, mid, rnd);
                for (int i = 0; i < 6; i++) Coral(g, side + dir * (150f + i * 52f) * u, h * 0.992f, (30f + rnd.Next(20)) * u, i % 2 == 0 ? Color.FromArgb(38, 92, 128) : Color.FromArgb(92, 74, 122), rnd);
                for (int i = 0; i < 4; i++) Kelp(g, side + dir * (2f + i * 15f) * u, h * 1.01f, (190f + rnd.Next(210)) * u, 11f * u, near, rnd);
                Rock(g, side + dir * 60f * u, h * 1.012f, 170f * u, 62f * u, near, rnd);
                for (int i = 0; i < 4; i++) Coral(g, side + dir * (205f + i * 58f) * u, h * 1.012f, (34f + rnd.Next(16)) * u, near, rnd);
            }
            for (int i = 0; i < 34; i++)
            {
                bool left = i % 2 == 0;
                float x = (float)Math.Pow(rnd.NextDouble(), 1.4) * 50f * u, y = h * (0.12f + 0.8f * (float)rnd.NextDouble());
                Bubble(g, left ? x + 3f * u : w - x - 3f * u, y, (1.6f + 3.6f * (float)rnd.NextDouble()) * u);
            }
        }

        static void Bubble(Graphics g, float x, float y, float r)
        {
            using (var b = new SolidBrush(Color.FromArgb(30, 170, 232, 255))) g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
            using (var pen = new Pen(Color.FromArgb(120, 190, 238, 255), Math.Max(0.8f, r * 0.22f))) g.DrawEllipse(pen, x - r, y - r, r * 2f, r * 2f);
            using (var b = new SolidBrush(Color.FromArgb(190, 236, 252, 255))) g.FillEllipse(b, x - r * 0.55f, y - r * 0.6f, r * 0.5f, r * 0.5f);
        }

        // folha comprida que afina na ponta, com folhinhas dos dois lados
        static void Kelp(Graphics g, float x, float foot, float size, float width, Color c, Random rnd)
        {
            const int Parts = 26;
            float sway = width * (2f + 2f * (float)rnd.NextDouble()), phase = (float)rnd.NextDouble() * 6.28f;
            var spine = new PointF[Parts + 1];
            for (int i = 0; i <= Parts; i++)
            {
                float t = i / (float)Parts;
                spine[i] = new PointF(x + Sin(phase + t * 5.2f) * sway * t, foot - size * t);
            }
            using (var b = new SolidBrush(c))
            using (var pen = new Pen(c, width * 0.3f))
            {
                g.DrawCurve(pen, spine);
                for (int i = 2; i <= Parts; i++)
                {
                    float t = i / (float)Parts, leaf = width * (2.1f - 1.3f * t), side = i % 2 == 0 ? 1f : -1f;
                    PointF p = spine[i];
                    using (var path = new GraphicsPath())
                    {
                        var tip = new PointF(p.X + side * leaf, p.Y - leaf * 1.15f);
                        path.AddBezier(p, new PointF(p.X + side * leaf * 0.75f, p.Y + leaf * 0.1f), new PointF(p.X + side * leaf * 1.05f, p.Y - leaf * 0.5f), tip);
                        path.AddBezier(tip, new PointF(p.X + side * leaf * 0.4f, p.Y - leaf * 0.95f), new PointF(p.X + side * leaf * 0.1f, p.Y - leaf * 0.6f), p);
                        g.FillPath(b, path);
                    }
                }
            }
        }

        static void Rock(Graphics g, float x, float foot, float half, float height, Color c, Random rnd)
        {
            var p = new List<PointF>();
            for (int i = 0; i <= 12; i++)
            {
                float a = (float)Math.PI * i / 12f, rough = i == 0 || i == 12 ? 1f : 0.82f + 0.3f * (float)rnd.NextDouble();
                p.Add(new PointF(x - (float)Math.Cos(a) * half * rough, foot - Sin(a) * height * rough));
            }
            using (var path = new GraphicsPath())
            {
                path.AddCurve(p.ToArray(), 0.4f);
                path.CloseFigure();
                using (var b = new LinearGradientBrush(new RectangleF(x - half * 1.3f, foot - height * 1.3f, half * 2.6f, height * 1.4f), Mix(c, Color.FromArgb(70, 170, 196), 0.24f), c, 90f)) g.FillPath(b, path);
            }
        }

        static void Coral(Graphics g, float x, float foot, float size, Color c, Random rnd)
        {
            for (int i = -1; i <= 1; i++) Branch(g, x + i * size * 0.08f, foot, size * 0.42f, -90f + i * 24f, size * 0.12f, 3, c, rnd);
        }

        static void Branch(Graphics g, float x, float y, float size, float angle, float width, int depth, Color c, Random rnd)
        {
            double a = angle * Math.PI / 180.0;
            float x2 = x + (float)Math.Cos(a) * size, y2 = y + (float)Math.Sin(a) * size;
            using (var pen = new Pen(c, Math.Max(1f, width))) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawLine(pen, x, y, x2, y2); }
            if (depth == 0) return;
            float open = 20f + 14f * (float)rnd.NextDouble();
            Branch(g, x2, y2, size * 0.72f, angle - open, width * 0.76f, depth - 1, c, rnd);
            Branch(g, x2, y2, size * 0.72f, angle + open, width * 0.76f, depth - 1, c, rnd);
        }

        static void School(Graphics g, RectangleF area, int count, float size, float dir, Color c, Random rnd)
        {
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count, spread = Sin(t * 3.14f);
                float x = area.X + area.Width * t, y = area.Y + area.Height * (0.5f + 0.24f * Sin(t * 4.4f) + ((float)rnd.NextDouble() - 0.5f) * 0.72f * spread);
                Fish(g, x, y, size * (0.75f + 0.5f * (float)rnd.NextDouble()), dir, -8f + 14f * (float)rnd.NextDouble(), c);
            }
        }

        // leva pontos desenhados em tamanho 1 para o lugar, tamanho e inclinacao certos na tela
        static PointF[] Place(float x, float y, float sx, float sy, float tilt, params float[] v)
        {
            double a = tilt * Math.PI / 180.0; float co = (float)Math.Cos(a), si = (float)Math.Sin(a);
            var p = new PointF[v.Length / 2];
            for (int i = 0; i < p.Length; i++)
            {
                float px = v[i * 2] * sx, py = v[i * 2 + 1] * sy;
                p[i] = new PointF(x + px * co - py * si, y + px * si + py * co);
            }
            return p;
        }

        static readonly Color SunRim = Color.FromArgb(120, 150, 226, 244);

        static void Fish(Graphics g, float x, float y, float s, float dir, float tilt, Color c)
        {
            float sx = s * dir;
            using (var b = new SolidBrush(c))
            {
                using (var body = new GraphicsPath())
                {
                    body.AddBeziers(Place(x, y, sx, s, tilt, 1f, 0f, 0.5f, -0.52f, -0.35f, -0.42f, -0.8f, 0f, -0.35f, 0.42f, 0.5f, 0.52f, 1f, 0f));
                    g.FillPath(b, body);
                }
                g.FillPolygon(b, Place(x, y, sx, s, tilt, -0.62f, 0f, -1.3f, -0.46f, -1.1f, 0f, -1.3f, 0.46f));
            }
            // luz do sol nas costas
            using (var pen = new Pen(SunRim, Math.Max(1f, s * 0.1f))) g.DrawBeziers(pen, Place(x, y, sx, s, tilt, 0.85f, -0.12f, 0.45f, -0.45f, -0.3f, -0.38f, -0.7f, -0.05f));
        }

        // nada para a direita, vista um pouco de cima: uma asa longe, outra perto
        static void Manta(Graphics g, float x, float y, float s, float tilt, Color c)
        {
            using (var path = new GraphicsPath())
            {
                path.AddBeziers(Place(x, y, s, s, tilt, 0.52f, -0.05f, 0.34f, -0.18f, 0.12f, -0.30f, -0.22f, -0.62f, -0.18f, -0.34f, -0.34f, -0.14f, -0.52f, -0.02f,
                    -0.36f, 0.12f, -0.26f, 0.34f, -0.40f, 0.60f, 0.02f, 0.40f, 0.34f, 0.22f, 0.52f, 0.07f));
                path.CloseFigure();
                using (var b = new LinearGradientBrush(new RectangleF(x - s, y - s * 0.8f, s * 2f, s * 1.6f), Mix(c, Color.FromArgb(120, 210, 234), 0.34f), c, 80f)) g.FillPath(b, path);
            }
            using (var pen = new Pen(c, s * 0.045f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawBeziers(pen, Place(x, y, s, s, tilt, 0.50f, -0.03f, 0.58f, -0.06f, 0.62f, -0.07f, 0.65f, -0.04f));
                g.DrawBeziers(pen, Place(x, y, s, s, tilt, 0.50f, 0.05f, 0.58f, 0.08f, 0.62f, 0.09f, 0.65f, 0.06f));
            }
            using (var pen = new Pen(c, s * 0.024f)) g.DrawBeziers(pen, Place(x, y, s, s, tilt, -0.48f, -0.01f, -0.82f, 0.02f, -1.02f, 0.10f, -1.36f, 0.02f));
            using (var pen = new Pen(SunRim, Math.Max(1f, s * 0.018f))) g.DrawBeziers(pen, Place(x, y, s, s, tilt, 0.50f, -0.06f, 0.32f, -0.19f, 0.10f, -0.31f, -0.21f, -0.61f));
        }
    }
}
