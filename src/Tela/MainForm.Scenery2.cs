// ============================================================
//  NOAH PLAY - paisagens das skins: fitas de neon, Bagda e vitrine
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
        const float StreetLine = 0.922f; // onde comeca o piso da vitrine: acima dos botoes do rodape, para nao riscar por tras deles

        // ================= Neon: duas fitas de luz, rosa e azul, no escuro =================

        static float RibbonY(int k, float x)
        {
            return k == 0 ? 0.80f - 0.30f * x + 0.10f * Sin(x * 3.1f + 0.4f) : 0.97f - 0.36f * x + 0.085f * Sin(x * 2.7f + 2.1f);
        }

        static void RibbonShade(float x, float y, float[] c)
        {
            Set(c, 11f, 7f, 28f);
            Add(c, 54f, 20f, 92f, 0.55f * Exp(-((x - 1.2f) * (x - 1.2f) + (y - 0.2f) * (y - 0.2f)) * 1.6f));
            for (int k = 0; k < 2; k++)
            {
                float d = y - RibbonY(k, x), along = 0.45f + 0.55f * Smooth(x / 0.9f);
                // borda de cima nitida, luz escorrendo para baixo em dobras
                float fold = 0.72f + 0.28f * Sin(x * 9f + d * 16f + k * 2f), v = d < 0f ? Exp(d * 26f) : Exp(-d * 7.5f) * fold;
                if (k == 0) Add(c, 226f, 38f, 156f, 0.66f * v * along); else Add(c, 24f, 128f, 226f, 0.62f * v * along);
            }
        }

        void DrawRibbons(Graphics g, float w, float h)
        {
            float u = h / 1080f;
            for (int k = 0; k < 2; k++)
            {
                var pts = new PointF[60];
                for (int i = 0; i < pts.Length; i++) { float x = (i / 59f * 1.04f - 0.02f) * w; pts[i] = new PointF(x, RibbonY(k, x / h) * h); }
                Color c = k == 0 ? Look.Primary : Look.Secondary;
                float[] wide = { 22f, 12f, 5f, 1.8f }; int[] seen = { 16, 28, 70, 220 };
                for (int n = 0; n < 4; n++)
                    using (var ink = new LinearGradientBrush(new RectangleF(-20f, 0, w + 40f, h), A(c, seen[n] / 5), A(n == 3 ? Mix(c, Color.White, 0.6f) : c, seen[n]), 0f))
                    using (var pen = new Pen(ink, wide[n] * u)) { pen.LineJoin = LineJoin.Round; g.DrawCurve(pen, pts); }
            }
        }

        // ================= Mirage: Bagda ao cair da noite =================

        static void MirageShade(float x, float y, float[] c)
        {
            float low = Clamp01(y / 0.95f);
            Set(c, 12f + 20f * low, 24f + 14f * low, 47f - 4f * low);
            // poeira dourada no horizonte
            Add(c, 188f, 104f, 40f, 0.62f * Exp(-Math.Abs(0.97f - y) * 7f) * (0.75f + 0.5f * Fbm(x * 2f, y * 5f)));
            // luz da lua e luz quente das lanternas em volta da logo
            float mx = x - 0.463f, my = y - 0.062f, lx = x - 0.889f, ly = y - 0.06f;
            Add(c, 120f, 146f, 178f, 0.34f * Exp(-(mx * mx + my * my) * 55f));
            Add(c, 196f, 122f, 48f, 0.46f * Exp(-(lx * lx * 13f + ly * ly * 52f)));
        }

        void DrawBaghdad(Graphics g, float w, float h)
        {
            float u = h / 1080f, cx = w / 2f;
            var rnd = new Random(8);
            using (var b = new SolidBrush(Color.White))
                for (int i = 0; i < 120; i++)
                {
                    float r = (0.5f + 0.9f * (float)Math.Pow(rnd.NextDouble(), 4)) * u, x = (float)rnd.NextDouble() * w, y = (float)rnd.NextDouble() * h * 0.5f;
                    b.Color = Color.FromArgb(40 + rnd.Next(100), 255, 236, 206);
                    g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
                }
            Moon(g, 500f * u, 67f * u, 27f * u);
            Frieze(g, w, u);
            foreach (float side in new float[] { -1f, 1f })
            {
                Lantern(g, cx + side * 132f * u, 74f * u, 21f * u);
                Lantern(g, cx + side * 212f * u, 46f * u, 16f * u);
            }
            OldCity(g, w, h, 0.945f, 0.075f, 0.24f, 31, Color.FromArgb(104, 70, 52), 70, u);
            OldCity(g, w, h, 1.0f, 0.075f, 0.42f, 6, Color.FromArgb(38, 30, 40), 190, u);
            foreach (float side in new float[] { 0f, w })
            {
                float dir = side == 0f ? 1f : -1f;
                Palm(g, side + dir * 34f * u, h, 250f * u, dir, Color.FromArgb(9, 11, 20), u);
                Palm(g, side + dir * 250f * u, h * 1.01f, 74f * u, -dir, Color.FromArgb(9, 11, 20), u * 0.6f);
            }
            using (var dark = new LinearGradientBrush(new RectangleF(0, h * 0.955f, w, h * 0.046f), Color.FromArgb(0, 9, 11, 20), Color.FromArgb(230, 9, 11, 20), 90f)) g.FillRectangle(dark, 0, h * 0.957f, w, h * 0.045f);
        }

        static void Moon(Graphics g, float x, float y, float r)
        {
            using (var full = new GraphicsPath())
            {
                // crescente: arco de fora mais arco de dentro
                full.AddArc(x - r, y - r, r * 2f, r * 2f, 65f, 230f);
                full.AddArc(x - r * 0.38f, y - r * 0.94f, r * 1.75f, r * 1.75f, 278f, -196f);
                full.CloseFigure();
                using (var b = new LinearGradientBrush(new RectangleF(x - r - 1f, y - r - 1f, r * 2f + 2f, r * 2f + 2f), Color.FromArgb(255, 252, 238), Color.FromArgb(226, 206, 164), 60f)) g.FillPath(b, full);
            }
        }

        // aguia planando de asas abertas, um pouco inclinada na curva
        static void Eagle(Graphics g, float x, float y, float s, float tilt, Color c)
        {
            using (var b = new SolidBrush(c))
            using (var rim = new Pen(Color.FromArgb(130, 236, 200, 138), Math.Max(1f, s * 0.014f)))
            {
                using (var body = new GraphicsPath())
                {
                    body.AddBeziers(Place(x, y, s, s, tilt, 0f, -0.30f, 0.07f, -0.29f, 0.08f, -0.20f, 0.10f, -0.10f, 0.13f, 0.06f, 0.08f, 0.16f, 0.05f, 0.24f,
                        0.02f, 0.26f, -0.02f, 0.26f, -0.05f, 0.24f, -0.08f, 0.16f, -0.13f, 0.06f, -0.10f, -0.10f, -0.08f, -0.20f, -0.07f, -0.29f, 0f, -0.30f));
                    g.FillPath(b, body);
                }
                g.FillPolygon(b, Place(x, y, s, s, tilt, -0.05f, 0.18f, -0.17f, 0.46f, -0.08f, 0.50f, 0f, 0.47f, 0.08f, 0.50f, 0.17f, 0.46f, 0.05f, 0.18f)); // leque da cauda
                foreach (float m in new float[] { -1f, 1f })
                {
                    using (var wing = new GraphicsPath())
                    {
                        wing.AddBeziers(Place(x, y, s * m, s, tilt, 0.03f, -0.16f, 0.16f, -0.24f, 0.30f, -0.36f, 0.48f, -0.34f, 0.68f, -0.32f, 0.84f, -0.20f, 0.96f, -0.06f,
                            0.86f, -0.06f, 0.76f, -0.03f, 0.66f, 0.03f, 0.48f, 0.05f, 0.28f, 0.08f, 0.05f, 0.14f));
                        wing.CloseFigure();
                        g.FillPath(b, wing);
                    }
                    // penas separadas na ponta
                    for (int i = 0; i < 5; i++)
                    {
                        float bx = 0.90f - i * 0.075f, by = -0.12f + i * 0.012f, a = 0.20f + i * 0.27f, len = 0.25f - i * 0.012f;
                        float ex = bx + (float)Math.Cos(a) * len, ey = by + Sin(a) * len;
                        g.FillPolygon(b, Place(x, y, s * m, s, tilt, bx - 0.05f, by + 0.03f, bx + 0.02f, by - 0.035f, ex, ey, bx - 0.01f, by + 0.07f));
                    }
                    g.DrawBeziers(rim, Place(x, y, s * m, s, tilt, 0.05f, -0.17f, 0.16f, -0.24f, 0.30f, -0.36f, 0.48f, -0.34f, 0.68f, -0.32f, 0.84f, -0.20f, 0.94f, -0.09f));
                }
            }
        }

        // faixa entalhada de estrelas de oito pontas no alto, some ao descer
        static void Frieze(Graphics g, float w, float u)
        {
            float R = 34f * u, cell = R * 2f;
            int cols = (int)(w / 2f / cell) + 2;
            for (int pass = 0; pass < 2; pass++)
                for (int j = 0; j < 3; j++)
                    for (int i = -cols; i <= cols; i++)
                    {
                        float x = w / 2f + i * cell, y = 6f * u + j * cell, off = pass == 0 ? 1.4f * u : 0f, dx = (x - w / 2f) / w;
                        float lit = (0.30f + 0.70f * Exp(-dx * dx * 34f)) * (j == 0 ? 1f : j == 1 ? 0.42f : 0.10f);
                        using (var pen = new Pen(pass == 0 ? Color.FromArgb((int)(170 * lit), 0, 0, 0) : A(Mix(Look.Secondary, Look.Primary, lit), (int)(200 * lit)), Math.Max(1f, 1.4f * u)))
                        {
                            g.DrawPolygon(pen, KhatamPoints(x + off, y + off, R, 0.7654f));
                            g.DrawPolygon(pen, KhatamPoints(x + off, y + off, R * 0.5f, 0.7654f));
                        }
                    }
        }

        static PointF[] KhatamPoints(float cx, float cy, float outer, float inner)
        {
            var p = new PointF[16];
            for (int i = 0; i < 16; i++)
            {
                double a = i * Math.PI / 8; float r = i % 2 == 0 ? outer : outer * inner;
                p[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r);
            }
            return p;
        }

        static void Lantern(Graphics g, float x, float y, float s)
        {
            for (int k = 9; k >= 1; k--)
                using (var b = new SolidBrush(Color.FromArgb(15, 255, 176, 84))) g.FillEllipse(b, x - s * 0.42f * k, y - s * 0.42f * k, s * 0.84f * k, s * 0.84f * k);
            Color metal = Color.FromArgb(92, 60, 30), bright = Color.FromArgb(240, 204, 134);
            using (var pen = new Pen(Color.FromArgb(150, 108, 60), Math.Max(1f, s * 0.07f))) g.DrawLine(pen, x, 0f, x, y - s * 1.25f);
            using (var body = new GraphicsPath())
            {
                body.AddBeziers(Place(x, y, s, s, 0f, 0f, -0.78f, 0.22f, -0.62f, 0.62f, -0.40f, 0.60f, 0f, 0.58f, 0.40f, 0.24f, 0.66f, 0f, 0.80f,
                    -0.24f, 0.66f, -0.58f, 0.40f, -0.60f, 0f, -0.62f, -0.40f, -0.22f, -0.62f, 0f, -0.78f));
                using (var glass = new PathGradientBrush(body)) { glass.CenterColor = Color.FromArgb(255, 246, 208); glass.SurroundColors = new Color[] { Color.FromArgb(232, 128, 42) }; g.FillPath(glass, body); }
                using (var pen = new Pen(metal, Math.Max(1f, s * 0.08f)))
                {
                    g.DrawPath(pen, body);
                    g.DrawBeziers(pen, Place(x, y, s, s, 0f, 0f, -0.78f, 0.30f, -0.3f, 0.30f, 0.3f, 0f, 0.80f));
                    g.DrawBeziers(pen, Place(x, y, s, s, 0f, 0f, -0.78f, -0.30f, -0.3f, -0.30f, 0.3f, 0f, 0.80f));
                    g.DrawLine(pen, x - s * 0.6f, y, x + s * 0.6f, y);
                }
            }
            using (var b = new SolidBrush(bright))
            {
                g.FillPolygon(b, Place(x, y, s, s, 0f, -0.30f, -0.70f, 0f, -1.30f, 0.30f, -0.70f));
                g.FillPolygon(b, Place(x, y, s, s, 0f, -0.18f, 0.74f, 0f, 1.16f, 0.18f, 0.74f));
            }
        }

        // telhados, cupulas e minaretes; baixos no meio, altos nas laterais
        static void OldCity(Graphics g, float w, float h, float ground, float low, float tall, int seed, Color c, int glow, float u)
        {
            var rnd = new Random(seed);
            float foot = h * ground;
            using (var b = new SolidBrush(c))
            using (var rim = new SolidBrush(Mix(c, Color.FromArgb(240, 176, 96), 0.35f)))
            using (var lamp = new SolidBrush(Color.White))
                for (float x = -20f * u; x < w; )
                {
                    float wide = (46f + rnd.Next(54)) * u, side = Math.Abs((x + wide / 2f) / w * 2f - 1f);
                    float high = h * low * (0.35f + 0.5f * (float)rnd.NextDouble()), top = foot - high;
                    g.FillRectangle(b, x, top, wide, h - top + 2f);
                    g.FillRectangle(rim, x, top, wide, Math.Max(1f, 1.2f * u));
                    int kind = rnd.Next(5);
                    if (kind == 0 || kind == 1) Dome(g, b, rim, x + wide / 2f, top, wide * 0.40f, u);
                    if (kind == 2 || side > 0.955f) Minaret(g, b, rim, x + wide * 0.5f, foot, h * (low * 1.25f + (tall - low) * (float)Math.Pow(side, 16) * (0.6f + 0.4f * (float)rnd.NextDouble())), 7f * u, u);
                    for (int i = 0; i < 4; i++)
                    {
                        if (rnd.Next(100) > 60) continue;
                        lamp.Color = Color.FromArgb(glow, 255, 190, 98);
                        float lx = x + wide * (0.12f + 0.2f * i), ly = top + (10f + rnd.Next(16)) * u;
                        using (var arch = new GraphicsPath())
                        {
                            arch.AddArc(lx, ly, 5f * u, 6f * u, 180f, 180f); arch.AddLine(lx + 5f * u, ly + 9f * u, lx, ly + 9f * u); arch.CloseFigure();
                            g.FillPath(lamp, arch);
                        }
                    }
                    x += wide;
                }
        }

        static void Dome(Graphics g, Brush b, Brush rim, float x, float foot, float r, float u)
        {
            g.FillRectangle(b, x - r * 0.82f, foot - r * 0.28f, r * 1.64f, r * 0.34f);
            using (var p = new GraphicsPath())
            {
                p.AddBeziers(Place(x, foot - r * 0.26f, r, r, 0f, -0.80f, 0f, -1.22f, -0.62f, -0.50f, -1.02f, 0f, -1.42f, 0.50f, -1.02f, 1.22f, -0.62f, 0.80f, 0f));
                p.CloseFigure();
                g.FillPath(b, p);
            }
            using (var pen = new Pen(rim, Math.Max(1f, 1.4f * u))) { g.DrawBeziers(pen, Place(x, foot - r * 0.26f, r, r, 0f, 0f, -1.42f, 0.50f, -1.02f, 1.22f, -0.62f, 0.80f, 0f)); g.DrawLine(pen, x, foot - r * 1.66f, x, foot - r * 2.05f); }
        }

        static void Minaret(Graphics g, Brush b, Brush rim, float x, float foot, float height, float half, float u)
        {
            float top = foot - height;
            g.FillPolygon(b, new PointF[] { new PointF(x - half, foot), new PointF(x - half * 0.7f, top), new PointF(x + half * 0.7f, top), new PointF(x + half, foot) });
            for (int i = 0; i < 2; i++)
            {
                float y = top + height * (0.02f + 0.30f * i);
                g.FillRectangle(b, x - half * 1.55f, y, half * 3.1f, 5f * u);
                g.FillRectangle(rim, x - half * 1.55f, y, half * 3.1f, Math.Max(1f, 1.2f * u));
            }
            g.FillRectangle(b, x - half * 0.5f, top - 16f * u, half, 17f * u);
            Dome(g, b, rim, x, top - 14f * u, half * 0.8f, u);
        }

        static void Palm(Graphics g, float x, float foot, float height, float lean, Color c, float u)
        {
            float tx = x + lean * height * 0.06f, ty = foot - height;
            using (var pen = new Pen(c, 9f * u)) { pen.EndCap = LineCap.Round; g.DrawBezier(pen, x, foot, x - lean * height * 0.05f, foot - height * 0.4f, tx, ty + height * 0.3f, tx, ty); }
            using (var b = new SolidBrush(c))
                for (int i = 0; i < 9; i++)
                {
                    float a = -200f + i * 27.5f; double rad = a * Math.PI / 180.0;
                    float len = 66f * u, ex = tx + (float)Math.Cos(rad) * len, ey = ty + (float)Math.Sin(rad) * len * 0.72f + len * 0.34f;
                    float mx = tx + (float)Math.Cos(rad) * len * 0.6f, my = ty + (float)Math.Sin(rad) * len * 0.8f - len * 0.12f;
                    using (var leaf = new GraphicsPath())
                    {
                        leaf.AddBezier(tx, ty, tx, ty - 5f * u, mx, my - 5f * u, ex, ey);
                        leaf.AddBezier(ex, ey, mx, my + 9f * u, tx, ty + 7f * u, tx, ty);
                        g.FillPath(b, leaf);
                    }
                }
        }

        // ================= Vitrine: o jogo ilumina a sala =================

        const int ShowW = 16, ShowH = 9;
        Bitmap showTarget, showWanted;      // capa que ilumina agora; capa do jogo selecionado
        float showWantedAt, showBlend = 1f; // a luz so troca depois que a selecao para
        float[] showFrom, showTo;

        // capa reduzida a poucas cores, sempre com a mesma quantidade de luz
        static float[] CoverLight(Bitmap banner)
        {
            var map = new float[ShowW * ShowH * 3];
            float total = 0f;
            if (banner != null)
                using (var tiny = new Bitmap(ShowW, ShowH, PixelFormat.Format32bppPArgb))
                using (var mid = new Bitmap(ShowW * 8, ShowH * 8, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(mid)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; Cover(g, banner, new RectangleF(0, 0, mid.Width, mid.Height)); }
                    ShrinkInto(mid, tiny, 8);
                    for (int j = 0; j < ShowH; j++)
                        for (int i = 0; i < ShowW; i++)
                        {
                            Color p = tiny.GetPixel(i, j);
                            float grey = p.R * 0.3f + p.G * 0.59f + p.B * 0.11f, tame = 150f / Math.Max(150f, grey + 60f);
                            int k = (j * ShowW + i) * 3;
                            map[k] = Math.Max(0f, grey + (p.R - grey) * 1.3f) * tame; map[k + 1] = Math.Max(0f, grey + (p.G - grey) * 1.3f) * tame; map[k + 2] = Math.Max(0f, grey + (p.B - grey) * 1.3f) * tame;
                            total += grey * tame;
                        }
                }
            float boost = Math.Max(0.75f, Math.Min(2.2f, 84f / Math.Max(20f, total / (ShowW * ShowH))));
            for (int k = 0; k < map.Length; k++) map[k] *= boost;
            return map;
        }

        void AimShowcase(Bitmap banner)
        {
            showFrom = CurrentLight();
            showTarget = banner;
            showTo = CoverLight(banner);
            if (showFrom == null) { showFrom = showTo; showBlend = 1f; } else showBlend = 0.001f;
            // o painel acompanha a cor da capa
            float r = 0f, g = 0f, b = 0f, share = 3f / showTo.Length;
            for (int k = 0; k < showTo.Length; k += 3) { r += showTo[k]; g += showTo[k + 1]; b += showTo[k + 2]; }
            Color tone = Color.FromArgb((int)Math.Min(255f, r * share), (int)Math.Min(255f, g * share), (int)Math.Min(255f, b * share));
            CardTop = Mix(Look.PanelTop, tone, 0.3f); CardBot = Mix(Look.PanelBottom, tone, 0.1f);
        }

        float[] CurrentLight()
        {
            if (showTo == null || showBlend >= 1f) return showTo;
            float t = showBlend * showBlend * (3f - 2f * showBlend);
            var now = new float[showTo.Length];
            for (int k = 0; k < now.Length; k++) now[k] = showFrom[k] + (showTo[k] - showFrom[k]) * t;
            return now;
        }

        // Chamado a cada passo do relogio. Navegando rapido nada e recalculado; ao parar, a luz passa
        // de uma capa para a outra. Devolve true enquanto a tela precisa ser redesenhada.
        bool StepShowcase(float dt, bool hidden)
        {
            if (Look.Scene != Scene.Showcase || hidden || splashActive || HomeOnScreen || launching != null) return false;
            Game game = Current;
            Bitmap banner = game != null ? game.Banner : null;
            if (banner != showWanted) { showWanted = banner; showWantedAt = time; }
            if (banner != showTarget && time - showWantedAt >= 0.2f) AimShowcase(banner);
            // navegando de novo no meio da troca: para tudo e deixa a resposta do controle na frente
            if (showBlend >= 1f || banner != showTarget) return false;
            // computador lento: troca de uma vez, em vez de prender a navegacao
            showBlend = dt > 0.12f ? 1f : Math.Min(1f, showBlend + dt / 0.5f);
            ClearBgCache();
            bgStamp++;
            return true;
        }

        static readonly float[] LampX = { 0.21f, 0.52f, 1.06f, 1.36f }; // em alturas de tela, fora da logo

        Shade ShowcaseShade()
        {
            if (showTo == null) { Game game = Current; showFrom = null; AimShowcase(game != null ? game.Banner : null); }
            float[] map = CurrentLight();
            float aspect = W / Math.Max(1f, H);
            return delegate(float x, float y, float[] c)
            {
                bool floor = y > StreetLine;
                float at = floor ? StreetLine - (y - StreetLine) * 4f : y; // o piso polido reflete a sala
                float fx = x / aspect * ShowW - 0.5f, fy = at * ShowH - 0.5f;
                int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
                float r = 0f, g = 0f, b = 0f, all = 0f;
                for (int j = -2; j <= 3; j++)
                    for (int i = -2; i <= 3; i++)
                    {
                        float dx = ix + i - fx, dy = iy + j - fy, k = Exp(-(dx * dx + dy * dy) * 0.55f);
                        int p = (Math.Max(0, Math.Min(ShowH - 1, iy + j)) * ShowW + Math.Max(0, Math.Min(ShowW - 1, ix + i))) * 3;
                        r += map[p] * k; g += map[p + 1] * k; b += map[p + 2] * k; all += k;
                    }
                r /= all; g /= all; b /= all;
                float light = 0.30f + 0.30f * Exp(-y * 2.6f);
                if (floor) light = 0.62f * (1f - (y - StreetLine) * 9f);
                else
                    foreach (float lamp in LampX)
                    {
                        float spread = (x - lamp) / (y + 0.035f) * 2.1f;
                        light += 0.62f * Exp(-spread * spread) * Exp(-y * 4.2f);
                    }
                Set(c, 7f + r * light, 8f + g * light, 11f + b * light);
            };
        }

        void DrawShowroom(Graphics g, float w, float h)
        {
            float u = h / 1080f, y = h * StreetLine;
            using (var line = new LinearGradientBrush(new RectangleF(-1f, 0, w + 2f, 10f), Color.Transparent, Color.Transparent, 0f))
            {
                var blend = new ColorBlend(3);
                blend.Positions = new float[] { 0f, 0.5f, 1f };
                blend.Colors = new Color[] { Color.FromArgb(20, 255, 255, 255), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(20, 255, 255, 255) };
                line.InterpolationColors = blend;
                g.FillRectangle(line, 0, y, w, Math.Max(1f, 1.4f * u));
            }
            // trilho no teto com os refletores
            using (var b = new SolidBrush(Color.FromArgb(16, 17, 21))) g.FillRectangle(b, 0, 0, w, 7f * u);
            using (var b = new SolidBrush(Color.FromArgb(46, 255, 255, 255))) g.FillRectangle(b, 0, 7f * u, w, Math.Max(1f, 1f * u));
            foreach (float lamp in LampX)
            {
                float x = lamp * h;
                using (var b = new SolidBrush(Color.FromArgb(5, 255, 255, 255)))
                    for (int k = 18; k >= 1; k--) g.FillEllipse(b, x - 2.6f * k * u, (24f - 1.3f * k) * u, 5.2f * k * u, 2.6f * k * u);
                using (var b = new LinearGradientBrush(new RectangleF(x - 14f * u, 0, 28f * u, 26f * u), Color.FromArgb(74, 78, 88), Color.FromArgb(22, 23, 28), 0f))
                    g.FillPolygon(b, new PointF[] { new PointF(x - 7f * u, 5f * u), new PointF(x + 7f * u, 5f * u), new PointF(x + 13f * u, 24f * u), new PointF(x - 13f * u, 24f * u) });
                using (var b = new SolidBrush(Color.FromArgb(255, 253, 246))) g.FillEllipse(b, x - 11.5f * u, 21.5f * u, 23f * u, 5f * u);
            }
        }
    }
}
