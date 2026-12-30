// ============================================================
//  NOAH PLAY - desenho: utilitarios, fundo, cabecalho e abas
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        // ---------- paleta ----------
        static Color Accent1 = Color.FromArgb(91, 220, 231);
        static Color Accent2 = Color.FromArgb(151, 151, 241);
        static Color Accent3 = Color.FromArgb(187, 151, 238);
        static readonly Color TextMain = Color.FromArgb(244, 246, 255);
        static readonly Color TextSub = Color.FromArgb(184, 195, 219);
        static readonly Color TextMuted = Color.FromArgb(157, 170, 198);
        static readonly Color Good = Color.FromArgb(74, 222, 128);
        static readonly Color Warn = Color.FromArgb(251, 191, 36);

        float toastStart = 0;

        // ================= utilitarios de desenho =================

        Font F(string family, float px, FontStyle st)
        {
            bool medium = family == "Segoe UI" && st == FontStyle.Bold && px < 21f;
            if (medium) { family = "Segoe UI Semibold"; st = FontStyle.Regular; }
            string key = family + "|" + px.ToString("0.##", CultureInfo.InvariantCulture) + "|" + (int)st;
            Font f;
            if (!fontCache.TryGetValue(key, out f))
            {
                f = new Font(family, Math.Max(4f, px), st, GraphicsUnit.Pixel);
                fontCache[key] = f;
            }
            return f;
        }

        void ClearFonts()
        {
            foreach (var kv in fontCache) { try { kv.Value.Dispose(); } catch { } }
            fontCache.Clear();
        }

        static Color A(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B);
        }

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

        static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        static Color Hsv(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            s = Clamp01(s); v = Clamp01(v);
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

        static float HueOf(string s)
        {
            uint h = 2166136261;
            if (s != null) foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return (float)(h % 360);
        }

        static Color SourceColor(string s)
        {
            switch (s)
            {
                case "Steam": return Color.FromArgb(74, 176, 255);
                case "Riot": return Color.FromArgb(255, 86, 104);
                case "Xbox": return Color.FromArgb(74, 222, 128);
                case "Epic": return Color.FromArgb(226, 232, 248);
                case "GOG": return Color.FromArgb(186, 140, 255);
                case "Ubisoft": return Color.FromArgb(96, 150, 255);
                default: return Color.FromArgb(255, 186, 96);
            }
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.6f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath SparkPath(float cx, float cy, float outer, float inner)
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

        static GraphicsPath StarPath(float cx, float cy, float outer, float inner)
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                float rad = (i % 2 == 0) ? outer : inner;
                double ang = -Math.PI / 2.0 + i * Math.PI / 5.0;
                pts[i] = new PointF(cx + (float)(Math.Cos(ang) * rad), cy + (float)(Math.Sin(ang) * rad));
            }
            var p = new GraphicsPath();
            p.AddPolygon(pts);
            return p;
        }

        static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad))
            using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            using (var p = Round(r, rad))
            using (var pen = new Pen(c, Math.Max(1f, w))) g.DrawPath(pen, p);
        }

        static void Cover(Graphics g, Image img, RectangleF dest)
        {
            if (img == null) return;
            float ia = (float)img.Width / Math.Max(1, img.Height);
            float da = dest.Width / Math.Max(1f, dest.Height);
            RectangleF src;
            if (ia > da)
            {
                float nw = img.Height * da;
                src = new RectangleF((img.Width - nw) / 2f, 0, nw, img.Height);
            }
            else
            {
                float nh = img.Width / da;
                src = new RectangleF(0, (img.Height - nh) / 2f, img.Width, nh);
            }
            g.DrawImage(img, dest, src, GraphicsUnit.Pixel);
        }

        // Capa sem bordas nas laterais. Capas mais largas que o cartao aparecem inteiras, encostadas no
        // topo: a sobra fica embaixo (reflexo da propria imagem), escondida pelo degrade do titulo.
        static void CoverWhole(Graphics g, Image img, RectangleF dest)
        {
            float shape = (float)img.Width / Math.Max(1, img.Height);
            float target = dest.Width / Math.Max(1f, dest.Height);
            if (shape <= target * 1.03f) { Cover(g, img, dest); return; }
            // artes panoramicas demais ainda perdem um pouco dos lados
            float shown = Math.Min(shape, target * 1.25f);
            float height = dest.Width / shown;
            Cover(g, img, new RectangleF(dest.X, dest.Y, dest.Width, height));
            GraphicsState state = g.Save();
            g.SetClip(new RectangleF(dest.X, dest.Y + height - 1f, dest.Width, dest.Height - height + 1f), CombineMode.Intersect);
            g.TranslateTransform(0f, 2f * (dest.Y + height) - 2f);
            g.ScaleTransform(1f, -1f);
            Cover(g, img, new RectangleF(dest.X, dest.Y, dest.Width, height));
            g.Restore(state);
        }

        static float TextW(Graphics g, string text, Font f)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            return g.MeasureString(text, f, 4000, StringFormat.GenericTypographic).Width;
        }

        // desenha texto: singleLine=true -> uma linha com "..." ; false -> quebra em linhas com "..."
        static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment hAlign, StringAlignment vAlign, bool singleLine)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0) return;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var b = new SolidBrush(color))
            {
                sf.Alignment = hAlign;
                sf.LineAlignment = vAlign;
                sf.FormatFlags |= StringFormatFlags.NoClip;
                if (singleLine)
                {
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                }
                else
                {
                    sf.Trimming = StringTrimming.EllipsisWord;
                }
                g.DrawString(text, font, b, rect, sf);
            }
        }

        // desenha texto quebrado em linhas a partir de (x,y) e devolve a altura usada
        static float DrawWrapped(Graphics g, string text, Font font, Color color, float x, float y, float width)
        {
            if (string.IsNullOrEmpty(text) || width <= 4f) return 0f;
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(color))
            {
                sf.Trimming = StringTrimming.None;
                SizeF sz = g.MeasureString(text, font, new SizeF(width, 4000f), sf);
                g.DrawString(text, font, b, new RectangleF(x, y, width, sz.Height + 6f), sf);
                return sz.Height;
            }
        }

        static float MeasureWrapped(Graphics g, string text, Font font, float width)
        {
            if (string.IsNullOrEmpty(text) || width <= 4f) return 0f;
            using (var sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.None;
                return g.MeasureString(text, font, new SizeF(width, 4000f), sf).Height;
            }
        }

        void Blob(Graphics g, float cx, float cy, float rx, float ry, Color c)
        {
            if (rx <= 2f || ry <= 2f) return;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(cx, cy);
                    pg.CenterColor = c;
                    pg.SurroundColors = new Color[] { A(c, 0) };
                    g.FillPath(pg, path);
                }
            }
        }

        // ================= fundo =================

        Frame bgCache;

        void ClearBgCache()
        {
            if (bgCache != null) { try { bgCache.Dispose(); } catch { } bgCache = null; }
        }

        void ClearBackdropCaches()
        {
            ClearBgCache();
            ClearCardCache();
            ClearSceneCache();
        }

        void EnsureBgCache(int pw, int ph)
        {
            if (bgCache == null || bgCache.Width != pw || bgCache.Height != ph) BuildBgCache(pw, ph);
        }

        // o fundo (degrade + brilhos) nao muda; fica guardado em um bitmap para desenhar rapido
        void BuildBgCache(int pw, int ph)
        {
            ClearBgCache();
            float w = W, h = H;
            Frame bmp = new Frame(pw, ph);
            using (Graphics bg = Graphics.FromImage(bmp.Bmp))
            {
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                DrawSkinScene(bg, bmp.Bmp, w, h);
            }
            bgCache = bmp;
        }

        // estrelas da abertura; o fundo ja foi copiado para o quadro em OnPaint
        void DrawSplashStars(Graphics g)
        {
            float w = W, h = H;
            using (var sb = new SolidBrush(Color.White))
            {
                for (int i = 0; i < stars.Length; i++)
                {
                    Star s = stars[i];
                    float a = s.A * (0.5f + 0.5f * (float)Math.Sin(time * s.Sp + s.Ph));
                    if (a <= 3f) continue;
                    sb.Color = A(Look.Dust, (int)a);
                    float r = s.R * U;
                    g.FillEllipse(sb, s.X * w - r, s.Y * h - r, r * 2f, r * 2f);
                }
            }
        }

        // ================= cabecalho =================

        float ChipWidth(Graphics g, string text, Font font, bool dot)
        {
            float u = U;
            return TextW(g, text, font) + 28f * u + (dot ? 15f * u : 0f);
        }

        float DrawChip(Graphics g, string text, Color dot, float right, float y, float h, bool accent)
        {
            float u = U;
            var font = F("Segoe UI", 12.5f * u, FontStyle.Bold);
            bool hasDot = dot != Color.Empty;
            float w = ChipWidth(g, text, font, hasDot);
            var r = new RectangleF(right - w, y, w, h);
            float rad = h / 2f;
            using (var path = Round(r, rad))
            {
                using (var fill = new SolidBrush(accent ? Mix(A(Look.PanelBottom, 200), A(Accent1, 200), 0.22f) : A(Look.PanelBottom, 185))) g.FillPath(fill, path);
                using (var pen = new Pen(accent ? Color.FromArgb(120, Accent1) : Color.FromArgb(42, 255, 255, 255), Math.Max(1f, 1.1f * u))) g.DrawPath(pen, path);
            }
            float x = r.X + 14f * u;
            if (hasDot)
            {
                float ds = 8f * u;
                float dy = y + h / 2f - ds / 2f;
                if (dot == Warn && !scanning) { /* status normal */ }
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, x, dy, ds, ds);
                x += ds + 7f * u;
            }
            DrawText(g, text, font, accent ? Color.FromArgb(245, 228, 248, 255) : Color.FromArgb(224, 206, 216, 242),
                new RectangleF(x, y, TextW(g, text, font) + 4f * u, h), StringAlignment.Near, StringAlignment.Center, true);
            return r.X - 9f * u;
        }

        void DrawHeader(Graphics g, LayoutInfo l)
        {
            float u = U;
            // Somente o simbolo, bem no meio. Com a ajuda ou a confirmacao abertas ele vai
            // para o cache (fica por baixo do escurecido); fora disso e animado por cima.
            if (showHelp || exitConfirm) DrawHeaderLogo(g, l);

            DrawProfilePlate(g, l.Header.X, l.Header.Y, false);

            // linha 1: relogio em destaque
            float left = DrawClock(g, l.Header.Right, l.Header.Y) - 12f * u;
            float limit = W / 2f + 63f * u; // livre para a logo do meio

            // linha 2: demais informacoes, todas do mesmo tamanho
            float h = 30f * u, y = l.Header.Bottom - h, upperY = l.Header.Y + (62f * u - h) / 2f;
            var font = F("Segoe UI", 12.5f * u, FontStyle.Bold);
            float right = l.Header.Right;
            for (int i = Scanner.DriveList.Count - 1; i >= 0; i--)
            {
                DriveMeta dm = Scanner.DriveList[i];
                Color dot = dm.Known ? (dm.IsSsd ? Accent1 : Warn) : Color.FromArgb(140, 152, 192);
                HeaderChip(g, dm.ChipText(), dot, false, font, limit, y, upperY, h, ref right, ref left);
            }
            if (pad.Connected && batteryShown >= 0) BatteryHeaderChip(g, font, limit, y, upperY, h, ref right, ref left);
            else HeaderChip(g, pad.Connected ? "Controle conectado" : "Controle: teclado", pad.Connected ? Good : Color.FromArgb(140, 152, 192), false, font, limit, y, upperY, h, ref right, ref left);
            HeaderChip(g, sunshineOn ? "Sunshine ligado" : "Sunshine desligado", sunshineOn ? Good : Warn, !sunshineOn, font, limit, y, upperY, h, ref right, ref left);
            if (scanning && viewGames.Count > 0)
            {
                float pulse = 0.55f + 0.45f * (float)Math.Sin(time * 5f);
                HeaderChip(g, artLoading ? "Carregando capas..." : "Procurando jogos...", A(Accent1, (int)(120 + 135 * pulse)), false, font, limit, y, upperY, h, ref right, ref left);
            }
        }

        // Coloca na linha de baixo; se nao couber (muitos discos), vai para o lado do relogio.
        void HeaderChip(Graphics g, string text, Color dot, bool accent, Font font, float limit, float y, float upperY, float h, ref float right, ref float upperRight)
        {
            float need = ChipWidth(g, text, font, true);
            if (right - need >= limit) right = DrawChip(g, text, dot, right, y, h, accent);
            else if (upperRight - need >= limit) upperRight = DrawChip(g, text, dot, upperRight, upperY, h, accent);
        }

        // ================= bateria do controle =================

        const float BatteryIconW = 30f;

        string BatteryText() { return "Controle " + batteryShown + "%"; }

        float BatteryChipWidth(Graphics g, Font font)
        {
            return ChipWidth(g, BatteryText(), font, false) + (BatteryIconW + 8f) * U;
        }

        void BatteryHeaderChip(Graphics g, Font font, float limit, float y, float upperY, float h, ref float right, ref float upperRight)
        {
            float need = BatteryChipWidth(g, font);
            if (right - need >= limit) right = DrawBatteryChip(g, font, right, y, h);
            else if (upperRight - need >= limit) upperRight = DrawBatteryChip(g, font, upperRight, upperY, h);
        }

        // pilula com o desenho da pilha cheia na proporcao da carga e o numero ao lado
        float DrawBatteryChip(Graphics g, Font font, float right, float y, float h)
        {
            float u = U, w = BatteryChipWidth(g, font);
            bool low = batteryShown <= 20;
            var r = new RectangleF(right - w, y, w, h);
            using (var path = Round(r, h / 2f))
            {
                using (var fill = new SolidBrush(A(Look.PanelBottom, 185))) g.FillPath(fill, path);
                using (var pen = new Pen(low ? A(Warn, 150) : Color.FromArgb(42, 255, 255, 255), Math.Max(1f, 1.1f * u))) g.DrawPath(pen, path);
            }
            var body = new RectangleF(r.X + 14f * u, y + h / 2f - 7f * u, (BatteryIconW - 3f) * u, 14f * u);
            using (var path = Round(body, 3.5f * u))
            using (var pen = new Pen(Color.FromArgb(215, 226, 234, 255), Math.Max(1f, 1.4f * u))) g.DrawPath(pen, path);
            FillRound(g, new RectangleF(body.Right + 1f * u, y + h / 2f - 3f * u, 2.5f * u, 6f * u), 1f * u, Color.FromArgb(215, 226, 234, 255));
            float room = body.Width - 5f * u;
            FillRound(g, new RectangleF(body.X + 2.5f * u, body.Y + 2.5f * u, Math.Max(2f * u, room * batteryShown / 100f), body.Height - 5f * u), 1.5f * u, low ? Warn : Good);
            float x = body.Right + 12f * u;
            DrawText(g, BatteryText(), font, Color.FromArgb(224, 206, 216, 242),
                new RectangleF(x, y, TextW(g, BatteryText(), font) + 4f * u, h), StringAlignment.Near, StringAlignment.Center, true);
            return r.X - 9f * u;
        }

        int clockMinute = -1;

        // Relogio: hora grande no degrade da skin, com o dia da semana e a data ao lado.
        // Devolve o x da borda esquerda.
        float DrawClock(Graphics g, float right, float top)
        {
            float u = U;
            DateTime now = DateTime.Now;
            clockMinute = now.Minute;
            var pt = new CultureInfo("pt-BR");
            string hour = now.ToString("HH:mm");
            string week = now.ToString("dddd", pt);
            week = char.ToUpper(week[0], pt) + week.Substring(1);
            string date = now.Day + " de " + now.ToString("MMMM", pt);
            Font hourFont = F("Segoe UI", 46f * u, FontStyle.Bold);
            Font weekFont = F("Segoe UI", 17f * u, FontStyle.Bold);
            Font dateFont = F("Segoe UI", 14f * u, FontStyle.Regular);
            float hourW = TextW(g, hour, hourFont) + 4f * u;
            float textW = Math.Max(TextW(g, week, weekFont), TextW(g, date, dateFont)) + 4f * u;
            float side = 20f * u, gap = 16f * u, height = 62f * u;
            float width = side + textW + gap * 2f + hourW + side;
            var r = new RectangleF(right - width, top, width, height);

            // placa com brilho leve na cor da skin
            FillRound(g, RectangleF.Inflate(r, 4f * u, 4f * u), 20f * u, A(Accent1, 14));
            using (var path = Round(r, 16f * u))
            using (var fill = new LinearGradientBrush(new RectangleF(r.X - 1f, r.Y - 1f, r.Width + 2f, r.Height + 2f), A(Accent1, 16), A(Accent1, 58), 0f))
            using (var line = new LinearGradientBrush(new RectangleF(r.X - 2f, r.Y - 2f, r.Width + 4f, r.Height + 4f), A(Accent2, 90), A(Accent1, 215), 0f))
            using (var pen = new Pen(line, Math.Max(1f, 1.4f * u)))
            {
                // fundo claro atras: uma base escura mantem a data legivel
                using (var back = new SolidBrush(A(Look.PanelBottom, 175))) g.FillPath(back, path);
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            float x = r.X + side;
            DrawText(g, week, weekFont, Color.FromArgb(250, 244, 248, 255), new RectangleF(x, r.Y + 9f * u, textW, 24f * u), StringAlignment.Far, StringAlignment.Center, true);
            DrawText(g, date, dateFont, Mix(Accent1, Color.White, 0.45f), new RectangleF(x, r.Y + 32f * u, textW, 20f * u), StringAlignment.Far, StringAlignment.Center, true);
            x += textW + gap;
            using (var pen = new Pen(A(Accent1, 170), Math.Max(1f, 2f * u)))
                g.DrawLine(pen, x, r.Y + 14f * u, x, r.Bottom - 14f * u);
            x += gap;
            var hr = new RectangleF(x, r.Y, hourW, r.Height);
            using (var brush = new LinearGradientBrush(new RectangleF(hr.X, hr.Y, Math.Max(4f, hr.Width), hr.Height), Color.White, Mix(Accent1, Color.White, 0.12f), 90f))
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(hour, hourFont, brush, hr, sf);
            }
            return r.X;
        }

        // ================= abas de categoria =================

        int CategoryCount(string cat)
        {
            int n = 0;
            foreach (var g in allGames) if (InCategory(g, cat)) n++;
            return n;
        }

        void DrawTabs(Graphics g, LayoutInfo l)
        {
            tabHits.Clear();
            float u = U;
            float x = l.Tabs.X, y = l.Tabs.Y + 4f * u, h = 36f * u;
            var font = F("Segoe UI", 13.5f * u, FontStyle.Bold);
            // com muitas lojas as abas encolhem, para nenhuma ficar de fora
            float total = -9f * u;
            foreach (string c in categories) total += TextW(g, c + "  " + CategoryCount(c), font) + 39f * u;
            float fit = 1f;
            if (total > l.Tabs.Width) { fit = Math.Max(0.7f, l.Tabs.Width / total); font = F("Segoe UI", 13.5f * u * fit, FontStyle.Bold); }
            foreach (string c in categories)
            {
                string full = c + "  " + CategoryCount(c);
                float tw = TextW(g, full, font);
                float w = tw + 30f * u * fit;
                if (x + w > l.Tabs.Right + 2f * u) break;
                var r = new RectangleF(x, y, w, h);
                bool active = c == category;
                using (var path = Round(r, h / 2f))
                {
                    if (active)
                    {
                        using (var br = new LinearGradientBrush(new RectangleF(r.X - 2f, r.Y, r.Width + 4f, r.Height), Accent1, Accent2, 0f)) g.FillPath(br, path);
                    }
                    else
                    {
                        using (var fill = new SolidBrush(A(Look.PanelBottom, 170))) g.FillPath(fill, path);
                        using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1f, 1.1f * u))) g.DrawPath(pen, path);
                    }
                }
                Color tc = active ? Color.FromArgb(255, 10, 14, 40) : Color.FromArgb(226, 198, 208, 238);
                DrawText(g, full, font, tc, new RectangleF(r.X, r.Y, r.Width, r.Height), StringAlignment.Center, StringAlignment.Center, true);
                tabHits.Add(new Hit { Rect = r, Category = c });
                x += w + 9f * u * fit;
            }
        }
    }
}
