// ============================================================
//  NOAH PLAY - desempenho: cache da cena parada e relogio
//  A tela inteira (fundo + biblioteca) e montada uma unica vez
//  em um bitmap opaco. Enquanto nada muda, cada quadro e so uma
//  copia rapida + as estrelas que aparecem nos espacos vazios.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        // intervalos do timer de desenho (ms)
        const int ActiveInterval = 15;   // animacoes (abertura, abrindo jogo, rolagem, avisos)
        const int IdleInterval = 100;    // parado: estrelas e relogio a 10 quadros por segundo
        const int PadFast = 15;          // leitura do controle na biblioteca
        const int PadSlow = 50;          // leitura do controle com um jogo aberto
        const int LogoRestInterval = 66;     // logo depois de um tempo sem mexer: metade dos quadros
        const double LogoRestAfterMs = 20000;
        string chromeKey = "";
        const int HiddenInterval = 250;  // minimizado / sem foco: quase nao acorda

        // ---------------- memoria de volta para o jogo ----------------
        // Com um jogo na frente (ou o Noah minimizado / atras de outro programa), tudo que e
        // so desenho pronto pode ser solto: e refeito sozinho quando o Noah volta.
        const double TrimAfterGameMs = 8000;    // deixa a passagem para o jogo terminar
        const double TrimAfterAwayMs = 60000;
        double awaySinceMs = -1;
        bool trimmed;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        void TrimWhenAway(bool backgroundGame, double nowMs)
        {
            bool away = assist == null && feedback == null && pinForm == null && !splashActive && !Focused &&
                (backgroundGame || WindowState == FormWindowState.Minimized || (!TopMost && launching == null && !HomeOnScreen));
            if (!away) { awaySinceMs = -1; trimmed = false; return; }
            if (awaySinceMs < 0) awaySinceMs = nowMs;
            if (trimmed || nowMs - awaySinceMs < (backgroundGame ? TrimAfterGameMs : TrimAfterAwayMs)) return;
            trimmed = true;
            try
            {
                ClearBackdropCaches();
                ClearLogoThumbs();
                if (idleLogoBuffer != null) { idleLogoBuffer.Dispose(); idleLogoBuffer = null; }
                DisposePaintBuffer();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
            }
            catch (Exception ex) { Log.Error("soltar memoria", ex); }
        }

        Frame sceneCache;       // camada da biblioteca com fundo transparente
        Frame fullCache;        // cena completa opaca (fundo + biblioteca, sem estrelas)
        int sceneCacheW, sceneCacheH;
        string sceneKey = "";
        int bgStamp = 0, sceneBgStamp = 0; // o fundo trocou sem a biblioteca trocar
        int sceneArtEpoch = 0;
        readonly List<int> sceneStars = new List<int>();   // estrelas visiveis nos espacos vazios
        readonly List<Color> sceneStarBg = new List<Color>(); // cor do fundo atras de cada estrela visivel

        readonly Stopwatch frameClock = Stopwatch.StartNew();
        double lastFrameMs = 0;

        // qualquer Invalidate() dado pela logica tambem acorda o timer para 30 fps
        // (o OnTick usa base.Invalidate() para nao forcar quadros quando esta parado)
        new void Invalidate()
        {
            idleOnlyFrame = false;
            if (timer != null && timer.Interval > ActiveInterval) timer.Interval = ActiveInterval;
            base.Invalidate();
        }

        void ClearSceneCache()
        {
            if (sceneCache != null) { try { sceneCache.Dispose(); } catch { } sceneCache = null; }
            if (fullCache != null) { try { fullCache.Dispose(); } catch { } fullCache = null; }
            sceneCacheW = 0;
            sceneCacheH = 0;
            sceneKey = "";
            chromeKey = "";
            detailKey = null;
            sceneStars.Clear();
            sceneStarBg.Clear();
        }

        string SceneKey()
        {
            DateTime now = DateTime.Now;
            Game c = Current;
            int sw = (int)Math.Round(scrollY * 3f);
            int minute = now.Hour * 60 + now.Minute;
            return ((int)Math.Round(W)) + "x" + ((int)Math.Round(H)) + "|" + selected + "|" + recentId + "|" + viewGames.Count + "|" + allGames.Count +
                "|" + (scanning ? 1 : 0) + (artLoading ? 2 : 0) + (showHelp ? 4 : 0) + (exitConfirm ? 8 : 0) +
                (PadHints ? 128 : 0) + (pad.Connected ? 16 : 0) + (sunshineOn ? 32 : 0) + (launching != null ? 64 : 0) +
                "|" + manualPage + "|" + batteryShown + "|" + sw + "|" + minute + "|" + category + "|" + categories.Count + "|" + config.Favorites.Count +
                "|" + (c != null ? c.Id : "") + "|" + (c != null && c.Favorite ? 1 : 0) + "|" +
                (c != null ? c.PlayCount + ":" + c.LastPlayed : "") + "|" + sceneArtEpoch + "|" + CardTop.ToArgb();
        }

        // redesenha a cena parada quando algo mudou (troca de jogo, categoria, rolagem, aviso...)
        void EnsureSceneCache()
        {
            string key = SceneKey();
            int pw = Math.Max(1, (int)Math.Round(W)), ph = Math.Max(1, (int)Math.Round(H));
            bool same = fullCache != null && sceneKey == key && sceneCacheW == pw && sceneCacheH == ph;
            if (same && sceneBgStamp == bgStamp) return;

            if (sceneCache == null || sceneCacheW != pw || sceneCacheH != ph)
            {
                ClearSceneCache();
                sceneCache = new Frame(pw, ph);
                fullCache = new Frame(pw, ph);
                sceneCacheW = pw;
                sceneCacheH = ph;
            }
            LayoutInfo l = GetLayout();
            // se so a selecao ou a rolagem mudou, redesenha apenas a grade e o painel de detalhes
            string chrome = pw + "x" + ph + "|" + allGames.Count + "|" + (scanning ? 1 : 0) + (artLoading ? 2 : 0) +
                (PadHints ? 32 : 0) + (pad.Connected ? 4 : 0) + (sunshineOn ? 8 : 0) + (launching != null ? 16 : 0) + "|" +
                DateTime.Now.Minute + "|" + batteryShown + "|" + category + "|" + categories.Count + "|" + config.Favorites.Count + "|" + sceneArtEpoch;
            bool partial = chrome == chromeKey && !showHelp && !exitConfirm;
            chromeKey = (showHelp || exitConfirm) ? "" : chrome;
            Rectangle area = partial
                ? Rectangle.FromLTRB((int)(l.Grid.X - FocusRoom) - 2, (int)(l.Detail.Y - FocusRoom), (int)(l.Detail.Right + 4f * U),
                    (int)Math.Min(Math.Ceiling(l.Grid.Bottom + FocusRoom), l.Hints.Y - 4f * U)) // sem apagar a linha fina do rodape
                : new Rectangle(0, 0, pw, ph);
            // rolando, ou com o mesmo jogo selecionado, o painel de detalhes nao muda: fica como esta
            object[] detail = DetailKey();
            bool sameDetail = partial && detailKey != null && SameItems(detail, detailKey);
            detailKey = detail;
            if (sameDetail) area.Width = (int)(l.Detail.X - 8f * U) - area.X;
            area.Intersect(new Rectangle(0, 0, pw, ph));

            // so a luz do fundo mudou (skin Vitrine): a biblioteca ja desenhada serve
            if (!same) sceneCache.Clear(area);
            if (!same) using (Graphics cg = Graphics.FromImage(sceneCache.Bmp))
            {
                cg.SetClip(area);
                cg.SmoothingMode = SmoothingMode.AntiAlias;
                cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                cg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                if (!partial)
                {
                    DrawHeader(cg, l);
                    DrawTabs(cg, l);
                }
                DrawGrid(cg, l);
                if (!sameDetail) DrawDetail(cg, l);
                if (!partial && launching == null)
                {
                    if (exitConfirm) DrawExitConfirm(cg);
                    else if (showHelp) DrawHelp(cg);
                    DrawHints(cg, l);
                }
            }

            if (sceneBgStamp != bgStamp) area = new Rectangle(0, 0, pw, ph);
            sceneBgStamp = bgStamp;
            // fundo (sem estrelas) + camada da biblioteca = cena opaca
            EnsureBgCache(pw, ph);
            fullCache.CopyFrom(bgCache, area, area.X, area.Y);
            fullCache.DrawOver(sceneCache, area);

            // so as estrelas que cairiam em cima do fundo (fora dos paineis) precisam ser animadas
            sceneStars.Clear();
            sceneStarBg.Clear();
            float u = U;
            float cw = W, ch = H;
            Bitmap scene = sceneCache.Bmp;
            for (int i = 0; i < stars.Length; i++)
            {
                Star s = stars[i];
                float x = s.X * cw, y = s.Y * ch, r = s.R * u;
                int x0 = (int)Math.Round(x - r), x1 = (int)Math.Round(x + r);
                int y0 = (int)Math.Round(y - r), y1 = (int)Math.Round(y + r);
                if (x0 < 0 || y0 < 0 || x1 >= pw || y1 >= ph) continue;
                if (scene.GetPixel(x0, y0).A != 0 || scene.GetPixel(x1, y0).A != 0 ||
                    scene.GetPixel(x0, y1).A != 0 || scene.GetPixel(x1, y1).A != 0 ||
                    scene.GetPixel((int)Math.Round(x), (int)Math.Round(y)).A != 0) continue;
                sceneStars.Add(i);
                Color bg = Color.FromArgb(10, 16, 29);
                try { bg = fullCache.Bmp.GetPixel((int)Math.Round(x), (int)Math.Round(y)); } catch { }
                sceneStarBg.Add(bg);
            }
            sceneKey = key;
        }

        // tudo que aparece no painel de detalhes (o resto ja esta na chave do quadro)
        object[] detailKey;

        object[] DetailKey()
        {
            Game c = Current;
            if (c == null) return new object[0];
            return new object[] { c, c.Banner, c.Logo, c.Icon, c.Title, c.Favorite, c.PlayCount, c.LastPlayed, CardTop, CardBot, DateTime.Today };
        }

        static bool SameItems(object[] a, object[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!object.Equals(a[i], b[i])) return false;
            return true;
        }

        // imagem no tamanho original: copia ponto a ponto, sem o filtro (lento) de redimensionar
        static void Blit(Graphics g, Bitmap img, int x, int y)
        {
            InterpolationMode mode = g.InterpolationMode;
            PixelOffsetMode offset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(img, new Rectangle(x, y, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
            g.InterpolationMode = mode;
            g.PixelOffsetMode = offset;
        }

        // redesenho economico enquanto a tela esta parada:
        // repinta so os retangulos das estrelas animadas; quando o minuto muda (relogio no topo),
        // um unico quadro inteiro e refeito.
        int lastIdleMinute = -1;
        bool idleOnlyFrame = false;   // o proximo OnPaint e so a atualizacao das estrelas

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        Rectangle StarRect(Star s, float cw, float ch, float u)
        {
            // um pouco maior que o circulo desenhado, para o antialias nao deixar rastro
            float r = s.R * u + 2.5f;
            float x = s.X * cw, y = s.Y * ch;
            int x0 = (int)Math.Floor(x - r), y0 = (int)Math.Floor(y - r);
            int x1 = (int)Math.Ceiling(x + r), y1 = (int)Math.Ceiling(y + r);
            Rectangle rc = Rectangle.FromLTRB(x0, y0, x1, y1);
            rc.Intersect(ClientRectangle);
            return rc;
        }

        void TickIdleRedraw()
        {
            int minute = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
            if (minute != lastIdleMinute || fullCache == null || sceneStars.Count == 0)
            {
                lastIdleMinute = minute;
                idleOnlyFrame = false;
                base.Invalidate();
                return;
            }
            idleOnlyFrame = true;
            float u = U, cw = W, ch = H;
            for (int k = 0; k < sceneStars.Count; k++)
            {
                Rectangle rc = StarRect(stars[sceneStars[k]], cw, ch, u);
                if (rc.Width > 0 && rc.Height > 0) base.Invalidate(rc);
            }
        }

        // atualizacao barata do quadro parado: repoe somente os retangulos das
        // estrelas a partir da cena em cache e redesenha as estrelas por cima
        // com GDI (rapido); o desenho normal continua usando GDI+ com antialias
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int colorRef);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool Ellipse(IntPtr hdc, int left, int top, int right, int bottom);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int index);

        static int BlendStarChannel(int bg, int fg, float f)
        {
            int v = (int)(bg + (fg - bg) * f + 0.5f);
            return v < 0 ? 0 : (v > 255 ? 255 : v);
        }

        static int StarColorRef(Color bg, float f)
        {
            if (f < 0f) f = 0f;
            if (f > 1f) f = 1f;
            // COLORREF = 0x00BBGGRR
            return BlendStarChannel(bg.R, Look.Dust.R, f) | (BlendStarChannel(bg.G, Look.Dust.G, f) << 8) | (BlendStarChannel(bg.B, Look.Dust.B, f) << 16);
        }

        static void FillGdiEllipse(IntPtr hdc, int left, int top, int right, int bottom, int colorRef)
        {
            IntPtr brush = CreateSolidBrush(colorRef);
            if (brush == IntPtr.Zero) return;
            IntPtr old = SelectObject(hdc, brush);
            // sem isto o Windows contorna cada pontinho com um risco preto, que aparece em fundo claro
            IntPtr pen = SelectObject(hdc, GetStockObject(8 /* NULL_PEN */));
            Ellipse(hdc, left, top, right + 1, bottom + 1);
            SelectObject(hdc, pen);
            SelectObject(hdc, old);
            DeleteObject(brush);
        }

        void PaintIdleStars(Graphics g)
        {
            if (fullCache == null) return;
            float u = U, cw = W, ch = H;
            if (!fullCache.HasGdi)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawSceneStars(g);
                return;
            }
            IntPtr dst = IntPtr.Zero;
            try
            {
                dst = g.GetHdc();
                for (int k = 0; k < sceneStars.Count; k++)
                {
                    Rectangle rc = StarRect(stars[sceneStars[k]], cw, ch, u);
                    if (rc.Width > 0 && rc.Height > 0)
                        fullCache.BlitTo(dst, rc, rc.X, rc.Y);
                }
                // estrelas: halo suave + nucleo, com a cor ja misturada ao fundo local
                for (int k = 0; k < sceneStars.Count; k++)
                {
                    Star s = stars[sceneStars[k]];
                    float a = s.A * (0.5f + 0.5f * (float)Math.Sin(time * s.Sp + s.Ph));
                    if (a <= 3f) continue;
                    Color bg = k < sceneStarBg.Count ? sceneStarBg[k] : Color.FromArgb(10, 16, 29);
                    float r = s.R * u, cx = s.X * cw, cy = s.Y * ch;
                    float f = a / 255f;
                    int x0 = (int)Math.Round(cx - r), y0 = (int)Math.Round(cy - r);
                    int x1 = (int)Math.Round(cx + r), y1 = (int)Math.Round(cy + r);
                    if (x1 <= x0) x1 = x0 + 1;
                    if (y1 <= y0) y1 = y0 + 1;
                    FillGdiEllipse(dst, x0, y0, x1, y1, StarColorRef(bg, f * 0.42f));
                    int ir = (int)Math.Round((x1 - x0) * 0.27f);
                    if (ir < 1) ir = 1;
                    int icx = (x0 + x1) / 2, icy = (y0 + y1) / 2;
                    FillGdiEllipse(dst, icx - ir, icy - ir, icx + ir, icy + ir, StarColorRef(bg, f * 0.88f));
                }
            }
            catch { }
            finally
            {
                if (dst != IntPtr.Zero) { try { g.ReleaseHdc(dst); } catch { } }
            }
        }

        // desenha as estrelas visiveis por cima do fundo livre da cena em cache
        void DrawSceneStars(Graphics g)
        {
            if (sceneStars.Count == 0) return;
            float w = W, h = H, u = U;
            using (var sb = new SolidBrush(Color.White))
            {
                for (int k = 0; k < sceneStars.Count; k++)
                {
                    Star s = stars[sceneStars[k]];
                    float a = s.A * (0.5f + 0.5f * (float)Math.Sin(time * s.Sp + s.Ph));
                    if (a <= 3f) continue;
                    sb.Color = A(Look.Dust, (int)a);
                    float r = s.R * u;
                    g.FillEllipse(sb, s.X * w - r, s.Y * h - r, r * 2f, r * 2f);
                }
            }
        }
    }
}
