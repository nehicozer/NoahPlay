// ============================================================
//  NOAH PLAY - skins: cores, cenario do fundo, formato e molduras
//  O cenario e calculado uma vez e guardado com o fundo; parado ou
//  navegando, uma skin custa o mesmo que qualquer outra.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;

namespace NoahPlay
{
    public partial class MainForm
    {
        enum Scene { Aurora, Silk, Neon, Mirage, Ocean, Showcase }

        class Skin
        {
            public string Key, Name;
            public Scene Scene;
            public Color Primary, Secondary;   // botao JOGAR, aba ativa, relogio, selecao
            public Color PanelTop, PanelBottom; // painel do jogo e faixa "continuar jogando"
            public Color Dust;                 // pontinhos que brilham no fundo
            public float Radius;               // quanto os cartoes sao arredondados
        }

        static readonly Skin[] Skins = {
            new Skin { Key = "verde", Name = "Noah Verde", Scene = Scene.Aurora, Radius = 16f,
                Primary = Color.FromArgb(72, 240, 168), Secondary = Color.FromArgb(32, 184, 176),
                PanelTop = Color.FromArgb(14, 40, 41), PanelBottom = Color.FromArgb(5, 17, 20), Dust = Color.FromArgb(206, 255, 236) },
            new Skin { Key = "rosa", Name = "Noah Rosa", Scene = Scene.Silk, Radius = 26f,
                Primary = Color.FromArgb(255, 158, 182), Secondary = Color.FromArgb(236, 180, 142),
                PanelTop = Color.FromArgb(52, 22, 40), PanelBottom = Color.FromArgb(24, 9, 20), Dust = Color.FromArgb(255, 222, 214) },
            new Skin { Key = "neon", Name = "Noah Neon", Scene = Scene.Neon, Radius = 18f,
                Primary = Color.FromArgb(255, 84, 190), Secondary = Color.FromArgb(58, 214, 255),
                PanelTop = Color.FromArgb(31, 19, 60), PanelBottom = Color.FromArgb(11, 8, 28), Dust = Color.FromArgb(226, 206, 255) },
            new Skin { Key = "mirage", Name = "Assassin's Creed Mirage", Scene = Scene.Mirage, Radius = 14f,
                Primary = Color.FromArgb(240, 204, 134), Secondary = Color.FromArgb(196, 146, 82),
                PanelTop = Color.FromArgb(24, 37, 56), PanelBottom = Color.FromArgb(10, 16, 28), Dust = Color.FromArgb(255, 226, 170) },
            new Skin { Key = "oceano", Name = "Noah Oceano", Scene = Scene.Ocean, Radius = 20f,
                Primary = Color.FromArgb(104, 208, 255), Secondary = Color.FromArgb(62, 126, 255),
                PanelTop = Color.FromArgb(10, 42, 70), PanelBottom = Color.FromArgb(4, 16, 34), Dust = Color.FromArgb(196, 236, 255) },
            new Skin { Key = "vitrine", Name = "Noah Vitrine", Scene = Scene.Showcase, Radius = 18f,
                Primary = Color.FromArgb(246, 248, 252), Secondary = Color.FromArgb(190, 202, 220),
                PanelTop = Color.FromArgb(34, 36, 42), PanelBottom = Color.FromArgb(14, 15, 19), Dust = Color.FromArgb(255, 255, 255) }
        };
        static readonly string[] SkinNames = Array.ConvertAll(Skins, delegate(Skin s) { return s.Name; });
        static readonly string[] SkinKeys = Array.ConvertAll(Skins, delegate(Skin s) { return s.Key; });
        static Skin Look = Skins[0];
        static Color CardTop = Skins[0].PanelTop, CardBot = Skins[0].PanelBottom;

        // ================= formato dos cartoes =================

        static GraphicsPath CardShape(RectangleF r, float u) { return CardShape(r, u, 0f); }

