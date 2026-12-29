// ============================================================
//  NOAH PLAY - arte dos cartoes: aproveita capas locais e
//  monta banners completos (GDI+) a partir do icone de cada jogo
//  Nada e baixado da internet: tudo sai dos arquivos do PC.
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace NoahPlay
{
    public static class ArtGen
    {
        public const int BannerW = 960;
        public const int BannerH = 540;
        const string Version = "n4"; // versao das capas alternativas
        static readonly object Sync = new object();

        static string ArtesDir
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "Artes");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        // ---------------- API usada pelo Scanner.LoadArt ----------------

        // IMPORTANTE: a janela (thread da interface) pode estar desenhando os bitmaps do jogo
        // (icone, logo, capa) enquanto esta thread de fundo trabalha. O GDI+ nao aceita usar a
        // mesma imagem em duas threads ao mesmo tempo ("O objeto esta sendo usado em outro lugar").
        // Por isso aqui NUNCA tocamos em g.Icon/g.Logo/g.Banner: lemos sempre uma copia propria
        // direto do arquivo, que nenhuma outra thread conhece.
        static Bitmap LoadOwnIcon(Game g, out string srcKey)
        {
            srcKey = "";
            string iconPng = g.IconPng ?? "";
            string iconExe = g.IconExe ?? "";
            string logoPath = g.LogoPath ?? "";
            Bitmap src = null;
            if (iconPng.Length > 0 && File.Exists(iconPng))
            {
                srcKey = iconPng;
                src = Scanner.LoadBitmap(iconPng);
            }
            if (src == null && iconExe.Length > 0 && File.Exists(iconExe))
            {
                srcKey = iconExe;
                src = Scanner.LoadExeIcon(iconExe, 256);
            }
            if (src == null && logoPath.Length > 0 && File.Exists(logoPath))
            {
                srcKey = logoPath;
                src = Scanner.LoadBitmap(logoPath);
            }
            return src;
        }

        // Mesmo jogos sem capa e sem icone ganham um mini fundo consistente.
        // O desenho usa apenas o titulo e uma cor deterministica; nao depende
        // de arte baixada ou de arquivos do launcher.
        static Bitmap CreateFallbackIcon(Game g)
        {
            var bmp = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
            try
            {
                float hue = g.Tint >= 0 ? g.Tint % 360f : HashHue((g.Id ?? "") + (g.Title ?? ""));
                Color a = Hsv(hue, 0.78f, 0.82f), b = Hsv(hue + 52f, 0.82f, 0.24f);
                using (Graphics gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    using (var bg = new LinearGradientBrush(new Rectangle(0, 0, 256, 256), a, b, 40f))
                        gr.FillRectangle(bg, 0, 0, 256, 256);
                    using (var glow = new SolidBrush(Color.FromArgb(72, 255, 255, 255)))
                        gr.FillEllipse(glow, 126, -72, 190, 190);
                    using (var rings = new Pen(Color.FromArgb(66, 255, 255, 255), 3f))
                    {
                        gr.DrawEllipse(rings, 108, 22, 178, 178);
                        gr.DrawEllipse(rings, 132, 46, 130, 130);
                    }
                    // Emblema geometrico para jogos sem arte local disponivel.
                    using (var outline = new GraphicsPath())
                    using (var edge = new Pen(Color.FromArgb(225, 229, 245, 255), 7f))
                    using (var fill = new SolidBrush(Color.FromArgb(80, 235, 246, 255)))
                    {
                        outline.AddBezier(45,142, 48,88, 65,74, 96,91);
                        outline.AddLine(96,91, 160,91);
                        outline.AddBezier(160,91, 191,74, 208,88, 211,142);
                        outline.AddBezier(211,142, 217,200, 191,204, 160,169);
                        outline.AddLine(160,169, 96,169);
                        outline.AddBezier(96,169, 65,204, 39,200, 45,142);
                        outline.CloseFigure();
                        gr.FillPath(fill, outline); gr.DrawPath(edge, outline);
                        gr.DrawLine(edge, 76,122, 76,151); gr.DrawLine(edge, 62,137, 90,137);
                        using (var dots = new SolidBrush(Color.FromArgb(235, 229, 245, 255)))
                        { gr.FillEllipse(dots, 172,116,13,13); gr.FillEllipse(dots, 189,132,13,13); }
                    }
                }
                return bmp;
            }
            catch { try { bmp.Dispose(); } catch { } return null; }
        }

        // jogo sem capa: monta um banner completo a partir do icone (ou logotipo)
        public static void EnsureFromIcon(Game g)
        {
            if (g == null || g.Banner != null) return;
            lock (Sync)
            {
                try
                {
                    if (g.Banner != null) return;
                    string srcKey;
                    Bitmap src = LoadOwnIcon(g, out srcKey);
                    if (src == null)
                    {
                        src = CreateFallbackIcon(g);
                        srcKey = "fallback-icon|" + (g.Id ?? "") + "|" + (g.Title ?? "");
                    }
                    if (src == null) return;
                    try
                    {
                        string tag = Fnv(((srcKey ?? "") + "|" + StampOf(srcKey) + "|" + Version).ToLowerInvariant()).ToString("x8");
                        string prefix = SafeId(g.Id) + "-";
                        string name = prefix + "g" + tag + ".png";
                        string path = Path.Combine(ArtesDir, name);
                        if (!File.Exists(path))
                        {
                            Bitmap made = null;
                            try { made = Compose(g, src); } catch { made = null; }
                            if (made == null) return;
                            try { SaveAtomic(made, path); } catch (Exception ex) { Log.Error("salvar arte do cartao", ex); }
                            try { made.Dispose(); } catch { }
                            if (!File.Exists(path)) return;
                            CleanupOld(prefix, name);
                        }
                        Bitmap loaded = Scanner.LoadBitmap(path);
                        if (loaded != null)
                        {
                            g.Banner = loaded;
                            g.BannerPath = path;
                        }
                    }
                    finally { try { src.Dispose(); } catch { } }
                }
                catch (Exception ex) { Log.Error("gerar arte do cartao", ex); }
            }
        }

        // capa real com sobras transparentes (faixas/molduras): corta ou adapta para banner
        public static void AdaptIfNeeded(Game g)
        {
            if (g == null || g.Banner == null) return;
            lock (Sync)
            {
                try
                {
                    string cur = g.BannerPath ?? "";
                    if (cur.Length == 0 || IsGenerated(cur) || !File.Exists(cur)) return;
                    if (IsJpeg(cur)) return; // JPEG nao tem transparencia: nao ha borda para recortar
                    // analisa uma copia propria da capa, nunca o bitmap que a janela usa
                    Bitmap own = Scanner.LoadBitmap(cur);
                    if (own == null) return;
                    try
                    {
                        if (!HasTransparentBorder(own)) return;
                        Rectangle box;
                        if (!ContentBox(own, out box)) return;
                        if (box.Width < 64 || box.Height < 64) return;
                        string tag = Fnv((cur.ToLowerInvariant() + "|" + StampOf(cur) + "|" + box.Width + "x" + box.Height + "|" + Version)).ToString("x8");
                        string prefix = SafeId(g.Id) + "-";
                        string name = prefix + "a" + tag + ".png";
                        string path = Path.Combine(ArtesDir, name);
                        if (!File.Exists(path))
                        {
                            Bitmap made = null;
                            try
                            {
                                float ar = box.Width / (float)box.Height;
                                if (ar >= 1.18f && box.Width >= 400) made = CropBox(own, box);
                                else made = ComposePoster(own, box);
                            }
                            catch { made = null; }
                            if (made == null) return;
                            try { SaveAtomic(made, path); } catch (Exception ex) { Log.Error("salvar capa adaptada", ex); }
                            try { made.Dispose(); } catch { }
                            if (!File.Exists(path)) return;
                            CleanupOld(prefix, name);
                        }
                        Bitmap loaded = Scanner.LoadBitmap(path);
                        if (loaded != null)
                        {
                            g.Banner = loaded;
                            g.BannerPath = path;
                        }
                    }
                    finally { try { own.Dispose(); } catch { } }
                }
                catch (Exception ex) { Log.Error("adaptar capa", ex); }
            }
        }

        // ---------------- arquivos ----------------

        static bool IsJpeg(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    return fs.ReadByte() == 0xFF && fs.ReadByte() == 0xD8;
            }
            catch { return false; }
        }

        static bool IsGenerated(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                string dir = ArtesDir.TrimEnd('\\') + "\\";
                string full = Path.GetFullPath(path);
                return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static string SafeId(string id)
        {
            var sb = new System.Text.StringBuilder();
            string s = (id ?? "").ToLowerInvariant();
            foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) ? c : '-');
            string clean = sb.ToString().Trim('-');
            if (clean.Length > 44) clean = clean.Substring(0, 44);
            if (clean.Length == 0) clean = "jogo";
            return clean + "-" + Fnv(s).ToString("x6");
        }

        static string StampOf(string p)
        {
            try
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    var fi = new FileInfo(p);
                    return fi.Length + ":" + fi.LastWriteTimeUtc.Ticks;
                }
            }
            catch { }
            return "0";
        }

        static void SaveAtomic(Bitmap b, string path)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                b.Save(tmp, ImageFormat.Png);
                File.Copy(tmp, path, true);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        static void CleanupOld(string prefix, string keepName)
        {
            try
            {
                foreach (var f in Directory.GetFiles(ArtesDir, prefix + "*.png"))
                {
                    if (string.Equals(Path.GetFileName(f), keepName, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(f); } catch { }
                }
            }
            catch { }
        }

        // ---------------- analise da capa original ----------------

        static bool HasTransparentBorder(Bitmap b)
        {
            try
            {
                int w = b.Width, h = b.Height;
                int[] xs = new int[] { 0, w / 10, w / 2, w - w / 10 - 1, w - 1 };
                int[] ys = new int[] { 0, h / 2, h - 1 };
                foreach (int y in ys)
                    foreach (int x in xs)
                    {
                        if (x < 0 || y < 0 || x >= w || y >= h) continue;
                        Color c = b.GetPixel(x, y);
                        if (c.A < 96) return true;
                        // tambem conta como "sobra" se for totalmente preto opaco nas bordas opostas
                    }
            }
            catch { }
            return false;
        }

        static bool ContentBox(Bitmap b, out Rectangle box)
        {
            box = Rectangle.Empty;
            try
            {
                int w = b.Width, h = b.Height;
                BitmapData data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = data.Stride;
                    byte[] buf = new byte[stride * h];
                    Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                    int minX = w, maxX = -1, minY = h, maxY = -1;
                    for (int y = 0; y < h; y++)
                    {
                        int row = y * stride;
                        int rowMin = -1, rowMax = -1;
                        int i = row + 3;
                        for (int x = 0; x < w; x++, i += 4)
                        {
                            if (buf[i] > 24) { if (rowMin < 0) rowMin = x; rowMax = x; }
                        }
                        if (rowMax >= 0)
                        {
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                            if (rowMin < minX) minX = rowMin;
                            if (rowMax > maxX) maxX = rowMax;
                        }
                    }
                    if (maxX < 0 || maxY < 0) return false;
                    box = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                    return true;
                }
                finally { b.UnlockBits(data); }
            }
            catch { return false; }
        }

        static Bitmap CropBox(Bitmap b, Rectangle box)
        {
            try
            {
                var outp = new Bitmap(box.Width, box.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(outp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(b, new RectangleF(0, 0, box.Width, box.Height), new RectangleF(box.X, box.Y, box.Width, box.Height), GraphicsUnit.Pixel);
                }
                return outp;
            }
            catch { return null; }
        }

        // capa em pe (cartaz vertical/quadrado, ex.: SplashScreenImage do Winds of Arcana):
        // mantem a arte inteira no centro e estende o fundo desfocado nas laterais
        static Bitmap ComposePoster(Bitmap full, Rectangle box)
        {
            int W = BannerW, H = BannerH;
            Bitmap inner = CropBox(full, box);
            if (inner == null) return null;
            try
            {
                float hue1, sat1, hue2, sat2, w2;
                bool found, has2;
                Palette(inner, out hue1, out sat1, out hue2, out sat2, out found, out has2, out w2);
                float baseHue = found ? hue1 : 205f;
                Color cInk = Color.FromArgb(255, 5, 7, 18);
                Color glow = Hsv(baseHue, 0.82f, 0.95f);

                var result = new Bitmap(W, H, PixelFormat.Format32bppArgb);
                try
                {
                    using (var tiny = new Bitmap(40, 22, PixelFormat.Format32bppArgb))
                    {
                        using (var tg = Graphics.FromImage(tiny))
                        {
                            tg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            tg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            tg.CompositingQuality = CompositingQuality.HighQuality;
                            DrawCover(tg, inner, new RectangleF(0, 0, 40, 22), 0.5f, 0.35f);
                        }
                        using (var rg = Graphics.FromImage(result))
                        {
                            rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            rg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            rg.SmoothingMode = SmoothingMode.AntiAlias;
                            rg.CompositingQuality = CompositingQuality.HighQuality;
                            // fundo desfocado (miniatura esticada de volta)
                            rg.DrawImage(tiny, new Rectangle(0, 0, W, H), 0, 0, 40, 22, GraphicsUnit.Pixel);
                            using (var ov = new SolidBrush(Color.FromArgb(116, Hsv(baseHue, 0.58f, 0.07f)))) rg.FillRectangle(ov, 0, 0, W, H);
                            Blob(rg, W * 0.5f, H * 0.50f, W * 0.58f, H * 1.0f, A(glow, 44));
                            Blob(rg, W * 0.04f, H * 1.0f, W * 0.36f, H * 0.56f, Color.FromArgb(64, 0, 0, 0));

                            // cartaz inteiro, centralizado, com as laterais esfumacadas
                            float pwF = inner.Width * (H / (float)inner.Height);
                            if (pwF > W) pwF = W;
                            int pw = (int)Math.Round(pwF);
                            if (pw < 8) pw = 8;
                            using (var poster = new Bitmap(pw, H, PixelFormat.Format32bppArgb))
                            {
                                using (var pg = Graphics.FromImage(poster))
                                {
                                    pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    pg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                    pg.CompositingQuality = CompositingQuality.HighQuality;
                                    pg.DrawImage(inner, new RectangleF(0, 0, pw, H), new RectangleF(0, 0, inner.Width, inner.Height), GraphicsUnit.Pixel);
                                }
                                int fade = Math.Max(10, Math.Min(40, pw / 14));
                                FadeEdges(poster, fade, fade);
                                float px = (W - pw) / 2f;
                                Blob(rg, W * 0.5f, H * 0.5f, pw * 0.72f, H * 0.72f, Color.FromArgb(88, 2, 3, 8));
                                rg.DrawImage(poster, px, 0, pw, H);
                            }

                            // acabamento
                            using (var lg = new LinearGradientBrush(new RectangleF(0, 0, W * 0.26f, H), Color.FromArgb(92, cInk), Color.FromArgb(0, cInk), 0f))
                                rg.FillRectangle(lg, 0, 0, W * 0.26f, H);
                            using (var rgt = new LinearGradientBrush(new RectangleF(W * 0.74f, 0, W * 0.26f, H), Color.FromArgb(0, cInk), Color.FromArgb(92, cInk), 0f))
                                rg.FillRectangle(rgt, W * 0.74f, 0, W * 0.26f, H);
                            using (var tg2 = new LinearGradientBrush(new RectangleF(0, 0, W, H * 0.16f), Color.FromArgb(48, cInk), Color.FromArgb(0, cInk), 90f))
                                rg.FillRectangle(tg2, 0, 0, W, H * 0.16f);
                            using (var bgr = new LinearGradientBrush(new RectangleF(0, H * 0.70f, W, H * 0.30f + 1f), Color.FromArgb(0, cInk), Color.FromArgb(98, cInk), 90f))
                                rg.FillRectangle(bgr, 0, H * 0.70f, W, H * 0.30f + 1f);
                        }
                    }
                    return result;
                }
                catch
                {
                    try { result.Dispose(); } catch { }
                    throw;
                }
            }
            catch { return null; }
            finally { try { inner.Dispose(); } catch { } }
        }

        // ---------------- composicao do banner (icone -> arte completa) ----------------

        static Bitmap Compose(Game g, Bitmap icon)
        {
            int W = BannerW, H = BannerH;
            uint seed = Fnv((g.Id ?? "") + "|" + (g.Title ?? ""));
            var rr = new Random((int)(seed % 1000003u) + 17);
            float r1 = (float)rr.NextDouble();
            float r2 = (float)rr.NextDouble();
            float r3 = (float)rr.NextDouble();
            float r4 = (float)rr.NextDouble();

            float hue1, sat1, hue2, sat2, w2;
            bool found, has2;
            Palette(icon, out hue1, out sat1, out hue2, out sat2, out found, out has2, out w2);

            float baseHue, accentHue, sb, sa;
            if (g.Tint >= 0)
            {
                baseHue = g.Tint % 360f;
                sb = 0.66f;
                if (has2) { accentHue = hue2; sa = Clamp(sat2, 0.55f, 0.90f); }
                else { accentHue = baseHue + 35f + 26f * r3; sa = 0.80f; }
            }
            else if (found)
            {
                baseHue = hue1 + (r1 - 0.5f) * 8f;
                sb = Clamp(sat1, 0.48f, 0.80f);
                if (has2) { accentHue = hue2; sa = Clamp(sat2, 0.55f, 0.90f); }
                else { accentHue = baseHue + 35f + 26f * r3; sa = 0.80f; }
            }
            else
            {
                baseHue = HashHue(g.Id ?? g.Title ?? "noah");
                sb = 0.62f;
                accentHue = baseHue + 35f + 26f * r3;
                sa = 0.80f;
            }

            Color c1 = Hsv(baseHue - 16f, sb * 0.86f, 0.43f);
            Color c2 = Hsv(baseHue + 4f, sb, 0.24f);
            Color c3 = Hsv(baseHue + 26f, sb * 0.92f, 0.095f);
            Color cGlow = Hsv(baseHue + 6f, Math.Min(0.92f, sb + 0.12f), 0.98f);
            Color cAcc = Hsv(accentHue, sa, 0.90f);
            Color cInk = Color.FromArgb(255, 5, 7, 18);

            float hs = H * (0.99f + 0.11f * r3);          // heroi quadrado, quase a altura toda
            float x0 = W - hs - 2f - 8f * r4;             // colado na direita, sem cortar o icone
            float y0 = (H - hs) / 2f + (r1 - 0.5f) * 12f;
            float hcx = x0 + hs * 0.5f, hcy = y0 + hs * 0.5f;

            var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            try
            {
                using (var gfx = Graphics.FromImage(bmp))
                {
                    gfx.SmoothingMode = SmoothingMode.AntiAlias;
                    gfx.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gfx.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gfx.CompositingQuality = CompositingQuality.HighQuality;
                    gfx.Clear(Color.FromArgb(255, 8, 9, 20));

                    // 1) fundo em degrade
                    var bgRect = new RectangleF(-2f, -2f, W + 4f, H + 4f);
                    using (var br = new LinearGradientBrush(bgRect, c1, c3, 18f + 18f * r1))
                    {
                        var bl = new ColorBlend(3);
                        bl.Colors = new Color[] { c1, c2, c3 };
                        bl.Positions = new float[] { 0f, 0.45f, 1f };
                        br.InterpolationColors = bl;
                        gfx.FillRectangle(br, bgRect);
                    }

                    // 2) feixes diagonais de luz
                    float bang = 122f + 12f * r2;
                    DrawBeam(gfx, W * (0.78f + 0.16f * r4), -H * 0.20f, H * 2.6f, H * (0.22f + 0.10f * r2), bang, cGlow, 44);
                    DrawBeam(gfx, W * (0.98f + 0.08f * r2), -H * 0.10f, H * 2.4f, H * 0.10f, bang + 3f, cGlow, 30);
                    DrawBeam(gfx, W * 0.60f, -H * 0.25f, H * 2.6f, H * 0.045f, bang - 2f, Color.White, 24);

                    // 3) brilhos (luz principal atras do heroi + cor de destaque do icone):
                    //    ficam numa camada 1/4 do tamanho e sao esticados (bem mais rapido, mesmo visual)
                    using (var glowLayer = new Bitmap(W / 4, H / 4, PixelFormat.Format32bppArgb))
                    {
                        using (var gg = Graphics.FromImage(glowLayer))
                        {
                            gg.SmoothingMode = SmoothingMode.AntiAlias;
                            gg.Clear(Color.Transparent);
                            Blob(gg, hcx / 4f, hcy / 4f, hs * 0.92f / 4f, hs * 0.86f / 4f, A(cGlow, 102));
                            Blob(gg, W * 0.06f / 4f, H * 1.04f / 4f, W * 0.40f / 4f, H * 0.58f / 4f, A(cAcc, 74));
                            Blob(gg, W * 1.00f / 4f, -H * 0.04f / 4f, W * 0.34f / 4f, H * 0.42f / 4f, A(cGlow, 44));
                            Blob(gg, hcx / 4f, H * 0.50f / 4f, hs * 0.60f / 4f, H * 0.60f / 4f, Color.FromArgb(86, 3, 4, 12));
                        }
                        gfx.DrawImage(glowLayer, new Rectangle(0, 0, W, H), 0, 0, glowLayer.Width, glowLayer.Height, GraphicsUnit.Pixel);
                    }

                    // 4) icone fantasma (marca d'agua grande e inclinada no lado esquerdo)
                    float gs = H * (1.32f + 0.34f * r1);
                    float gcx = W * (0.15f + 0.12f * r4);
                    float gcy = H * (0.22f + 0.56f * r2);
                    DrawImageAlpha(gfx, icon, gcx, gcy, gs, gs, 0.075f + 0.04f * r3, -16f + 32f * r2);

                    // 5) aneis ao redor do heroi
                    Color ringC = Mix(cGlow, Color.White, 0.35f);
                    for (int k = 1; k <= 3; k++)
                    {
                        float rad = hs * (0.36f + 0.22f * k);
                        using (var pen = new Pen(Color.FromArgb(34 - k * 6, ringC), Math.Max(1.2f, 2.4f - k * 0.4f)))
                            gfx.DrawEllipse(pen, hcx - rad, hcy - rad, rad * 2f, rad * 2f);
                    }

                    // 6) poeira e estrelas
                    for (int i = 0; i < 46; i++)
                    {
                        float px = W * (0.03f + 0.94f * (float)rr.NextDouble());
                        float py = H * (0.03f + 0.86f * (float)rr.NextDouble());
                        float rad = 0.9f + 2.4f * (float)rr.NextDouble() * (float)rr.NextDouble();
                        int al = 30 + rr.Next(95);
                        int which = rr.Next(3);
                        Color pc = which == 0 ? cAcc : (which == 1 ? cGlow : Color.White);
                        using (var pb = new SolidBrush(Color.FromArgb(al, pc)))
                            gfx.FillEllipse(pb, px - rad, py - rad, rad * 2f, rad * 2f);
                    }
                    for (int i = 0; i < 7; i++)
                    {
                        float px = W * (0.05f + 0.90f * (float)rr.NextDouble());
                        float py = H * (0.06f + 0.70f * (float)rr.NextDouble());
                        float o = 5f + 8f * (float)rr.NextDouble();
                        using (var sp = Spark(px, py, o, o * 0.24f))
                        using (var spb = new SolidBrush(Color.FromArgb(100 + rr.Next(80), Color.White)))
                            gfx.FillPath(spb, sp);
                    }

                    // 7) fio de luz diagonal
                    DrawBeam(gfx, W * 0.92f, -H * 0.05f, H * 1.9f, Math.Max(2.5f, H * 0.007f), bang, Color.White, 86);

                    // 8) heroi: o proprio icone do jogo, grande, com a borda esquerda esfumacada
                    int hsI = (int)Math.Round(hs);
                    if (hsI < 16) hsI = 16;
                    using (var hero = new Bitmap(hsI, hsI, PixelFormat.Format32bppArgb))
                    {
                        using (var hg = Graphics.FromImage(hero))
                        {
                            hg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            hg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            hg.CompositingQuality = CompositingQuality.HighQuality;
                            DrawCover(hg, icon, new RectangleF(0, 0, hsI, hsI), 0.5f, 0.5f);
                        }
                        FadeEdges(hero, (int)(hs * (0.20f + 0.09f * r1)), 0);
                        gfx.DrawImage(hero, x0, y0, hsI, hsI);
                    }

                    // 9) acabamento: escurece as bordas para o selo e o titulo
                    using (var lg = new LinearGradientBrush(new RectangleF(0, 0, W * 0.32f, H), Color.FromArgb(84, cInk), Color.FromArgb(0, cInk), 0f))
                        gfx.FillRectangle(lg, 0, 0, W * 0.32f, H);
                    using (var tg = new LinearGradientBrush(new RectangleF(0, 0, W, H * 0.24f), Color.FromArgb(92, cInk), Color.FromArgb(0, cInk), 90f))
                        gfx.FillRectangle(tg, 0, 0, W, H * 0.24f);
                    using (var bgr = new LinearGradientBrush(new RectangleF(0, H * 0.54f, W, H * 0.46f + 1f), Color.FromArgb(0, cInk), Color.FromArgb(118, cInk), 90f))
                        gfx.FillRectangle(bgr, 0, H * 0.54f, W, H * 0.46f + 1f);
                }
                return bmp;
            }
            catch
            {
                try { bmp.Dispose(); } catch { }
                return null;
            }
        }

        // ---------------- utilitarios de desenho ----------------

        static void DrawBeam(Graphics gfx, float x, float y, float len, float thick, float angle, Color c, int alpha)
        {
            if (len < 4f || thick < 0.8f) return;
            GraphicsState st = gfx.Save();
            try
            {
                gfx.TranslateTransform(x, y);
                gfx.RotateTransform(angle);
                var r = new RectangleF(0f, -thick / 2f, len, thick);
                using (var br = new LinearGradientBrush(r, Color.FromArgb(0, c), Color.FromArgb(alpha, c), 0f))
                {
                    var bl = new ColorBlend(3);
                    bl.Colors = new Color[] { Color.FromArgb(0, c), Color.FromArgb(alpha, c), Color.FromArgb(0, c) };
                    bl.Positions = new float[] { 0f, 0.5f, 1f };
                    br.InterpolationColors = bl;
                    gfx.FillRectangle(br, r);
                }
            }
            finally { gfx.Restore(st); }
        }

        static void DrawImageAlpha(Graphics g, Image img, float cx, float cy, float w, float h, float alpha, float angle)
        {
            if (img == null || alpha <= 0f) return;
            var cm = new ColorMatrix(new float[][] {
                new float[] { 1f, 0f, 0f, 0f, 0f },
                new float[] { 0f, 1f, 0f, 0f, 0f },
                new float[] { 0f, 0f, 1f, 0f, 0f },
                new float[] { 0f, 0f, 0f, alpha, 0f },
                new float[] { 0f, 0f, 0f, 0f, 1f }
            });
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                GraphicsState st = g.Save();
                try
                {
                    g.TranslateTransform(cx, cy);
                    if (angle != 0f) g.RotateTransform(angle);
                    var dr = new Rectangle((int)Math.Round(-w / 2f), (int)Math.Round(-h / 2f), Math.Max(1, (int)Math.Round(w)), Math.Max(1, (int)Math.Round(h)));
                    g.DrawImage(img, dr, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
                finally { g.Restore(st); }
            }
        }

        static void DrawCover(Graphics g, Image img, RectangleF dest, float fx, float fy)
        {
            if (img == null || dest.Width <= 0f || dest.Height <= 0f) return;
            float ia = img.Width / (float)Math.Max(1, img.Height);
            float da = dest.Width / Math.Max(0.01f, dest.Height);
            RectangleF src;
            if (ia > da)
            {
                float nw = img.Height * da;
                src = new RectangleF((img.Width - nw) * fx, 0f, nw, img.Height);
            }
            else
            {
                float nh = img.Width / da;
                src = new RectangleF(0f, (img.Height - nh) * fy, img.Width, nh);
            }
            g.DrawImage(img, dest, src, GraphicsUnit.Pixel);
        }

        static void Blob(Graphics g, float cx, float cy, float rx, float ry, Color c)
        {
            if (rx <= 2f || ry <= 2f || c.A <= 0) return;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(cx, cy);
                    pg.CenterColor = c;
                    pg.SurroundColors = new Color[] { Color.FromArgb(0, c.R, c.G, c.B) };
                    g.FillPath(pg, path);
                }
            }
        }

        static GraphicsPath Spark(float cx, float cy, float outer, float inner)
        {
            var pts = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                float rad = (i % 2 == 0) ? outer : inner;
                double ang = -Math.PI / 2.0 + i * Math.PI / 4.0;
                pts[i] = new PointF(cx + (float)(Math.Cos(ang) * rad), cy + (float)(Math.Sin(ang) * rad));
            }
            var p = new GraphicsPath();
            p.AddPolygon(pts);
            return p;
        }

        // esfuma as bordas (esquerda/direita) em alfa, para fundir a arte com o fundo
        static void FadeEdges(Bitmap bmp, int left, int right)
        {
            if (left <= 0 && right <= 0) return;
            int w = bmp.Width, h = bmp.Height;
            int fl = Math.Min(Math.Max(0, left), w), fr = Math.Min(Math.Max(0, right), w);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] buf = new byte[stride * h];
                Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                int[] facL = new int[fl];
                int[] facR = new int[fr];
                for (int x = 0; x < fl; x++) { float t = x / (float)fl; t = t * t * (3f - 2f * t); facL[x] = (int)Math.Round(t * 255f); }
                for (int x = 0; x < fr; x++) { float t = x / (float)fr; t = t * t * (3f - 2f * t); facR[x] = (int)Math.Round(t * 255f); }
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < fl; x++)
                    {
                        int i = row + x * 4 + 3;
                        buf[i] = (byte)((buf[i] * facL[x]) / 255);
                    }
                    for (int x = 0; x < fr; x++)
                    {
                        int i = row + (w - 1 - x) * 4 + 3;
                        buf[i] = (byte)((buf[i] * facR[x]) / 255);
                    }
                }
                Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(data); }
        }

        // ---------------- cores ----------------

        // descobre a cor dominante (e uma cor de destaque) do icone
        static void Palette(Bitmap src, out float hue1, out float sat1, out float hue2, out float sat2, out bool found, out bool has2, out float w2)
        {
            hue1 = 0f; sat1 = 0.6f; hue2 = 0f; sat2 = 0.8f; found = false; has2 = false; w2 = 0f;
            const int BINS = 24;
            float[] hist = new float[BINS];
            float[] satSum = new float[BINS];
            try
            {
                var rect = new Rectangle(0, 0, src.Width, src.Height);
                BitmapData data = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = data.Stride, w = src.Width, h = src.Height;
                    byte[] buf = new byte[stride * h];
                    Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                    for (int y = 0; y < h; y += 3)
                    {
                        int row = y * stride;
                        for (int x = 0; x < w; x += 3)
                        {
                            int i = row + x * 4;
                            if (buf[i + 3] < 128) continue;
                            int b = buf[i], g = buf[i + 1], r = buf[i + 2];
                            int mx = Math.Max(r, Math.Max(g, b));
                            if (mx < 45) continue;
                            int mn = Math.Min(r, Math.Min(g, b));
                            int d = mx - mn;
                            if (d * 100 < mx * 32) continue; // ignora cinza/branco/preto
                            float s = d / (float)mx;
                            float v = mx / 255f;
                            float hh;
                            if (mx == r) hh = 60f * (((g - b) / (float)d) % 6f);
                            else if (mx == g) hh = 60f * ((b - r) / (float)d + 2f);
                            else hh = 60f * ((r - g) / (float)d + 4f);
                            if (hh < 0f) hh += 360f;
                            int bin = ((int)(hh / 15f)) % BINS;
                            if (bin < 0) bin += BINS;
                            float wt = s * v;
                            hist[bin] += wt;
                            satSum[bin] += s * wt;
                        }
                    }
                }
                finally { src.UnlockBits(data); }
            }
            catch { }

            float[] sm = new float[BINS];
            for (int i = 0; i < BINS; i++)
                sm[i] = hist[(i + BINS - 1) % BINS] * 0.42f + hist[i] + hist[(i + 1) % BINS] * 0.42f;
            int b1 = -1; float v1 = 0f;
            for (int i = 0; i < BINS; i++) if (sm[i] > v1) { v1 = sm[i]; b1 = i; }
            if (b1 < 0 || v1 < 4f) return;

            found = true;
            hue1 = b1 * 15f + 7.5f;
            float tot1 = hist[(b1 + BINS - 1) % BINS] + hist[b1] + hist[(b1 + 1) % BINS];
            float ss1 = satSum[(b1 + BINS - 1) % BINS] + satSum[b1] + satSum[(b1 + 1) % BINS];
            sat1 = tot1 > 0.0001f ? ss1 / tot1 : 0.6f;

            int b2 = -1; float v2 = 0f;
            for (int k = 4; k <= BINS - 4; k++)
            {
                int i = (b1 + k) % BINS;
                if (sm[i] > v2) { v2 = sm[i]; b2 = i; }
            }
            if (b2 >= 0 && v2 >= v1 * 0.22f)
            {
                has2 = true;
                w2 = v2 / Math.Max(0.0001f, v1);
                hue2 = b2 * 15f + 7.5f;
                float tot2 = hist[(b2 + BINS - 1) % BINS] + hist[b2] + hist[(b2 + 1) % BINS];
                float ss2 = satSum[(b2 + BINS - 1) % BINS] + satSum[b2] + satSum[(b2 + 1) % BINS];
                sat2 = tot2 > 0.0001f ? ss2 / tot2 : 0.8f;
            }
        }

        static Color A(Color c, int a) { return Color.FromArgb(a, c); }

        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }

        static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        static Color Hsv(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            s = Clamp(s, 0f, 1f); v = Clamp(v, 0f, 1f);
            float c = v * s;
            float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
            float m = v - c;
            float r = 0, g = 0, b = 0;
            if (h < 60f) { r = c; g = x; }
            else if (h < 120f) { r = x; g = c; }
            else if (h < 180f) { g = c; b = x; }
            else if (h < 240f) { g = x; b = c; }
            else if (h < 300f) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(255, (int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        static uint Fnv(string s)
        {
            uint h = 2166136261u;
            if (s != null) foreach (char ch in s) { h ^= ch; h *= 16777619u; }
            return h;
        }

        static float HashHue(string s) { return (float)(Fnv(s ?? "") % 360u); }
    }
}
