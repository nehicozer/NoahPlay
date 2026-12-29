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
        enum Scene { Aurora, Silk, Ocean, Neon, Mirage, Showcase }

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
            new Skin { Key = "oceano", Name = "Noah Oceano", Scene = Scene.Ocean, Radius = 20f,
                Primary = Color.FromArgb(104, 208, 255), Secondary = Color.FromArgb(62, 126, 255),
                PanelTop = Color.FromArgb(10, 42, 70), PanelBottom = Color.FromArgb(4, 16, 34), Dust = Color.FromArgb(196, 236, 255) },
            new Skin { Key = "neon", Name = "Noah Neon", Scene = Scene.Neon, Radius = 18f,
                Primary = Color.FromArgb(255, 84, 190), Secondary = Color.FromArgb(58, 214, 255),
                PanelTop = Color.FromArgb(31, 19, 60), PanelBottom = Color.FromArgb(11, 8, 28), Dust = Color.FromArgb(226, 206, 255) },
            new Skin { Key = "mirage", Name = "Assassin's Creed Mirage", Scene = Scene.Mirage, Radius = 14f,
                Primary = Color.FromArgb(240, 204, 134), Secondary = Color.FromArgb(196, 146, 82),
                PanelTop = Color.FromArgb(24, 37, 56), PanelBottom = Color.FromArgb(10, 16, 28), Dust = Color.FromArgb(255, 226, 170) },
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
                {
                    // painel grande: cor unica, porque degrade em contorno desse tamanho pesa a cada troca de jogo
                    if (r.Height > 300f * u) using (var pen = new Pen(A(Mix(Look.Primary, Color.White, 0.5f), 62), Math.Max(1f, 1.2f * u))) g.DrawPath(pen, p);
                    else using (var light = new LinearGradientBrush(box, A(Mix(Look.Primary, Color.White, 0.6f), 92), A(Look.Primary, 20), 90f))
                    using (var pen = new Pen(light, Math.Max(1f, 1.2f * u))) g.DrawPath(pen, p);
                }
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
            Shade shade;
            float dense = 270f;
            switch (Look.Scene)
            {
                case Scene.Aurora: shade = AuroraShade; break;
                case Scene.Silk: shade = SilkShade; break;
                case Scene.Ocean: shade = OceanShade; break;
                case Scene.Neon: shade = RibbonShade; break;
                case Scene.Mirage: shade = MirageShade; break;
                default: shade = ShowcaseShade(); dense = 135f; break;
            }
            FillShade(bmp, shade, Math.Max(1, (int)Math.Round(h / dense)));
            switch (Look.Scene)
            {
                case Scene.Aurora: DrawNorth(g, w, h); break;
                case Scene.Ocean: DrawSeabed(g, w, h); break;
                case Scene.Neon: DrawRibbons(g, w, h); break;
                case Scene.Mirage: DrawBaghdad(g, w, h); break;
                case Scene.Showcase: DrawShowroom(g, w, h); break;
            }
            DrawVisitor(g, bmp, h);
        }

        // Arraia e aguia ficam no canto de cima, onde o menu inicial tem a logo grande. O pedaco do
        // fundo sem elas e guardado, para o menu nao mostrar so as pontas das asas atras da logo.
        Bitmap visitorUnder;
        Point visitorAt;

        void DrawVisitor(Graphics g, Bitmap bmp, float h)
        {
            if (visitorUnder != null) { visitorUnder.Dispose(); visitorUnder = null; }
            if (Look.Scene != Scene.Ocean && Look.Scene != Scene.Mirage) return;
            float u = h / 1080f;
            Rectangle area = Rectangle.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height), new Rectangle((int)(60f * u), 0, (int)(440f * u), (int)(240f * u)));
            if (area.Width < 1 || area.Height < 1) return;
            visitorAt = area.Location;
            visitorUnder = bmp.Clone(area, PixelFormat.Format32bppPArgb);
            if (Look.Scene == Scene.Ocean) Manta(g, 300f * u, 66f * u, 92f * u, -9f, Color.FromArgb(4, 44, 74));
            else Eagle(g, 250f * u, 68f * u, 118f * u, -13f, Color.FromArgb(5, 11, 22));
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
    }
}
