using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace NoahPlay
{
    public partial class MainForm
    {
        // ================= logo oficial =================
        // A moldura metalica vem de PNGs transparentes (assets\); as capas dos jogos
        // passam por baixo, recortadas pelos vaos abaixo (coordenadas de 0 a 1).
        static readonly float[][] MarkHoles = new float[][] {
            new float[] { 0.07138f,0.07709f, 0.46097f,0.37933f, 0.43123f,0.37989f, 0.40149f,0.38436f, 0.36803f,0.39944f, 0.34796f,0.41899f, 0.33903f,0.44693f, 0.33606f,0.48603f, 0.33606f,0.74860f, 0.06989f,0.90335f },
            new float[] { 0.92639f,0.07542f, 0.92491f,0.90056f, 0.54126f,0.60168f, 0.57621f,0.60056f, 0.61710f,0.58939f, 0.64312f,0.56983f, 0.65651f,0.53631f, 0.65651f,0.24302f } };
        // o ultimo poligono e o miolo do "O" (fica de fora do recorte)
        static readonly float[][] WordHoles = new float[][] {
            new float[] { 0.02484f,0.09189f, 0.07075f,0.09189f, 0.19182f,0.62162f, 0.19182f,0.09189f, 0.22987f,0.09189f, 0.22987f,0.84595f, 0.19025f,0.84595f, 0.06352f,0.30000f, 0.06352f,0.84595f, 0.02484f,0.84595f },
            new float[] { 0.31918f,0.10811f, 0.34748f,0.09054f, 0.41981f,0.08919f, 0.45126f,0.11486f, 0.47642f,0.18243f, 0.49371f,0.28378f, 0.50094f,0.39189f, 0.50220f,0.52703f, 0.49528f,0.64865f, 0.47956f,0.74324f, 0.45440f,0.81081f, 0.42925f,0.83784f, 0.40723f,0.84595f, 0.35692f,0.84595f, 0.32862f,0.83108f, 0.30346f,0.78378f, 0.28616f,0.70946f, 0.27516f,0.62162f, 0.27138f,0.51351f, 0.27138f,0.41892f, 0.27673f,0.31757f, 0.28931f,0.22297f, 0.30346f,0.15541f },
            new float[] { 0.61069f,0.09459f, 0.65000f,0.09459f, 0.73899f,0.84459f, 0.60283f,0.84459f, 0.61855f,0.69459f, 0.67830f,0.69189f, 0.62956f,0.27297f, 0.56509f,0.84459f, 0.52138f,0.84459f },
            new float[] { 0.77830f,0.09189f, 0.81698f,0.09189f, 0.81698f,0.39865f, 0.94245f,0.39865f, 0.94245f,0.09189f, 0.98176f,0.09189f, 0.98176f,0.84595f, 0.94308f,0.84595f, 0.94308f,0.54054f, 0.81698f,0.54054f, 0.81698f,0.84595f, 0.77830f,0.84595f },
            new float[] { 0.34591f,0.23649f, 0.42610f,0.23649f, 0.44497f,0.26351f, 0.45912f,0.33784f, 0.46384f,0.43243f, 0.46321f,0.55405f, 0.45440f,0.63514f, 0.43868f,0.68919f, 0.41667f,0.70270f, 0.35692f,0.70270f, 0.33176f,0.68243f, 0.31604f,0.62162f, 0.30912f,0.52703f, 0.30975f,0.41892f, 0.31604f,0.32432f, 0.32862f,0.26351f } };

        // proporcoes da arte original (em unidades da imagem enviada)
        const float LogoW = 636f, LogoH = 514f;
        const float MarkW = 269f, MarkH = 358f, MarkX = 185f;
        const float WordH = 148f, WordY = 366f;

        static Bitmap markFrame, wordFrame;
        readonly Dictionary<string, Bitmap> frameCache = new Dictionary<string, Bitmap>();
        readonly Dictionary<Tuple<Bitmap, int>, Bitmap> logoThumbs = new Dictionary<Tuple<Bitmap, int>, Bitmap>();

        static Bitmap LoadLogoResource(string name)
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    using (var img = new Bitmap(s))
                        return new Bitmap(img);
                }
            }
            catch { return null; }
        }

        static GraphicsPath HolePath(float[][] holes, RectangleF r)
        {
            var path = new GraphicsPath(FillMode.Alternate);
            foreach (float[] h in holes)
            {
                var pts = new PointF[h.Length / 2];
                for (int i = 0; i < pts.Length; i++)
                    pts[i] = new PointF(r.X + h[i * 2] * r.Width, r.Y + h[i * 2 + 1] * r.Height);
                path.AddPolygon(pts);
            }
            return path;
        }

        // Forma do simbolo (sem capas), encaixada em qualquer retangulo sem distorcer.
        static GraphicsPath MarkShape(RectangleF area)
        {
            float h = Math.Min(area.Height, area.Width * MarkH / MarkW);
            float w = h * MarkW / MarkH;
            return HolePath(MarkHoles, new RectangleF(area.X + (area.Width - w) / 2f, area.Y + (area.Height - h) / 2f, w, h));
        }

        Bitmap ScaledFrame(bool word, int w, int h)
        {
            string key = (word ? "w" : "m") + w + "x" + h;
            Bitmap bmp;
            if (frameCache.TryGetValue(key, out bmp)) return bmp;
            Bitmap source;
            if (word) { if (wordFrame == null) wordFrame = LoadLogoResource("noah_word.png"); source = wordFrame; }
            else { if (markFrame == null) markFrame = LoadLogoResource("noah_mark.png"); source = markFrame; }
            if (source == null) return null;
            if (frameCache.Count > 12)
            {
                foreach (Bitmap old in frameCache.Values) old.Dispose();
                frameCache.Clear();
            }
            bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, w, h));
            }
            frameCache[key] = bmp;
            return bmp;
        }

        Bitmap LogoThumb(Bitmap banner, int w, int h)
        {
            var key = Tuple.Create(banner, w);
            Bitmap thumb;
            if (logoThumbs.TryGetValue(key, out thumb)) return thumb;
            if (logoThumbs.Count > 900)
            {
                foreach (Bitmap old in logoThumbs.Values) if (old != null) old.Dispose();
                logoThumbs.Clear();
            }
            try
            {
                thumb = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float scale = Math.Max((float)w / banner.Width, (float)h / banner.Height);
                    float sw = w / scale, sh = h / scale;
                    g.DrawImage(banner, new Rectangle(0, 0, w, h),
                        (banner.Width - sw) / 2f, (banner.Height - sh) / 2f, sw, sh, GraphicsUnit.Pixel);
                }
            }
            catch
            {
                // capa sendo trocada: tenta de novo no proximo quadro
                if (thumb != null) thumb.Dispose();
                return null;
            }
            logoThumbs[key] = thumb;
            return thumb;
        }

        List<Bitmap> LogoBanners()
        {
            var result = new List<Bitmap>();
            var games = splashArt.Count > 0 ? splashArt : allGames;
            foreach (Game gm in games) if (gm != null && gm.Banner != null) result.Add(gm.Banner);
            return result;
        }

        // Uma parte da logo: capas passando (linhas em sentidos alternados) + moldura.
        void DrawLogoPart(Graphics g, bool word, RectangleF rect, int tileW, List<Bitmap> banners)
        {
            Rectangle r = Rectangle.Round(rect);
            if (r.Width < 8 || r.Height < 8) return;
            tileW = Math.Max(14, tileW);
            int tileH = Math.Max(8, tileW * 9 / 16);
            int gap = Math.Max(1, tileW / 24);
            using (GraphicsPath holes = HolePath(word ? WordHoles : MarkHoles, r))
            {
                GraphicsState state = g.Save();
                g.SetClip(holes, CombineMode.Intersect);
                using (var back = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2),
                    Accent1, Accent3, 60f))
                    g.FillRectangle(back, r);
                if (banners.Count > 0)
                {
                    int step = tileW + gap;
                    int rows = r.Height / (tileH + gap) + 1;
                    for (int row = 0; row < rows; row++)
                    {
                        int y = r.Y + row * (tileH + gap);
                        float travel = time * step * (0.20f + 0.05f * (row % 3)) * (row % 2 == 0 ? 1f : -1f)
                            + row * step * 0.37f;
                        int shift = (int)Math.Floor(travel / step);
                        float offset = travel - shift * step;
                        for (int col = -1; col * step < r.Width + step; col++)
                        {
                            int index = ((col - shift) + row * 7) % banners.Count;
                            if (index < 0) index += banners.Count;
                            Bitmap thumb = LogoThumb(banners[index], tileW, tileH);
                            if (thumb != null) g.DrawImageUnscaled(thumb, r.X + (int)(col * step + offset), y);
                        }
                    }
                }
                g.Restore(state);
            }
            Bitmap frame = ScaledFrame(word, r.Width, r.Height);
            if (frame != null) g.DrawImageUnscaled(frame, r.X, r.Y);
        }

        // Logo completa (simbolo + NOAH) centralizada em cx.
        void DrawNoahLogo(Graphics g, float cx, float top, float height)
        {
            float s = height / LogoH;
            float left = cx - LogoW * s / 2f;
            int tile = (int)Math.Round(MarkW * s / 6f);
            var banners = LogoBanners();
            DrawLogoPart(g, false, new RectangleF(left + MarkX * s, top, MarkW * s, MarkH * s), tile, banners);
            DrawLogoPart(g, true, new RectangleF(left, top + WordY * s, LogoW * s, WordH * s), tile, banners);
        }

        // ================= simbolo no meio do topo da biblioteca =================

        RectangleF HeaderLogoRect(LayoutInfo l)
        {
            float u = U;
            float h = 108f * u, w = h * MarkW / MarkH;
            return new RectangleF((W - w) / 2f, 5f * u, w, h);
        }

        void DrawHeaderLogo(Graphics g, LayoutInfo l)
        {
            RectangleF r = HeaderLogoRect(l);
            DrawLogoPart(g, false, r, (int)Math.Round(r.Width / 3.4f), LogoBanners());
        }

        // a animacao do topo so roda com a biblioteca livre (sem janelas por cima)
        bool HeaderLogoLive
        {
            get { return !splashActive && !showHelp && !exitConfirm; }
        }

        Bitmap idleLogoBuffer;

        // quadro parado: recompoe so a area do simbolo, fora da tela, para nao piscar
        void PaintIdleLogo(Graphics g)
        {
            if (!HeaderLogoLive || fullCache == null) return;
            LayoutInfo l = GetLayout();
            Rectangle area = Rectangle.Round(RectangleF.Inflate(HeaderLogoRect(l), 2f, 2f));
            area.Intersect(new Rectangle(0, 0, fullCache.Width, fullCache.Height));
            if (area.Width <= 0 || area.Height <= 0) return;
            if (idleLogoBuffer == null || idleLogoBuffer.Size != area.Size)
            {
                if (idleLogoBuffer != null) idleLogoBuffer.Dispose();
                idleLogoBuffer = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
            }
            using (Graphics bg = Graphics.FromImage(idleLogoBuffer))
            {
                bg.DrawImage(fullCache, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel);
                bg.TranslateTransform(-area.X, -area.Y);
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                DrawHeaderLogo(bg, l);
            }
            g.DrawImageUnscaled(idleLogoBuffer, area.X, area.Y);
        }

        // simbolo pequeno (menu rapido durante o jogo)
        Bitmap CreateSmallLogo(int width, int height)
        {
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            float h = height, w = h * MarkW / MarkH;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawLogoPart(g, false, new RectangleF((width - w) / 2f, 0, w, h), (int)(w / 2.6f), LogoBanners());
            }
            return bmp;
        }
    }
}