        // o mesmo formato, recuado para dentro (inset) sem engordar os cantos
        static GraphicsPath CardShape(RectangleF r, float u, float inset)
        {
            r.Inflate(-inset, -inset);
            if (Look.Scene != Scene.Mirage) return Round(r, Math.Max(1f, Look.Radius * u - inset));
            float c = Look.Radius * u; // cantos cortados, como uma placa de metal
            var p = new GraphicsPath();
            p.AddPolygon(new PointF[] {
                new PointF(r.Left + c, r.Top), new PointF(r.Right - c, r.Top), new PointF(r.Right, r.Top + c), new PointF(r.Right, r.Bottom - c),
                new PointF(r.Right - c, r.Bottom), new PointF(r.Left + c, r.Bottom), new PointF(r.Left, r.Bottom - c), new PointF(r.Left, r.Top + c) });
            return p;
        }

        // luz em volta do que esta selecionado, desenhada antes do cartao
        static void DrawSelectionGlow(Graphics g, RectangleF r, float u)
        {
            const int Steps = 7;
            int strength = Look.Scene == Scene.Neon ? 17 : 11;
            for (int k = Steps; k >= 1; k--)
            {
                float grow = 1.5f * u * k;
                Color c = Look.Scene == Scene.Neon && k % 2 == 0 ? Look.Secondary : Look.Primary;
                using (var p = Round(RectangleF.Inflate(r, grow, grow), Look.Radius * u + grow))
                using (var b = new SolidBrush(A(c, strength))) g.FillPath(b, p);
            }
        }

        // contorno: parado, um fio de luz que vem de cima; selecionado, a moldura da skin
        static void DrawCardEdge(Graphics g, RectangleF r, float u, bool on)
        {
            RectangleF box = RectangleF.Inflate(r, 3f, 3f);
            if (!on)
            {
                using (var p = CardShape(r, u, 0.5f))
                using (var light = new LinearGradientBrush(box, A(Mix(Look.Primary, Color.White, 0.6f), 92), A(Look.Primary, 20), 90f))
                using (var pen = new Pen(light, Math.Max(1f, 1.2f * u))) g.DrawPath(pen, p);
                return;
            }
            using (var dark = CardShape(r, u, 3.6f * u))
            using (var pen = new Pen(Color.FromArgb(120, 0, 0, 0), Math.Max(1f, 1.6f * u))) g.DrawPath(pen, dark);
            using (var p = CardShape(r, u, 1.4f * u))
            {
                if (Look.Scene == Scene.Neon)
                {
                    float[] widths = { 9f, 5f }; int[] alphas = { 60, 150 };
                    for (int k = 0; k < 2; k++)
                        using (var glow = new LinearGradientBrush(box, A(Look.Primary, alphas[k]), A(Look.Secondary, alphas[k]), 25f))
                        using (var pen = new Pen(glow, widths[k] * u)) g.DrawPath(pen, p);
                    using (var core = new LinearGradientBrush(box, Mix(Look.Primary, Color.White, 0.72f), Mix(Look.Secondary, Color.White, 0.72f), 25f))
                    using (var pen = new Pen(core, 2.2f * u)) g.DrawPath(pen, p);
                    return;
                }
                using (var metal = new LinearGradientBrush(box, Color.White, Color.White, 60f))
                {
                    // a caneta copia o pincel ao nascer: as cores precisam estar prontas antes
                    var blend = new ColorBlend(4);
                    blend.Positions = new float[] { 0f, 0.35f, 0.7f, 1f };
                    blend.Colors = new Color[] { Mix(Look.Primary, Color.White, 0.7f), Look.Primary, Look.Secondary, Mix(Look.Primary, Color.White, 0.4f) };
                    metal.InterpolationColors = blend;
                    using (var pen = new Pen(metal, 3.4f * u)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, p); }
                }
            }
            if (Look.Scene == Scene.Mirage) DrawGoldInlay(g, r, u);
        }

