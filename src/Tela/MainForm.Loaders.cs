// ============================================================
//  NOAH PLAY - carregamentos animados (abertura do app e de jogos)
//  A capa do jogo no centro e um contorno de luz, nas cores da
//  skin, que se fecha em volta dela. Os brilhos sao imagens prontas.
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
        // valor mostrado: persegue o real com suavidade, sem saltos entre etapas
        float loaderShown, loaderStart, loaderLast = -1f, loaderDoneAt = -1f;

        object loaderFor;   // o que esta carregando: outro alvo recomeca do zero

        void StepLoader(object owner, float from, float target)
        {
            if (loaderFor != owner) { loaderFor = owner; loaderShown = from; loaderStart = time; loaderLast = -1f; loaderDoneAt = -1f; }
            float dt = loaderLast < 0f ? 0f : Math.Min(0.1f, Math.Max(0f, time - loaderLast));
            loaderLast = time;
            float speed = target >= 1f ? 10f : 7f;
            loaderShown += (Clamp01(target) - loaderShown) * (1f - (float)Math.Exp(-speed * dt));
            if (target >= 1f && loaderShown > 0.996f) loaderShown = 1f;
            if (from < 1f && loaderShown >= 1f && loaderDoneAt < 0f) loaderDoneAt = time;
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

        // ================= capa do jogo =================

        Bitmap loaderCover, loaderCoverFrom;

        // fim do carregamento: a proxima abertura recomeca do zero e a capa sai da memoria
        void EndLoader()
        {
            loaderFor = null;
            if (loaderCover != null) { loaderCover.Dispose(); loaderCover = null; loaderCoverFrom = null; }
        }

        // capa ja no tamanho da tela: por quadro so ha uma copia, sem reduzir a imagem grande
        Bitmap LoaderCoverImage(Bitmap banner, int w, int h)
        {
            if (loaderCover != null && loaderCoverFrom == banner && loaderCover.Width == w && loaderCover.Height == h) return loaderCover;
            Bitmap fresh = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(fresh))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float s = Math.Max((float)w / banner.Width, (float)h / banner.Height), sw = w / s, sh = h / s;
                    g.DrawImage(banner, new Rectangle(0, 0, w, h), (banner.Width - sw) / 2f, (banner.Height - sh) / 2f, sw, sh, GraphicsUnit.Pixel);
                }
            }
            catch { fresh.Dispose(); return null; } // capa sendo trocada: tenta de novo no proximo quadro
            if (loaderCover != null) loaderCover.Dispose();
            loaderCover = fresh;
            loaderCoverFrom = banner;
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

        void DrawCover(Graphics g, Game game, RectangleF r, float k)
        {
            Bitmap banner = game.Banner;
            float rad = 20f * k, t = time, done = DonePulse(1.0f);
            RectangleF r0 = r; // o tamanho guardado nao muda com o pulo final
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
                Bitmap img = banner == null ? null : LoaderCoverImage(banner, (int)Math.Ceiling(r0.Width * 1.09f), (int)Math.Ceiling(r0.Height * 1.09f));
                if (img != null)
                {
                    // a capa se aproxima bem devagar
                    float zoom = 1.0f + 0.07f * (0.5f - 0.5f * (float)Math.Cos(t * 0.45f)), iw = inner.Width * zoom, ih = inner.Height * zoom;
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.DrawImage(img, x - iw / 2f, y - ih / 2f, iw, ih);
                }
                else
                {
                    // sem capa: o icone do jogo, ou a primeira letra do nome
                    using (var b = new LinearGradientBrush(inner, Look.PanelTop, Look.PanelBottom, 60f)) g.FillRectangle(b, inner);
                    Glow(g, x, y, inner.Height * 0.62f, inner.Height * 0.62f, Accent1, 0.55f);
                    float side = inner.Height * 0.36f;
                    if (game.Icon != null) g.DrawImage(game.Icon, x - side / 2f, y - side / 2f, side, side);
                    else DrawText(g, string.IsNullOrEmpty(game.Title) ? "?" : game.Title.Substring(0, 1).ToUpperInvariant(),
                        F("Segoe UI", side * 1.2f, FontStyle.Bold), TextMain, inner, StringAlignment.Center, StringAlignment.Center, true);
                }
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
