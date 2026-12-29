// ============================================================
//  NOAH PLAY - paisagens das skins: fitas de neon, dunas e vitrine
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

        // ================= Deserto: dunas de areia clara no fim da tarde =================

        // cada linha: altura da crista, tamanho da onda, comprimento, deslocamento
        static readonly float[,] Ridges = {
            { 0.075f, 0.026f, 2.6f, 0.4f }, { 0.250f, 0.055f, 1.9f, 5.0f }, { 0.500f, 0.080f, 1.4f, 1.3f }, { 0.790f, 0.080f, 1.1f, 3.7f } };

        static float Ridge(int i, float x)
        {
            float t = x * Ridges[i, 2] + Ridges[i, 3];
            return Ridges[i, 0] - Ridges[i, 1] * (Sin(t + 0.5f * Sin(t)) + 0.3f * Sin(t * 2.1f + i * 1.7f));
        }

        static void DuneShade(float x, float y, float[] c)
        {
            float low = Clamp01(y / 0.12f), calm = (0.42f + 0.58f * Exp(-y * 1.9f)) * (1f - 0.32f * Exp(-x * x * 9f)); // mais calmo a esquerda, onde ha texto
            Set(c, 34f + 62f * low, 23f + 36f * low, 30f + 22f * low); // ceu
            for (int i = 0; i < 4; i++)
            {
                float d = y - Ridge(i, x), cover = Clamp01(d * 200f + 0.5f);
                if (cover <= 0f)
                {
                    float shade = 1f - 0.42f * Exp(d * 11f); // sombra da duna da frente no pe da de tras
                    c[0] *= shade; c[1] *= shade; c[2] *= shade;
                    continue;
                }
                d = Math.Max(0f, d);
                // a luz escorre pela encosta em curvas largas, como nas dobras da Rosa
                float q = x * (1.9f - 0.3f * i) + d * 2.8f + 0.34f * Fbm(x * 1.1f + i * 5f, y * 1.4f + i) + i * 1.37f;
                float fold = 0.5f + 0.5f * Sin(q * 3.6f + 1.4f * Sin(q * 1.7f + i));
                float soft = fold * fold * (3f - 2f * fold), shine = (float)Math.Pow(fold, 8.0), fall = Exp(-d * 3.6f);
                float lit = soft * (0.34f + 0.66f * fall) * calm, glint = shine * fall * calm, rim = Exp(-d * 60f) * (0.2f + 0.8f * soft) * calm;
                float r = 25f + 132f * lit + 236f * glint * 0.34f + 240f * rim * 0.20f;
                float g = 17f + 88f * lit + 184f * glint * 0.34f + 198f * rim * 0.20f;
                float b = 21f + 58f * lit + 128f * glint * 0.34f + 154f * rim * 0.20f;
                c[0] += (r - c[0]) * cover; c[1] += (g - c[1]) * cover; c[2] += (b - c[2]) * cover;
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