        // Mirage: segundo fio dourado e losangos no meio dos lados
        static void DrawGoldInlay(Graphics g, RectangleF r, float u)
        {
            using (var p = CardShape(r, u, 6.5f * u))
            using (var pen = new Pen(A(Look.Primary, 120), Math.Max(1f, 1f * u))) g.DrawPath(pen, p);
            float cx = r.X + r.Width / 2f, d = 6.5f * u;
            foreach (float cy in new float[] { r.Top + 1.4f * u, r.Bottom - 1.4f * u })
            {
                var gem = new PointF[] { new PointF(cx - d * 1.7f, cy), new PointF(cx, cy - d), new PointF(cx + d * 1.7f, cy), new PointF(cx, cy + d) };
                using (var b = new SolidBrush(Color.FromArgb(18, 24, 36))) g.FillPolygon(b, gem);
                using (var pen = new Pen(Mix(Look.Primary, Color.White, 0.25f), Math.Max(1f, 1.6f * u))) g.DrawPolygon(pen, gem);
            }
        }

        // ================= cenario do fundo =================

        // recebe a posicao (x de 0 ate a proporcao da tela, y de 0 a 1) e devolve a cor de 0 a 255
        delegate void Shade(float x, float y, float[] rgb);

        void DrawSkinScene(Graphics g, Bitmap bmp, float w, float h)
        {
            Shade shade; int step = Math.Max(1, (int)Math.Round(h / 270f));
            switch (Look.Scene)
            {
                case Scene.Aurora: shade = AuroraShade; break;
                case Scene.Silk: shade = SilkShade; break;
                case Scene.Neon: shade = NeonShade; break;
                case Scene.Mirage: shade = MirageShade; break;
                case Scene.Ocean: shade = OceanShade; break;
                default: shade = ShowcaseShade(); break;
            }
            FillShade(bmp, shade, step);
            if (Look.Scene == Scene.Neon) DrawTubes(g, w, h);
            else if (Look.Scene == Scene.Mirage) DrawLattice(g, w, h);
        }

