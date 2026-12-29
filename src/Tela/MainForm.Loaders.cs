// ============================================================
//  NOAH PLAY - carregamentos animados (abertura do app e de jogos)
//  Quatro modelos nas cores da skin. Os brilhos sao imagens
//  prontas em cache: cada quadro so mexe na area do carregamento.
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
        const int LoaderEnergy = 0, LoaderSteps = 1, LoaderBlocks = 2, LoaderCover = 3;
        int loaderModel = LoaderEnergy;

        static readonly string[] LaunchStepNames = { "Pedido", "Iniciador", "Jogo", "Janela", "Pronto" };
        static readonly float[] SplashStops = { 0.04f, 0.45f, 1.00f };
        static readonly string[] SplashStepNames = { "Jogos", "Capas", "Pronto" };

        // valor mostrado: persegue o real com suavidade, sem saltos entre etapas
        float loaderShown, loaderLast = -1f, loaderDoneAt = -1f;
        readonly float[] loaderStepAt = new float[5];

        void ResetLoader()
        {
            loaderShown = 0f; loaderLast = -1f; loaderDoneAt = -1f;
            for (int i = 0; i < loaderStepAt.Length; i++) loaderStepAt[i] = -1f;
        }

        object loaderFor;   // o que esta carregando: outro alvo recomeca do zero

        void StepLoader(object owner, float target, float[] stops)
        {
            if (loaderFor != owner) { loaderFor = owner; ResetLoader(); }
            float dt = loaderLast < 0f ? 0f : Math.Min(0.1f, Math.Max(0f, time - loaderLast));
            loaderLast = time;
            float speed = target >= 1f ? 10f : 7f;
            loaderShown += (Clamp01(target) - loaderShown) * (1f - (float)Math.Exp(-speed * dt));
            if (target >= 1f && loaderShown > 0.996f) loaderShown = 1f;
            for (int i = 0; i < stops.Length; i++)
                if (loaderStepAt[i] < 0f && loaderShown >= stops[i] - 0.004f) loaderStepAt[i] = time;
            if (loaderShown >= 1f && loaderDoneAt < 0f) loaderDoneAt = time;
        }

        // 0 a 1 durante o brilho de "pronto"; -1 fora dele
        float DonePulse(float seconds)
        {
            if (loaderDoneAt < 0f) return -1f;
            float f = (time - loaderDoneAt) / seconds;
            return f >= 1f ? -1f : f;
        }

        // abertura do app: metade pelo tempo minimo da tela, metade pelas capas ja lidas
        float SplashProgress()
        {
            float clock = Clamp01((float)(DateTime.Now - appStart).TotalSeconds / (SplashMinSeconds - 0.9f));
            if (allGames.Count == 0) return scanning ? 0.4f * clock : clock;
            int ready = 0;
            foreach (Game x in allGames) if (x.Banner != null) ready++;
            float art = scanning || artLoading ? 0.45f + 0.5f * ready / allGames.Count : 1f;
            return Math.Min(clock, Math.Max(art, splashArt.Count > 0 ? clock : 0f));
        }

        static float EaseOut(float t) { t = 1f - Clamp01(t); return 1f - t * t * t; }
        static float Frac(float v) { return v - (float)Math.Floor(v); }
        static float Noise(int i, int n) { return Frac((float)Math.Sin(i * 12.9898 + n * 78.233) * 43758.547f); }

        // ================= brilhos prontos =================

        readonly Dictionary<int, Bitmap> glowCache = new Dictionary<int, Bitmap>();

        void Glow(Graphics g, float x, float y, float rx, float ry, Color c, float strength)
        {
            int level = (int)Math.Round(Clamp01(strength) * 15f);
            if (level == 0 || rx < 1f || ry < 1f) return;
            int key = (level << 24) | (c.ToArgb() & 0xFFFFFF);
            Bitmap b;
            if (!glowCache.TryGetValue(key, out b))
            {
                if (glowCache.Count > 160)
                {
                    foreach (Bitmap old in glowCache.Values) old.Dispose();
                    glowCache.Clear();
                }
                b = MakeGlow(c, level / 15f);
                glowCache[key] = b;
            }
            InterpolationMode before = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(b, x - rx, y - ry, rx * 2f, ry * 2f);
            g.InterpolationMode = before;
        }

        static Bitmap MakeGlow(Color c, float strength)
        {
            const int S = 96;
            var b = new Bitmap(S, S, PixelFormat.Format32bppPArgb);
            var data = b.LockBits(new Rectangle(0, 0, S, S), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var px = new byte[data.Stride * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f;
                    float d = 1f - (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d <= 0f) continue;
                    float a = d * d * (0.55f + 0.45f * d) * strength;
                    int i = y * data.Stride + x * 4;
                    px[i] = (byte)(c.B * a); px[i + 1] = (byte)(c.G * a); px[i + 2] = (byte)(c.R * a); px[i + 3] = (byte)(255f * a);
                }
            System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            b.UnlockBits(data);
            return b;
        }

        // canaleta afundada: sombra por dentro em cima, fio de luz embaixo
        static void Groove(Graphics g, RectangleF r, float k)
        {
            float rad = r.Height / 2f;
            using (var p = Round(new RectangleF(r.X, r.Y + 1.6f * k, r.Width, r.Height), rad))
            using (var b = new SolidBrush(Color.FromArgb(58, 255, 255, 255))) g.FillPath(b, p);
            using (var p = Round(r, rad)) FillShape(g, p, Color.FromArgb(255, 3, 7, 15), Color.FromArgb(255, 27, 37, 56));
        }

        void DrawLoader(Graphics g, RectangleF r, float[] stops, string[] names, float k)
        {
            if (loaderModel == LoaderSteps) DrawSteps(g, r, stops, names, k);
            else if (loaderModel == LoaderBlocks) DrawBlocks(g, r, k);
            else DrawEnergy(g, r, k);
        }

        // ================= 1. energia =================

        void DrawEnergy(Graphics g, RectangleF area, float k)
        {
            float h = 18f * k, cy = area.Y + area.Height / 2f;
            var r = new RectangleF(area.X, cy - h / 2f, area.Width, h);
            float done = DonePulse(0.9f), t = time;
            float w = Math.Max(h, r.Width * loaderShown), tip = r.X + w - h / 2f;
            Color hot = Mix(Accent1, Color.White, 0.72f);

            // luz que a barra joga em volta
            Glow(g, r.X + w / 2f, cy + 5f * k, w / 2f + 46f * k, 40f * k, Accent1, 0.42f + (done >= 0f ? 0.5f * (1f - done) : 0f));
            Groove(g, RectangleF.Inflate(r, 3f * k, 3f * k), k);

            var fill = new RectangleF(r.X, r.Y, w, h);
            using (var path = Round(fill, h / 2f))
            {
                using (var b = new LinearGradientBrush(new RectangleF(r.X - 1f, r.Y, w + 2f, h), Mix(Accent2, Color.Black, 0.35f), Accent1, 0f))
                    g.FillPath(b, path);
                GraphicsState st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                // correnteza: faixas inclinadas que aceleram em direcao a ponta
                float step = 58f * k, run = Frac(t * 1.15f) * step;
                using (var b = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                    for (float x = r.X - step + run; x < r.X + w; x += step)
                        g.FillPolygon(b, new PointF[] { new PointF(x + h, r.Y), new PointF(x + h + 20f * k, r.Y), new PointF(x + 20f * k, r.Bottom), new PointF(x, r.Bottom) });
                // onda de luz longa
                float sweep = r.X - 160f * k + Frac(t * 0.42f) * (w + 320f * k);
                Glow(g, sweep, cy, 150f * k, 26f * k, Color.White, 0.6f);
                Glow(g, tip, cy, 95f * k, 26f * k, hot, 1f);
                // volume: brilho em cima, sombra embaixo
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1f, w, h * 0.5f + 1f), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(18, 255, 255, 255), 90f))
                    g.FillRectangle(b, r.X, r.Y, w, h * 0.46f);
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y + h * 0.55f - 1f, w, h * 0.45f + 2f), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(105, 0, 0, 0), 90f))
                    g.FillRectangle(b, r.X, r.Y + h * 0.55f, w, h * 0.45f);
                if (done >= 0f)
                    using (var b = new SolidBrush(Color.FromArgb((int)(190f * (1f - done) * (1f - done)), 255, 255, 255))) g.FillRectangle(b, fill);
                g.Restore(st);
            }

            // ponta incandescente
            float beat = 0.5f + 0.5f * (float)Math.Sin(t * 7f);
            if (loaderDoneAt < 0f)
            {
                Glow(g, tip, cy, (44f + 8f * beat) * k, (44f + 8f * beat) * k, Accent1, 0.85f);
                Glow(g, tip, cy, 20f * k, 20f * k, Color.White, 1f);
            }
            // faiscas que se soltam da ponta
            for (int i = 0; i < 16; i++)
            {
                float life = t * (0.75f + 0.5f * Noise(i, 1)) + Noise(i, 2);
                int turn = (int)life; life = Frac(life);
                float away = EaseOut(life) * (50f + 95f * Noise(i, turn + 3)) * k;
                float up = (Noise(i, turn + 5) - 0.5f) * 2f;
                float x = tip - away, y = cy + up * (9f + 26f * life) * k - 10f * life * k;
                if (loaderDoneAt >= 0f || x < r.X) continue;
                float size = (5.5f + 4f * Noise(i, turn + 7)) * k * (1f - 0.5f * life);
                Glow(g, x, y, size, size, i % 3 == 0 ? Color.White : hot, 1f - life);
            }
            if (done >= 0f)
                Glow(g, r.X + r.Width / 2f, cy, r.Width * (0.5f + 0.16f * EaseOut(done)), (30f + 70f * EaseOut(done)) * k, hot, 0.8f * (1f - done));
        }

        // ================= 2. etapas =================

        // posicao na trilha com as etapas igualmente espacadas
        static float StepPosition(float p, float[] stops)
        {
            if (p <= stops[0]) return 0f;
            for (int i = 1; i < stops.Length; i++)
                if (p <= stops[i]) return (i - 1 + (p - stops[i - 1]) / (stops[i] - stops[i - 1])) / (stops.Length - 1);
            return 1f;
        }

        void DrawSteps(Graphics g, RectangleF area, float[] stops, string[] names, float k)
        {
            float cy = area.Y + area.Height / 2f - 16f * k, h = 8f * k, orb = 21f * k, t = time;
            var r = new RectangleF(area.X + orb, cy - h / 2f, area.Width - orb * 2f, h);
            int last = stops.Length - 1;
            float pos = StepPosition(loaderShown, stops), w = r.Width * pos;
            Color hot = Mix(Accent1, Color.White, 0.72f);

            Groove(g, RectangleF.Inflate(r, 0f, 2f * k), k);
            if (w > h)
            {
                Glow(g, r.X + w / 2f, cy, w / 2f + 20f * k, 24f * k, Accent1, 0.45f);
                using (var path = Round(new RectangleF(r.X, r.Y, w, h), h / 2f))
                {
                    using (var b = new LinearGradientBrush(new RectangleF(r.X - 1f, r.Y, w + 2f, h), Accent2, Accent1, 0f)) g.FillPath(b, path);
                    GraphicsState st = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    using (var b = new SolidBrush(Color.FromArgb(80, 255, 255, 255))) g.FillRectangle(b, r.X, r.Y, w, h * 0.36f);
                    // pulsos de luz viajando ate a etapa atual
                    for (int i = 0; i < 3; i++) Glow(g, r.X + Frac(t * 0.55f + i / 3f) * w, cy, 42f * k, 12f * k, Color.White, 1f);
                    g.Restore(st);
                }
                if (loaderDoneAt < 0f) { Glow(g, r.X + w, cy, 24f * k, 24f * k, Accent1, 0.9f); Glow(g, r.X + w, cy, 11f * k, 11f * k, Color.White, 1f); }
            }

            int current = 0;
            for (int i = 0; i <= last; i++) if (loaderStepAt[i] >= 0f) current = i;
            for (int i = 0; i <= last; i++)
            {
                float x = r.X + r.Width * i / last;
                bool on = loaderStepAt[i] >= 0f;
                float age = on ? time - loaderStepAt[i] : 0f;
                // salto elastico ao chegar
                float pop = on ? 1f + 0.42f * (float)(Math.Exp(-6.5 * age) * Math.Cos(age * 13.0)) : 1f;
                float rad = (on ? orb : orb * 0.72f) * pop * (on ? EaseOut(age * 5f) * 0.28f + 0.72f : 1f);
                if (on && age < 0.8f)
                {
                    float f = EaseOut(age / 0.8f);
                    using (var pen = new Pen(A(hot, (int)(210f * (1f - f))), (4.5f - 3.5f * f) * k)) g.DrawEllipse(pen, x - orb - 34f * f * k, cy - orb - 34f * f * k, 2f * (orb + 34f * f * k), 2f * (orb + 34f * f * k));
                    Glow(g, x, cy, (50f + 45f * f) * k, (50f + 45f * f) * k, hot, 0.9f * (1f - f));
                }
                if (on) Glow(g, x, cy, 46f * k, 46f * k, Accent1, i == current ? 0.62f + 0.14f * (float)Math.Sin(t * 5f) : 0.4f);
                DrawOrb(g, x, cy, rad, on, k);
                if (on) DrawTick(g, x, cy, orb * 0.46f, Clamp01((age - 0.08f) / 0.28f), k);
                // a proxima etapa e procurada por um anel girando
                if (i == current + 1 && loaderDoneAt < 0f)
                    using (var pen = new Pen(Accent1, 3f * k))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        float ring = orb * 1.02f, a = t * 260f % 360f;
                        g.DrawArc(pen, x - ring, cy - ring, ring * 2f, ring * 2f, a, 95f);
                        g.DrawArc(pen, x - ring, cy - ring, ring * 2f, ring * 2f, a + 180f, 95f);
                    }
                Color ink = on ? FooterColor : Color.FromArgb(150, 162, 188);
                DrawFooterText(g, names[i], FooterFont(Math.Max(10f, 17f * k)), ink, new RectangleF(x - 80f * k, cy + orb + 8f * k, 160f * k, 26f * k), StringAlignment.Center);
            }
        }

        // esfera com volume: borda clara, corpo em degrade e reflexo
        void DrawOrb(Graphics g, float x, float y, float rad, bool on, float k)
        {
            Color rimTop = on ? Mix(Accent1, Color.White, 0.75f) : Color.FromArgb(108, 124, 158), rimLow = on ? Mix(Accent1, Color.Black, 0.25f) : Color.FromArgb(38, 48, 70);
            Color top = on ? Mix(Accent1, Color.White, 0.18f) : Color.FromArgb(38, 48, 72), low = on ? Mix(Accent1, Color.Black, 0.52f) : Color.FromArgb(14, 20, 34);
            using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillEllipse(b, x - rad, y - rad + 3f * k, rad * 2f, rad * 2f);
            var o = new RectangleF(x - rad, y - rad, rad * 2f, rad * 2f);
            using (var p = Round(o, rad)) FillShape(g, p, rimTop, rimLow);
            using (var p = Round(RectangleF.Inflate(o, -2f * k, -2f * k), rad)) FillShape(g, p, top, low);
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(x - rad * 0.58f, y - rad * 0.84f, rad * 1.16f, rad * 0.72f);
                FillShape(g, p, Color.FromArgb(on ? 135 : 46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
            }
        }

        static void DrawTick(Graphics g, float x, float y, float s, float f, float k)
        {
            if (f <= 0f) return;
            var a = new PointF(x - s * 0.9f, y + s * 0.05f);
            var b = new PointF(x - s * 0.22f, y + s * 0.7f);
            var c = new PointF(x + s * 0.95f, y - s * 0.62f);
            float one = Clamp01(f / 0.35f), two = Clamp01((f - 0.35f) / 0.65f);
            using (var pen = new Pen(Color.White, 3.8f * k))
            {
                pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                var m = new PointF(a.X + (b.X - a.X) * one, a.Y + (b.Y - a.Y) * one);
                if (two <= 0f) g.DrawLine(pen, a, m);
                else g.DrawLines(pen, new PointF[] { a, b, new PointF(b.X + (c.X - b.X) * two, b.Y + (c.Y - b.Y) * two) });
            }
        }

        // ================= 3. blocos =================

        static PointF[] Slant(float x, float y, float w, float h, float lean)
        {
            return new PointF[] { new PointF(x + lean, y), new PointF(x + w + lean, y), new PointF(x + w, y + h), new PointF(x, y + h) };
        }

        void DrawBlocks(Graphics g, RectangleF area, float k)
        {
            const int Count = 24;
            float h = 32f * k, lean = 11f * k, gap = 7f * k, cy = area.Y + area.Height / 2f, t = time;
            float bw = (area.Width - lean - gap * (Count - 1)) / Count, depth = 5f * k;
            float lit = loaderShown * Count, done = DonePulse(1.0f);
            if (lit > 0.5f)
            {
                float lw = Math.Min(area.Width, lit * (bw + gap));
                Glow(g, area.X + lw / 2f, cy + 6f * k, lw / 2f + 50f * k, 52f * k, Accent1, 0.4f);
            }
            for (int i = 0; i < Count; i++)
            {
                float x = area.X + i * (bw + gap);
                float full = Clamp01(lit - i);          // quanto este bloco ja acendeu
                float fresh = Clamp01(1f - (lit - i - 1f) / 2.2f) * (lit > i + 1f ? 1f : 0f);
                float jump = loaderDoneAt < 0f ? full * (1f - full) * 4f * 5f * k : 0f;
                float wave = 0f;
                if (done >= 0f)
                {
                    // pronto: uma onda levanta os blocos da esquerda para a direita
                    float at = done * 1.5f * Count - i;
                    if (at > 0f && at < 8f) wave = (float)Math.Sin(at / 8f * Math.PI);
                    jump = 13f * k * wave;
                }
                float y = cy - h / 2f - jump;
                // lateral escura de baixo: da espessura ao bloco
                Color baseColor = Mix(Accent2, Accent1, Count < 2 ? 1f : i / (float)(Count - 1));
                Color side = Mix(Color.FromArgb(9, 14, 25), Mix(baseColor, Color.Black, 0.62f), full);
                Color top = Mix(Color.FromArgb(48, 60, 86), Mix(baseColor, Color.White, 0.16f), full);
                Color low = Mix(Color.FromArgb(22, 30, 48), Mix(baseColor, Color.Black, 0.26f), full);
                // brilho que percorre os blocos acesos
                float ray = Frac(t * 0.5f) * (Count + 10) - 5f - i;
                float shine = full * (0.75f * (float)Math.Exp(-ray * ray / 5f) + 0.35f * fresh + 0.8f * wave);
                top = Mix(top, Color.White, shine); low = Mix(low, Color.White, shine * 0.55f);
                using (var b = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillPolygon(b, Slant(x, cy - h / 2f + depth + 3f * k, bw, h, lean));
                using (var b = new SolidBrush(side)) g.FillPolygon(b, Slant(x - 1f * k, y + depth, bw, h, lean));
                using (var b = new LinearGradientBrush(new RectangleF(x, y - 1f, bw + lean, h + 2f), top, low, 90f)) g.FillPolygon(b, Slant(x, y, bw, h, lean));
                using (var pen = new Pen(Color.FromArgb((int)(60 + 150 * full), 255, 255, 255), 1.6f * k)) g.DrawLine(pen, x + lean + 1f * k, y + 1f * k, x + bw + lean - 1f * k, y + 1f * k);
                if (full > 0f && (i + 1 >= lit || wave > 0.1f))
                    Glow(g, x + (bw + lean) / 2f, y + h / 2f, 44f * k, 44f * k, Mix(Accent1, Color.White, 0.45f), Math.Max(wave, 0.45f + 0.45f * full));
            }
        }

        // ================= 4. capa =================

        Bitmap loaderCover, loaderCoverFrom;

        // capa ja no tamanho da tela: por quadro so ha uma copia, sem reduzir a imagem grande
        Bitmap LoaderCoverImage(Bitmap banner, int w, int h)
        {
            if (loaderCover != null && loaderCoverFrom == banner && loaderCover.Width == w && loaderCover.Height == h) return loaderCover;
            if (loaderCover != null) loaderCover.Dispose();
            loaderCover = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            loaderCoverFrom = banner;
            using (Graphics g = Graphics.FromImage(loaderCover))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float s = Math.Max((float)w / banner.Width, (float)h / banner.Height), sw = w / s, sh = h / s;
                g.DrawImage(banner, new Rectangle(0, 0, w, h), (banner.Width - sw) / 2f, (banner.Height - sh) / 2f, sw, sh, GraphicsUnit.Pixel);
            }
            return loaderCover;
        }

        // pontos ao longo do contorno, comecando no meio da borda de cima
        static PointF[] Outline(RectangleF r, float rad, int count)
        {
            float straightW = r.Width - 2f * rad, straightH = r.Height - 2f * rad, arc = (float)(Math.PI * rad / 2.0);
            float total = 2f * (straightW + straightH) + 4f * arc;
            var pts = new PointF[count + 1];
            for (int i = 0; i <= count; i++)
            {
                float d = (total * i / count + straightW / 2f) % total;
                if (d < straightW) { pts[i] = new PointF(r.X + rad + d, r.Y); continue; }
                d -= straightW;
                if (d < arc) { pts[i] = Around(r.Right - rad, r.Y + rad, rad, -90f + 90f * d / arc); continue; }
                d -= arc;
                if (d < straightH) { pts[i] = new PointF(r.Right, r.Y + rad + d); continue; }
                d -= straightH;
                if (d < arc) { pts[i] = Around(r.Right - rad, r.Bottom - rad, rad, 90f * d / arc); continue; }
                d -= arc;
                if (d < straightW) { pts[i] = new PointF(r.Right - rad - d, r.Bottom); continue; }
                d -= straightW;
                if (d < arc) { pts[i] = Around(r.X + rad, r.Bottom - rad, rad, 90f + 90f * d / arc); continue; }
                d -= arc;
                if (d < straightH) { pts[i] = new PointF(r.X, r.Bottom - rad - d); continue; }
                d -= straightH;
                pts[i] = Around(r.X + rad, r.Y + rad, rad, 180f + 90f * d / arc);
            }
            return pts;
        }

        static PointF Around(float x, float y, float rad, float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            return new PointF(x + (float)Math.Cos(a) * rad, y + (float)Math.Sin(a) * rad);
        }

        // contorno de luz que se fecha em volta de uma forma
        void DrawRing(Graphics g, RectangleF r, float rad, float k)
        {
            const int Points = 300, Chunk = 3;
            float t = time, done = DonePulse(1.0f);
            PointF[] pts = Outline(r, rad, Points);
            using (var pen = new Pen(Color.FromArgb(255, 5, 9, 18), 9f * k)) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, pts); }
            using (var pen = new Pen(Color.FromArgb(255, 40, 52, 78), 3f * k)) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, pts); }
            float exact = Points * loaderShown; int at = Math.Min(Points - 1, (int)exact);
            var head = new PointF(pts[at].X + (pts[at + 1].X - pts[at].X) * (exact - at), pts[at].Y + (pts[at + 1].Y - pts[at].Y) * (exact - at));
            // halo: uma linha inteira por camada, para nao marcar emendas nas curvas
            var made = new PointF[at + 2];
            Array.Copy(pts, made, at + 1);
            made[at + 1] = head;
            float[] widths = { 30f, 22f, 15f, 9f }; int[] alphas = { 16, 26, 44, 80 };
            for (int i = 0; i < widths.Length; i++)
                using (var pen = new Pen(A(Accent1, (int)(alphas[i] * (done >= 0f ? 2f - done : 1f))), widths[i] * k))
                {
                    pen.LineJoin = LineJoin.Round; pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, made);
                }
            for (int from = 0; from <= at; from += Chunk)
            {
                int to = Math.Min(at + 1, from + Chunk);
                var part = new PointF[to - from + 1];
                Array.Copy(made, from, part, 0, part.Length);
                float mid = (from + Chunk / 2f) / Points;
                // luz correndo pelo contorno ja feito
                float ray = Frac(t * 0.55f) * (loaderShown + 0.2f) - 0.1f - mid;
                float shine = (float)Math.Exp(-ray * ray / 0.0016f);
                if (done >= 0f) shine = Math.Max(shine, 1f - done);
                Color c = Mix(Mix(Accent2, Accent1, loaderShown > 0f ? Clamp01(mid / loaderShown) : 1f), Color.White, 0.85f * shine);
                using (var pen = new Pen(c, 5f * k))
                {
                    pen.LineJoin = LineJoin.Round; pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, part);
                }
            }
            if (loaderDoneAt < 0f)
            {
                float beat = (float)Math.Sin(t * 7f);
                Glow(g, head.X, head.Y, (52f + 7f * beat) * k, (52f + 7f * beat) * k, Accent1, 1f);
                Glow(g, head.X, head.Y, 21f * k, 21f * k, Color.White, 1f);
            }
            for (int i = 0; i < 14 && loaderDoneAt < 0f; i++)
            {
                float life = t * (0.6f + 0.5f * Noise(i, 1)) + Noise(i, 2); int turn = (int)life; life = Frac(life);
                int back = at - (int)(life * (10f + 14f * Noise(i, turn + 3)));
                if (back < 0) continue;
                float spread = life * 34f * k, size = (5f + 4f * Noise(i, turn + 7)) * k * (1f - 0.5f * life);
                Glow(g, pts[back].X + (Noise(i, turn + 5) - 0.5f) * 2f * spread, pts[back].Y + (Noise(i, turn + 6) - 0.5f) * 2f * spread, size, size, Mix(Accent1, Color.White, 0.6f), 1f - life);
            }
        }

        void DrawCover(Graphics g, Bitmap banner, RectangleF r, float k)
        {
            float rad = 20f * k, t = time, done = DonePulse(1.0f);
            float swell = done >= 0f ? (float)Math.Sin(done * Math.PI) * 9f * k : 0f;
            r = RectangleF.Inflate(r, swell * r.Width / r.Height, swell);
            float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f;
            Glow(g, x, y, r.Width * 0.78f, r.Height * 0.92f, Accent1, 0.5f + 0.08f * (float)Math.Sin(t * 2f) + (done >= 0f ? 0.5f * (1f - done) : 0f));
            Glow(g, x, r.Bottom + 12f * k, r.Width * 0.56f, 40f * k, Color.Black, 1f);
            var inner = RectangleF.Inflate(r, -9f * k, -9f * k);
            using (var path = Round(inner, rad - 5f * k))
            {
                GraphicsState st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                if (banner != null)
                {
                    // a capa se aproxima bem devagar
                    Bitmap img = LoaderCoverImage(banner, (int)Math.Ceiling(inner.Width * 1.09f), (int)Math.Ceiling(inner.Height * 1.09f));
                    float zoom = 1.0f + 0.07f * (0.5f - 0.5f * (float)Math.Cos(t * 0.45f)), iw = inner.Width * zoom, ih = inner.Height * zoom;
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.DrawImage(img, x - iw / 2f, y - ih / 2f, iw, ih);
                }
                else using (var b = new LinearGradientBrush(inner, Mix(Accent1, Color.Black, 0.5f), Mix(Accent2, Color.Black, 0.7f), 45f)) g.FillRectangle(b, inner);
                // reflexo de vidro atravessando de tempos em tempos
                float pass = Frac(t * 0.28f) * 2.2f - 0.5f, sx = inner.X + pass * inner.Width, sw = 120f * k;
                var band = new RectangleF(-sw, -inner.Height / 2f, sw * 2f, inner.Height);
                GraphicsState slant = g.Save();
                using (var lean = new Matrix(1f, 0f, -0.32f, 1f, sx, y)) g.MultiplyTransform(lean);
                using (var b = new LinearGradientBrush(RectangleF.Inflate(band, 1f, 1f), Color.Transparent, Color.Transparent, 0f))
                {
                    var blend = new ColorBlend(3);
                    blend.Positions = new float[] { 0f, 0.5f, 1f };
                    blend.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(66, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                    b.InterpolationColors = blend;
                    g.FillRectangle(b, band);
                }
                g.Restore(slant);
                if (done >= 0f) using (var b = new SolidBrush(Color.FromArgb((int)(150f * (1f - done) * (1f - done)), 255, 255, 255))) g.FillRectangle(b, inner);
                g.Restore(st);
            }
            DrawRing(g, r, rad, k);
        }
    }
}