        // Calcula poucos pontos e liga um ao outro. O granulado de 1 nivel evita as faixas que a
        // transmissao para a TV costuma mostrar em fundo escuro.
        static void FillShade(Bitmap bmp, Shade shade, int step)
        {
            int w = bmp.Width, h = bmp.Height, gw = w / step + 2, gh = h / step + 2;
            var grid = new float[gw * gh * 3];
            Parallel.For(0, gh, delegate(int j)
            {
                var c = new float[3];
                for (int i = 0; i < gw; i++)
                {
                    shade(i * step / (float)h, j * step / (float)h, c);
                    int k = (j * gw + i) * 3;
                    grid[k] = c[0]; grid[k + 1] = c[1]; grid[k + 2] = c[2];
                }
            });
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = data.Stride; IntPtr start = data.Scan0;
                Parallel.For(0, h, delegate(int y)
                {
                    var row = new byte[w * 4];
                    int j = y / step; float fy = (y - j * step) / (float)step;
                    uint seed = (uint)(y * 7919 + 13) * 2654435761u;
                    for (int x = 0; x < w; x++)
                    {
                        int i = x / step; float fx = (x - i * step) / (float)step;
                        int a = (j * gw + i) * 3, b = a + gw * 3;
                        seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                        float grain = ((seed & 255) + ((seed >> 8) & 255)) / 255f - 0.5f;
                        for (int k = 0; k < 3; k++)
                        {
                            float top = grid[a + k] + (grid[a + 3 + k] - grid[a + k]) * fx;
                            float low = grid[b + k] + (grid[b + 3 + k] - grid[b + k]) * fx;
                            float v = top + (low - top) * fy + grain;
                            row[x * 4 + 2 - k] = (byte)(v < 0f ? 0f : (v > 255f ? 255f : v));
                        }
                        row[x * 4 + 3] = 255;
                    }
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, new IntPtr(start.ToInt64() + (long)y * stride), row.Length);
                });
            }
            finally { bmp.UnlockBits(data); }
        }

        static float Hash(int x, int y)
        {
            uint n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777215f;
        }

        static float Noise(float x, float y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        static float Fbm(float x, float y) { return Noise(x, y) * 0.55f + Noise(x * 2.1f + 7f, y * 2.1f + 3f) * 0.3f + Noise(x * 4.3f + 1f, y * 4.3f + 9f) * 0.15f; }
        static float Exp(float v) { return (float)Math.Exp(v); }
        static float Sin(float v) { return (float)Math.Sin(v); }

        static void Set(float[] c, float r, float g, float b) { c[0] = r; c[1] = g; c[2] = b; }
        static void Add(float[] c, float r, float g, float b, float k) { c[0] += r * k; c[1] += g * k; c[2] += b * k; }

        // Verde: cortinas de aurora no topo, com raios finos subindo da borda
        static void AuroraShade(float x, float y, float[] c)
        {
            Set(c, 3f + 2f * y, 13f + 7f * y, 19f + 6f * y);
            for (int i = 0; i < 3; i++)
            {
                float edge = 0.115f + i * 0.045f + 0.05f * Sin(x * (2.3f - i * 0.5f) + i * 2.2f + 0.6f) + 0.05f * (Fbm(x * 2.2f + i * 11f, 4f) - 0.5f);
                float d = edge - y;
                float body = d > 0f ? Exp(-d * (6.5f + i * 3f)) * Math.Min(1f, 0.35f + d * 30f) : 0.35f * Exp(d * 34f);
                float at = x * 17f + 7f * Noise(x * 2.5f, i * 5f);
                float rays = 0.18f + 0.85f * Noise(at, y * 1.1f + i * 9f) + 0.45f * Noise(at * 2.7f, i * 4f + 1f);
                float along = 0.25f + 0.95f * Noise(x * 1.7f + i * 5.3f + 2f, i * 3f);
                float k = body * rays * along * (1f - i * 0.22f);
                float up = Clamp01(d * 6.5f);
                Add(c, 24f + 66f * up, 196f - 96f * up, 128f + 36f * up, k * 0.8f);
            }
            // a luz da aurora cai de leve sobre o resto da tela
            Add(c, 6f, 58f, 50f, 0.42f * Exp(-y * 2.1f) * (0.5f + 0.7f * Noise(x * 1.4f, y * 1.4f)));
        }

        // Rosa: dobras de seda vinho com brilho de ouro rose
        static void SilkShade(float x, float y, float[] c)
        {
            float q = x * 0.55f + y * 1.15f + 0.42f * Fbm(x * 0.9f + 2f, y * 1.3f + 5f);
            float fold = 0.5f + 0.5f * Sin(q * 11f + 2.1f * Sin(q * 3.1f + 0.8f) + 1.6f * Noise(x * 1.1f, y * 2f));
            float soft = fold * fold * (3f - 2f * fold), shine = (float)Math.Pow(fold, 9.0);
            float calm = 0.38f + 0.62f * Exp(-y * 2.4f);
            Set(c, 24f, 8f, 18f);
            Add(c, 96f, 26f, 58f, soft * 0.72f * calm);
            Add(c, 214f, 132f, 126f, shine * 0.42f * calm);
        }

        // Neon: rua a noite, luz rosa de um lado, ciano do outro e o chao molhado refletindo
        static void NeonShade(float x, float y, float[] c)
        {
            Set(c, 11f, 7f, 27f);
            float haze = 0.6f + 0.6f * Fbm(x * 1.6f, y * 2.4f);
            Add(c, 176f, 28f, 132f, 0.44f * Exp(-((x - 0.25f) * (x - 0.25f) * 2.4f + (y - 0.05f) * (y - 0.05f) * 12f)) * haze);
            Add(c, 16f, 118f, 186f, 0.46f * Exp(-((x - 1.6f) * (x - 1.6f) * 3.2f + (y - 0.08f) * (y - 0.08f) * 9f)) * haze);
            float floor = Clamp01((y - 0.86f) * 7f);
            float streak = 0.35f + 0.9f * Noise(x * 14f, y * 2.5f);
            Add(c, 168f, 24f, 124f, 0.34f * floor * streak * Exp(-(x - 0.35f) * (x - 0.35f) * 3f));
            Add(c, 12f, 116f, 176f, 0.36f * floor * streak * Exp(-(x - 1.45f) * (x - 1.45f) * 3f));
        }

        // Mirage: noite azul de Bagda com a luz quente de uma lanterna atras da logo
        static void MirageShade(float x, float y, float[] c)
        {
            float dx = x - 0.889f, dy = y - 0.03f;
            Set(c, 9f + 5f * y, 17f + 5f * y, 31f + 3f * y);
            Add(c, 176f, 112f, 46f, 0.52f * Exp(-(dx * dx * 5f + dy * dy * 26f)));
            Add(c, 70f, 52f, 34f, 0.30f * Exp(-(dx * dx * 0.9f + dy * dy * 7f)));
        }

        // Oceano: luz do sol vista de dentro da agua
        static void OceanShade(float x, float y, float[] c)
        {
            float deep = Exp(-y * 3.1f);
            Set(c, 2f + 4f * deep, 12f + 46f * deep, 28f + 74f * deep);
            // feixes de sol descendo
            float beam = Noise((x - 0.7f) / (y + 0.55f) * 6f + 20f, 1.5f), fine = Noise((x - 0.7f) / (y + 0.55f) * 17f + 40f, 7f);
            Add(c, 34f, 138f, 190f, Clamp01(beam * beam * 0.8f + fine * 0.25f - 0.2f) * 0.8f * Exp(-y * 2.2f));
            Add(c, 70f, 190f, 220f, 0.30f * Exp(-y * 16f) * (0.4f + Noise(x * 5f, 3f)));
        }

        // Vitrine: a capa do jogo selecionado, bem desfocada, vira a luz da sala
        Shade ShowcaseShade()
        {
            const int Tw = 16, Th = 9;
            var map = new float[Tw * Th * 3];
            Game game = Current;
            Bitmap banner = game != null ? game.Banner : null;
            if (banner != null)
                using (var tiny = new Bitmap(Tw, Th, PixelFormat.Format32bppPArgb))
                {
                    using (var mid = new Bitmap(Tw * 8, Th * 8, PixelFormat.Format32bppPArgb))
                    {
                        using (Graphics g = Graphics.FromImage(mid)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; Cover(g, banner, new RectangleF(0, 0, mid.Width, mid.Height)); }
                        ShrinkInto(mid, tiny, 8);
                    }
                    for (int j = 0; j < Th; j++)
                        for (int i = 0; i < Tw; i++)
                        {
                            Color p = tiny.GetPixel(i, j);
                            float grey = p.R * 0.3f + p.G * 0.59f + p.B * 0.11f, tame = 150f / Math.Max(150f, grey + 60f);
                            int k = (j * Tw + i) * 3;
                            map[k] = (grey + (p.R - grey) * 1.25f) * tame; map[k + 1] = (grey + (p.G - grey) * 1.25f) * tame; map[k + 2] = (grey + (p.B - grey) * 1.25f) * tame;
                        }
                }
            float aspect = W / Math.Max(1f, H);
            // o painel acompanha a cor da capa
            float ar = 0f, ag = 0f, ab = 0f;
            for (int k = 0; k < map.Length; k += 3) { ar += map[k]; ag += map[k + 1]; ab += map[k + 2]; }
            float share = 3f / map.Length;
            // capa escura ganha luz, capa clara perde: o fundo fica sempre na mesma medida
            float boost = Math.Max(0.75f, Math.Min(2.0f, 84f / Math.Max(20f, (ar * 0.3f + ag * 0.59f + ab * 0.11f) * share)));
            Color tone = Color.FromArgb((int)Math.Max(0f, Math.Min(255f, ar * share * boost)), (int)Math.Max(0f, Math.Min(255f, ag * share * boost)), (int)Math.Max(0f, Math.Min(255f, ab * share * boost)));
            CardTop = Mix(Look.PanelTop, tone, 0.3f); CardBot = Mix(Look.PanelBottom, tone, 0.1f);
            return delegate(float x, float y, float[] c)
            {
                float fx = x / aspect * Tw - 0.5f, fy = y * Th - 0.5f;
                int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
                float r = 0f, g = 0f, b = 0f, all = 0f;
                for (int j = -2; j <= 3; j++)
                    for (int i = -2; i <= 3; i++)
                    {
                        float dx = ix + i - fx, dy = iy + j - fy, k = Exp(-(dx * dx + dy * dy) * 0.55f);
                        int at = (Math.Max(0, Math.Min(Th - 1, iy + j)) * Tw + Math.Max(0, Math.Min(Tw - 1, ix + i))) * 3;
                        r += map[at] * k; g += map[at + 1] * k; b += map[at + 2] * k; all += k;
                    }
                float light = boost * (0.34f + 0.46f * Exp(-y * 2.6f)) / all;
                Set(c, 7f + r * light, 8f + g * light, 11f + b * light);
            };
        }

        // tubos de neon na parte vazia do topo
        void DrawTubes(Graphics g, float w, float h)
        {
            float u = h / 1080f;
            DrawTube(g, new PointF[] { new PointF(-20f * u, 78f * u), new PointF(330f * u, 78f * u), new PointF(520f * u, 78f * u), new PointF(600f * u, -30f * u) }, Look.Primary, u);
            DrawTube(g, new PointF[] { new PointF(-20f * u, 100f * u), new PointF(360f * u, 100f * u), new PointF(570f * u, 100f * u), new PointF(655f * u, -30f * u) }, Look.Secondary, u);
        }

        static void DrawTube(Graphics g, PointF[] p, Color c, float u)
        {
            using (var path = new GraphicsPath())
            {
                path.AddLine(p[0], p[1]);
                path.AddBezier(p[1], p[2], p[2], p[3]);
                for (float width = 46f; width > 7f; width *= 0.78f)
                    using (var pen = new Pen(A(c, 11), width * u)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
                using (var pen = new Pen(A(c, 235), 6.5f * u)) g.DrawPath(pen, path);
                using (var pen = new Pen(Mix(c, Color.White, 0.78f), 2.6f * u)) g.DrawPath(pen, path);
            }
        }

        // trelica de estrelas de oito pontas, acesa pela lanterna; cada risco tem sombra para parecer talhado
        void DrawLattice(Graphics g, float w, float h)
        {
            float u = h / 1080f, R = 46f * u, cell = R * 2f;
            float cx = w / 2f, cy = 72f * u;
            int cols = (int)(w / 2f / cell) + 2, rows = (int)(h / cell) + 2;
            for (int pass = 0; pass < 2; pass++)
                for (int j = -1; j < rows; j++)
                    for (int i = -cols; i <= cols; i++)
                    {
                        float x = cx + i * cell, y = cy + j * cell;
                        float dx = (x - cx) / h, dy = (y - cy) / h;
                        float lit = 0.16f + 0.84f * Exp(-(dx * dx * 2.6f + dy * dy * 22f));
                        float off = pass == 0 ? 1.6f * u : 0f;
                        Color c = pass == 0 ? Color.FromArgb((int)(150 * lit), 0, 0, 0) : A(Mix(Look.Secondary, Look.Primary, lit), (int)(150 * lit));
                        using (var pen = new Pen(c, Math.Max(1f, 1.5f * u)))
                        {
                            pen.LineJoin = LineJoin.Round;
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
    }
}
