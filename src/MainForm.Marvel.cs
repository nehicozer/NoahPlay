// ============================================================
//  NOAH PLAY - abertura estilo Marvel: W gigante com as artes
//  dos jogos (tela de abertura e enquanto um jogo e aberto)
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        // ---------- estado da tela de abertura (splash) ----------
        DateTime appStart = DateTime.Now;
        List<Game> splashArt = new List<Game>();
        bool splashActive = true;
        float splashFadeAt = -1f;
        DateTime splashGuardUntil = DateTime.MinValue;
        const float SplashMinSeconds = 3.2f;
        const float SplashMaxSeconds = 12f;
        const float SplashArtSeconds = 2.2f;   // tempo exibindo as capas ja carregadas
        double artReadyAt = -1;
        const float SplashFadeSeconds = 0.36f;

        bool InSplashGuard()
        {
            return DateTime.Now < splashGuardUntil;
        }

        // Letra N, em espaco normalizado 1000 x 640.
        static readonly PointF[] NShape = new PointF[] {
            new PointF(125f, 0f), new PointF(310f, 0f), new PointF(685f, 405f),
            new PointF(685f, 0f), new PointF(875f, 0f), new PointF(875f, 640f),
            new PointF(690f, 640f), new PointF(315f, 235f), new PointF(315f, 640f),
            new PointF(125f, 640f)
        };

        void EndSplash(bool guard)
        {
            if (!splashActive) return;
            splashActive = false;
            splashFadeAt = time;
            if (guard) splashGuardUntil = DateTime.Now.AddMilliseconds(500);
            lastMouseMove = time;
            Invalidate();
        }

        void SkipSplash()
        {
            EndSplash(true);
        }

        float SceneScale()
        {
            float k = Math.Min(W / 1920f, H / 1080f);
            if (k < 0.35f) k = 0.35f;
            return k;
        }

        string SplashStatusText()
        {
            if (allGames.Count == 0)
            {
                if (scanning) return "Procurando jogos instalados...";
                return "Preparando o Noah Play...";
            }
            if (scanning || artLoading) return "Carregando capas e ícones...";
            return "Tudo pronto! Abrindo sua biblioteca...";
        }

        // ================= texto com espacamento (tracking) =================

        static float TrackedCharW(Graphics g, char c, Font font, float spaceW)
        {
            if (c == ' ') return spaceW;
            return TextW(g, c.ToString(), font);
        }

        static float SpaceW(Graphics g, Font font)
        {
            float w = TextW(g, "A A", font) - 2f * TextW(g, "A", font);
            return Math.Max(1f, w);
        }

        float TrackedWidth(Graphics g, string text, Font font, float tracking)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float spaceW = SpaceW(g, font);
            float total = 0f;
            for (int i = 0; i < text.Length; i++) total += TrackedCharW(g, text[i], font, spaceW);
            return total + tracking * Math.Max(0, text.Length - 1);
        }

        float DrawTracked(Graphics g, string text, Font font, Brush brush, float cx, float y, float tracking)
        {
            if (string.IsNullOrEmpty(text) || brush == null) return 0f;
            float spaceW = SpaceW(g, font);
            int n = text.Length;
            float total = 0f;
            for (int i = 0; i < n; i++) total += TrackedCharW(g, text[i], font, spaceW);
            total += tracking * Math.Max(0, n - 1);
            float x = cx - total / 2f;
            for (int i = 0; i < n; i++)
            {
                float cw = TrackedCharW(g, text[i], font, spaceW);
                if (text[i] != ' ')
                    g.DrawString(text[i].ToString(), font, brush, x, y, StringFormat.GenericTypographic);
                x += cw + tracking;
            }
            return total;
        }

        static LinearGradientBrush TitleBrush(RectangleF r)
        {
            if (r.Width < 4f) r.Width = 4f;
            if (r.Height < 4f) r.Height = 4f;
            var br = new LinearGradientBrush(r, Color.FromArgb(255, 140, 232, 255), Color.FromArgb(255, 255, 190, 240), 0f);
            var cb = new ColorBlend(3);
            cb.Colors = new Color[] {
                Color.FromArgb(255, 140, 232, 255),
                Color.FromArgb(255, 250, 250, 255),
                Color.FromArgb(255, 255, 190, 240)
            };
            cb.Positions = new float[] { 0f, 0.5f, 1f };
            br.InterpolationColors = cb;
            return br;
        }

        // ================= textos guardados em bitmap =================
        // desenhar letra por letra com espacamento (tracking) e lento; por isso os textos
        // fixos de cada tela sao desenhados uma vez e depois so colados por cima

        class LayerEntry
        {
            public Bitmap Bmp;
            public int X, Y;
        }

        LayerEntry splashLayer;
        string splashLayerKey = "";
        float splashDotCx, splashDotCy, splashDotR;
        LayerEntry launchLayer;
        string launchLayerKey = "";
        float launchSpinCx, launchSpinCy, launchSpinR;

        void ClearLayerCache()
        {
            if (splashLayer != null) { try { splashLayer.Bmp.Dispose(); } catch { } splashLayer = null; }
            splashLayerKey = "";
            if (launchLayer != null) { try { launchLayer.Bmp.Dispose(); } catch { } launchLayer = null; }
            launchLayerKey = "";
        }

        // ================= tela de abertura =================

        void DrawSplash(Graphics g)
        {
            DrawBackground(g);
            float k = SceneScale();
            float cx = W / 2f, cy = H / 2f;

            RectangleF wr = markSkin == 2
                ? new RectangleF(cx - 320f*k, cy + (150f - 540f)*k, 640f*k, 634f*k)
                : new RectangleF(cx + (465f - 960f) * k, cy + (150f - 540f) * k, 990f * k, 634f * k);
            DrawNLoader(g, wr, k, null, 20f, 9f, time); 
            DrawBrandLight(g, wr, k, false);
            DrawNSparkles(g, wr, k);

            string status = SplashStatusText();
            bool busy = scanning || artLoading;
            LayerEntry le = EnsureSplashLayer(status, k, cx, cy);
            if (le != null) g.DrawImageUnscaled(le.Bmp, le.X, le.Y);

            // pontinho pulsante antes da mensagem de status
            float pulse = 0.55f + 0.45f * (float)Math.Sin(time * 5.5f);
            int da = busy ? (int)(120 + 130 * pulse) : 235;
            using (var db = new SolidBrush(A(Accent1, da)))
                g.FillEllipse(db, splashDotCx - splashDotR, splashDotCy - splashDotR, splashDotR * 2f, splashDotR * 2f);
            if (busy)
            {
                float hr = splashDotR + 3f * k * pulse;
                using (var halo = new Pen(A(Accent1, (int)(80 * (1f - pulse))), Math.Max(1f, 1.2f * k)))
                    g.DrawEllipse(halo, splashDotCx - hr, splashDotCy - hr, hr * 2f, hr * 2f);
            }
        }

        LayerEntry EnsureSplashLayer(string msg, float k, float cx, float cy)
        {
            string key = "splash|" + (int)Math.Round(W) + "x" + (int)Math.Round(H) + "|" + msg;
            if (splashLayer != null && splashLayerKey == key) return splashLayer;

            int bx = (int)Math.Floor(cx - 600f * k - 4f), by = (int)Math.Floor(cy + (804f - 540f) * k);
            int bw = Math.Max(16, (int)Math.Ceiling(cx + 600f * k + 4f) - bx);
            int bh = Math.Max(16, (int)Math.Ceiling(cy + (1062f - 540f) * k) - by);
            Bitmap bmp = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.TranslateTransform(-bx, -by);

                // marca NOAH PLAY
                string title = "NOAH PLAY";
                float fs = Math.Max(10f, 46f * k);
                Font tf = F("Segoe UI", fs, FontStyle.Bold);
                float track = 13f * k;
                float tw = TrackedWidth(g, title, tf, track);
                float ty = cy + (820f - 540f) * k;
                using (var br = TitleBrush(new RectangleF(cx - tw / 2f - 4f * k, ty, tw + 8f * k, Math.Max(8f, 62f * k))))
                    DrawTracked(g, title, tf, br, cx, ty, track);

                // frase de apoio
                string tag = "TODOS OS SEUS JOGOS EM UM SÓ LUGAR";
                Font tagF = F("Segoe UI", Math.Max(6f, 15f * k), FontStyle.Regular);
                using (var b = new SolidBrush(Color.FromArgb(215, 176, 186, 224)))
                    DrawTracked(g, tag, tagF, b, cx, cy + (892f - 540f) * k, 4f * k);

                // mensagem de status (o pontinho e desenhado a parte, porque pulsa)
                if (!string.IsNullOrEmpty(msg))
                {
                    Font f = F("Segoe UI", Math.Max(7f, 14.5f * k), FontStyle.Bold);
                    float mw = TextW(g, msg, f);
                    float dotR = 4.5f * k, gap = 10f * k;
                    float total = dotR * 2f + gap + mw;
                    float x = cx - total / 2f;
                    float rectH = 24f * k;
                    float y = cy + (988f - 540f) * k;
                    splashDotR = dotR;
                    splashDotCx = x + dotR;
                    splashDotCy = y + rectH / 2f;
                    DrawText(g, msg, f, Color.FromArgb(232, 214, 224, 246),
                        new RectangleF(x + dotR * 2f + gap, y, mw + 8f * k, rectH), StringAlignment.Near, StringAlignment.Center, true);
                }

                // dica para pular
                string hint = "Aperte qualquer botão para entrar";
                Font hf = F("Segoe UI", Math.Max(6f, 12.5f * k), FontStyle.Regular);
                using (var hb = new SolidBrush(Color.FromArgb(158, 140, 152, 196)))
                    DrawTracked(g, hint, hf, hb, cx, cy + (1026f - 540f) * k, 1f * k);
            }
            if (splashLayer != null) { try { splashLayer.Bmp.Dispose(); } catch { } }
            splashLayer = new LayerEntry();
            splashLayer.Bmp = bmp;
            splashLayer.X = bx;
            splashLayer.Y = by;
            splashLayerKey = key;
            return splashLayer;
        }

        void DrawSplashFade(Graphics g)
        {
            if (splashFadeAt < 0f) return;
            float f = time - splashFadeAt;
            if (f < 0f || f >= SplashFadeSeconds) { splashFadeAt = -1f; return; }
            float t = 1f - f / SplashFadeSeconds;
            int alpha = (int)(225f * t * t);
            if (alpha <= 0) return;
            using (var b = new SolidBrush(Color.FromArgb(alpha, 6, 7, 20))) g.FillRectangle(b, 0, 0, W, H);
        }

        // ================= abertura de um jogo =================

        string LaunchSubtitle(Game game)
        {
            string first;
            switch (game.LaunchMode)
            {
                case 1: first = game.Source == "Steam" ? "A Steam vai abrir o jogo para você." : "O jogo vai iniciar em instantes."; break;
                case 2: first = "O Riot Client vai abrir o jogo para você."; break;
                case 3: first = "O jogo do Xbox vai iniciar em instantes."; break;
                default: first = "O jogo vai iniciar em instantes."; break;
            }
            return first + " O Noah Play volta sozinho quando você fechar o jogo.";
        }

        void DrawLaunchScene(Graphics g)
        {
            Game gm = launching;
            if (gm == null)
            {
                using (var dim0 = new SolidBrush(Color.FromArgb(214, 5, 7, 20))) g.FillRectangle(dim0, 0, 0, W, H);
                return;
            }
            using (var dim = new SolidBrush(Color.FromArgb(214, 5, 7, 20))) g.FillRectangle(dim, 0, 0, W, H);
            float k = SceneScale();
            float cx = W / 2f, cy = H / 2f;
            Blob(g, cx, cy - 20f * k, W * 0.36f, H * 0.48f, Color.FromArgb(44, 84, 108, 255));

            RectangleF wr = markSkin == 2
                ? new RectangleF(cx - 310f*k, cy + (120f - 540f)*k, 620f*k, 596f*k)
                : new RectangleF(cx + (495f - 960f) * k, cy + (120f - 540f) * k, 930f * k, 596f * k);
            DrawNLoader(g, wr, k, null, 34f, 14f, time); 
            DrawBrandLight(g, wr, k, false); // o mesmo W da abertura, com todos os jogos
            DrawNSparkles(g, wr, k);

            LayerEntry le = EnsureLaunchLayer(gm, k, cx, cy);
            if (le != null) g.DrawImageUnscaled(le.Bmp, le.X, le.Y);

            // Barra dinamica fora da camada em cache.
            float progress = closingGame ? 0.25f + 0.20f * (float)Math.Sin(time * 4f) : LaunchProgress();
            if (closingGame) progress += 0.21f;
            float barW = Math.Min(W * 0.56f, 480f * k);
            float barH = Math.Max(4f, 7f * k);
            RectangleF bar = new RectangleF(cx - barW / 2f, cy + (982f - 540f) * k, barW, barH);
            FillRound(g, bar, barH / 2f, Color.FromArgb(55, 255, 255, 255));
            if (progress > 0f)
            {
                RectangleF fill = new RectangleF(bar.X, bar.Y, Math.Max(barH, bar.Width * progress), barH);
                FillRound(g, fill, barH / 2f, Accent1);
            }
            string status = closingGame ? "Aguardando o encerramento..." : launchReady ? "100%  ·  Jogo prestes a abrir" :
                (progress >= 0.90f ? "Aguardando a janela do jogo..." :
                "Estimativa  ·  " + ((int)(progress * 100)).ToString() + "%");
            DrawText(g, status, F("Segoe UI", Math.Max(7f, 14f * k), FontStyle.Bold),
                Color.FromArgb(230, 176, 238, 255),
                new RectangleF(cx - W * 0.4f, bar.Bottom + 5f * k, W * 0.8f, 25f * k),
                StringAlignment.Center, StringAlignment.Center, true);
            if (!launchPresented && !closingGame)
                DrawText(g, (handoffWaiting || (DateTime.UtcNow - launchStartedUtc).TotalSeconds >= 20)
                    ? "A / Enter  ·  Ir ao jogo     ·     B / Esc  ·  Cancelar"
                    : "B / Esc  ·  Cancelar abertura", F("Segoe UI", Math.Max(7f, 15f * k), FontStyle.Regular),
                    TextSub, new RectangleF(cx - W * 0.4f, bar.Bottom + 32f * k, W * 0.8f, 25f * k),
                    StringAlignment.Center, StringAlignment.Center, true);
            // spinner girando
            using (var arc = new Pen(Accent1, Math.Max(1.2f, 2.6f * k)))
            {
                arc.StartCap = LineCap.Round;
                arc.EndCap = LineCap.Round;
                float a0 = (float)((time * 300.0) % 360.0);
                g.DrawArc(arc, launchSpinCx - launchSpinR, launchSpinCy - launchSpinR, launchSpinR * 2f, launchSpinR * 2f, a0, 100f);
            }
        }

        LayerEntry EnsureLaunchLayer(Game gm, float k, float cx, float cy)
        {
            string key = "launch|" + closingGame + "|" + (int)Math.Round(W) + "x" + (int)Math.Round(H) + "|" + gm.Id + "|" + gm.Title + "|" + gm.LaunchMode + "|" + gm.Source;
            if (launchLayer != null && launchLayerKey == key) return launchLayer;

            int bx = (int)Math.Floor(cx - W * 0.44f - 4f), by = (int)Math.Floor(cy + (738f - 540f) * k);
            int bw = Math.Max(16, (int)Math.Ceiling(W * 0.88f + 8f));
            int bh = Math.Max(16, (int)Math.Ceiling(cy + (998f - 540f) * k) - by);
            Bitmap bmp = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.TranslateTransform(-bx, -by);

                // "ABRINDO"
                Font tagF = F("Segoe UI", Math.Max(6f, 14f * k), FontStyle.Bold);
                float tagY = cy + (760f - 540f) * k;
                string tag = closingGame ? "FECHANDO" : "ABRINDO";
                float tagW = TrackedWidth(g, tag, tagF, 7f * k);
                using (var linePen = new Pen(A(Accent1, 85), Math.Max(1f, 1.2f * k)))
                {
                    float ly = tagY + 10f * k;
                    float lx1 = cx - tagW / 2f - 18f * k, lx2 = cx + tagW / 2f + 18f * k;
                    g.DrawLine(linePen, lx1 - 74f * k, ly, lx1, ly);
                    g.DrawLine(linePen, lx2, ly, lx2 + 74f * k, ly);
                }
                using (var b = new SolidBrush(Color.FromArgb(255, 120, 228, 255)))
                    DrawTracked(g, tag, tagF, b, cx, tagY, 7f * k);

                // nome do jogo (diminui a fonte se for muito comprido)
                string title = string.IsNullOrEmpty(gm.Title) ? "JOGO" : gm.Title.ToUpperInvariant();
                float maxW = W * 0.86f;
                float fs = Math.Max(9f, 44f * k), track = 3f * k;
                Font tf = F("Segoe UI", fs, FontStyle.Bold);
                float tw = TrackedWidth(g, title, tf, track);
                while (tw > maxW && fs > 20f * k)
                {
                    fs -= 2f * k;
                    track = 3f * k * (fs / Math.Max(1f, 44f * k));
                    tf = F("Segoe UI", Math.Max(9f, fs), FontStyle.Bold);
                    tw = TrackedWidth(g, title, tf, track);
                }
                float ty = cy + (790f - 540f) * k;
                if (tw <= maxW)
                {
                    using (var br = TitleBrush(new RectangleF(cx - tw / 2f - 4f * k, ty, tw + 8f * k, Math.Max(8f, 60f * k))))
                        DrawTracked(g, title, tf, br, cx, ty, track);
                }
                else
                {
                    DrawText(g, title, tf, Color.FromArgb(244, 246, 255),
                        new RectangleF(cx - maxW / 2f, ty, maxW, Math.Max(10f, 60f * k)), StringAlignment.Center, StringAlignment.Center, true);
                }

                // explicacao + aviso de que volta sozinho
                string sub = closingGame ? "Aguardando o jogo encerrar para continuar." : LaunchSubtitle(gm);
                Font subF = F("Segoe UI", Math.Max(6f, 14.5f * k), FontStyle.Regular);
                DrawText(g, sub, subF, Color.FromArgb(215, 176, 186, 224),
                    new RectangleF(cx - W * 0.42f, cy + (864f - 540f) * k, W * 0.84f, Math.Max(10f, 26f * k)),
                    StringAlignment.Center, StringAlignment.Center, true);

                // trilha do spinner + "Aguarde..." (o arco que gira e desenhado a parte)
                string wait = closingGame ? "Fechando o jogo..." : "Aguarde, abrindo o jogo...";
                Font wf = F("Segoe UI", Math.Max(6f, 13f * k), FontStyle.Bold);
                float ww = TextW(g, wait, wf);
                float spinR = Math.Max(4f, 11f * k), gap2 = 12f * k;
                float total = spinR * 2f + gap2 + ww;
                float sx = cx - total / 2f + spinR;
                float sy = cy + (950f - 540f) * k;
                launchSpinR = spinR;
                launchSpinCx = sx;
                launchSpinCy = sy;
                using (var trackPen = new Pen(Color.FromArgb(36, 255, 255, 255), Math.Max(1f, 2.4f * k)))
                    g.DrawEllipse(trackPen, sx - spinR, sy - spinR, spinR * 2f, spinR * 2f);
                DrawText(g, wait, wf, Color.FromArgb(214, 206, 214, 240),
                    new RectangleF(sx + spinR + gap2, sy - 13f * k, ww + 10f * k, 26f * k),
                    StringAlignment.Near, StringAlignment.Center, true);
            }
            if (launchLayer != null) { try { launchLayer.Bmp.Dispose(); } catch { } }
            launchLayer = new LayerEntry();
            launchLayer.Bmp = bmp;
            launchLayer.X = bx;
            launchLayer.Y = by;
            launchLayerKey = key;
            return launchLayer;
        }

        // ================= o W gigante =================

        class ChromeEntry
        {
            public Bitmap Bottom, Top;
            public int X, Y;
        }

        readonly Dictionary<string, ChromeEntry> chromeCache = new Dictionary<string, ChromeEntry>();

        void ClearChromeCache()
        {
            foreach (var kv in chromeCache)
            {
                try
                {
                    if (kv.Value != null)
                    {
                        if (kv.Value.Bottom != null) kv.Value.Bottom.Dispose();
                        if (kv.Value.Top != null) kv.Value.Top.Dispose();
                    }
                }
                catch { }
            }
            chromeCache.Clear();
        }

        static GraphicsPath MakeNPath(RectangleF wr)
        {
            var p = new GraphicsPath(FillMode.Alternate);
            if (markSkin == 2)
            {
                p.StartFigure();
                p.AddBezier(500, 0, 380, 245, 210, 444, 62, 603);
                p.AddBezier(62, 603, 230, 551, 340, 470, 401, 361);
                p.AddBezier(401, 361, 363, 470, 411, 550, 500, 590);
                p.AddBezier(500, 590, 589, 550, 637, 470, 599, 361);
                p.AddBezier(599, 361, 660, 470, 770, 551, 938, 603);
                p.AddBezier(938, 603, 790, 444, 620, 245, 500, 0);
                p.CloseFigure();
            }
            else if (markSkin == 6)
            {
                p.AddPolygon(new PointF[] { new PointF(90,80), new PointF(510,80), new PointF(405,245),
                    new PointF(590,245), new PointF(450,390), new PointF(310,390), new PointF(190,220) });
                p.AddPolygon(new PointF[] { new PointF(560,80), new PointF(945,80), new PointF(500,590),
                    new PointF(570,355), new PointF(735,180), new PointF(495,180) });
            }
            else if (markSkin == 8)
            {
                p.AddPolygon(new PointF[] { new PointF(500,12), new PointF(960,310), new PointF(500,628), new PointF(40,310) });
                p.AddPolygon(new PointF[] { new PointF(500,105), new PointF(815,310), new PointF(500,528), new PointF(185,310) });
                p.AddPolygon(new PointF[] { new PointF(500,172), new PointF(602,310), new PointF(500,449), new PointF(398,310) });
            }
            else p.AddPolygon(NShape);
            using (var transform = new Matrix(wr.Width/1000f, 0, 0, wr.Height/640f, wr.X, wr.Y))
                p.Transform(transform);
            return p;
        }
        static void SetupChromeGraphics(Graphics g, int bx, int by)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.FromArgb(0, 0, 0, 0));
            g.TranslateTransform(-bx, -by);
        }

        // a "moldura" do W (aura, brilho, sombra interna e borda metalica) nao muda de um
        // quadro para outro; por isso e desenhada uma unica vez em duas camadas (tras e frente)
        ChromeEntry GetChrome(RectangleF wr, float k)
        {
            int margin = (int)Math.Ceiling(44f * k);
            int bx = (int)Math.Floor(wr.X) - margin;
            int by = (int)Math.Floor(wr.Y) - margin;
            int bw = (int)Math.Ceiling(wr.Right) + margin - bx;
            int bh = (int)Math.Ceiling(wr.Bottom) + margin - by;
            if (bw < 8 || bh < 8) return null;
            string key = (int)Math.Round(k * 1000f) + "|" + bx + "|" + by + "|" + bw + "|" + bh + "|" +
                (int)Math.Round(wr.X * 10f) + "|" + (int)Math.Round(wr.Y * 10f) + "|" +
                (int)Math.Round(wr.Width * 10f) + "|" + (int)Math.Round(wr.Height * 10f);
            ChromeEntry e;
            if (chromeCache.TryGetValue(key, out e) && e != null && e.Bottom != null && e.Top != null)
                return e;

            using (var wp = MakeNPath(wr))
            {
                e = new ChromeEntry();
                e.X = bx;
                e.Y = by;
                e.Bottom = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics bg = Graphics.FromImage(e.Bottom))
                {
                    SetupChromeGraphics(bg, bx, by);
                    // aura + brilho ao redor do W
                    Blob(bg, wr.X + wr.Width / 2f, wr.Y + wr.Height / 2f, wr.Width * 0.56f, wr.Height * 0.62f, (markSkin == 2 ? Color.FromArgb(42, 215, 155, 69) : Color.FromArgb(46, 84, 108, 255)));
                    float[] gw = new float[] { 30f, 18f, 9f };
                    int[] ga = new int[] { 20, 40, 62 };
                    for (int i = 0; i < gw.Length; i++)
                    {
                        using (var gp = new Pen((markSkin == 2 ? Color.FromArgb(ga[i], 223, 169, 87) : Color.FromArgb(ga[i], 110, 200, 255)), Math.Max(1f, gw[i] * k)))
                        {
                            gp.LineJoin = LineJoin.Round;
                            bg.DrawPath(gp, wp);
                        }
                    }
                    using (var baseB = new SolidBrush(Color.FromArgb(255, 8, 9, 26)))
                        bg.FillPath(baseB, wp);
                }
                e.Top = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics tg = Graphics.FromImage(e.Top))
                {
                    SetupChromeGraphics(tg, bx, by);
                    GraphicsState st = tg.Save();
                    tg.SetClip(wp, CombineMode.Intersect);
                    // sombra interna nas bordas
                    for (int i = 0; i < 5; i++)
                    {
                        using (var ip = new Pen(Color.FromArgb(30, 3, 4, 16), Math.Max(1f, (18f - i * 3f) * k)))
                        {
                            ip.LineJoin = LineJoin.Round;
                            tg.DrawPath(ip, wp);
                        }
                    }
                    tg.Restore(st);
                    // borda metalica
                    DrawNRim(tg, wp, wr, k);
                }
            }
            chromeCache[key] = e;
            return e;
        }

        void DrawNLoader(Graphics g, RectangleF wr, float k, Game focus, float speedX, float speedY, float t)
        {
            ChromeEntry ce = GetChrome(wr, k);
            if (ce != null) g.DrawImageUnscaled(ce.Bottom, ce.X, ce.Y);

            using (var wp = MakeNPath(wr))
            {
                // interior do W = mosaico de artes dos jogos
                GraphicsState st = g.Save();
                g.SetClip(wp, CombineMode.Intersect);

                List<Game> list = splashArt.Count > 0 ? splashArt : allGames; // sempre as mesmas capas, ja prontas
                if (focus != null)
                    DrawTileGrid(g, wr, k, focus, null, speedX, speedY, t);
                else if (list != null && list.Count > 0)
                    DrawTileGrid(g, wr, k, null, list, speedX, speedY, t);
                else
                    DrawEmptyWInterior(g, wr, k);

                // brilho diagonal varrendo o W
                DrawNSweep(g, wr, k, t, focus != null ? 0.55f : 0.42f);
                g.Restore(st);
            }

            if (ce != null) g.DrawImageUnscaled(ce.Top, ce.X, ce.Y);
        }

        void DrawEmptyWInterior(Graphics g, RectangleF wr, float k)
        {
            using (var br = new LinearGradientBrush(new RectangleF(wr.X, wr.Y, Math.Max(4f, wr.Width), Math.Max(4f, wr.Height)), Color.FromArgb(255, 24, 26, 68), Color.FromArgb(255, 9, 10, 28), 35f))
                g.FillRectangle(br, wr);
            float cx = wr.X + wr.Width / 2f, cy = wr.Y + wr.Height * 0.5f;
            float pulse = 0.78f + 0.22f * (float)Math.Sin(time * 2.2f);
            using (var ring = new Pen(Color.FromArgb(34, 255, 255, 255), Math.Max(1f, 2f * k)))
            {
                float rr = 120f * k;
                g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
                rr = 185f * k;
                g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }
            float R = 88f * k * pulse;
            using (var sp = SparkPath(cx, cy, R, R * 0.27f))
            using (var br = new LinearGradientBrush(new RectangleF(cx - R, cy - R, Math.Max(4f, R * 2f), Math.Max(4f, R * 2f)), Accent1, Accent3, 40f))
                g.FillPath(br, sp);
            using (var sp = SparkPath(cx + R * 0.8f, cy - R * 0.76f, R * 0.26f, R * 0.07f))
            using (var b = new SolidBrush(A(Accent1, 220)))
                g.FillPath(b, sp);
        }

        void DrawTileGrid(Graphics g, RectangleF wr, float k, Game focus, List<Game> list, float speedX, float speedY, float t)
        {
            int count = (list != null) ? list.Count : 0;
            if (focus == null && count <= 0) return;
            int cellW = Math.Max(8, (int)Math.Round(200f * k));
            int cellH = Math.Max(8, (int)Math.Round(186f * k));
            int gap = Math.Max(1, (int)Math.Round(6f * k));
            int stepX = cellW + gap, stepY = cellH + gap;
            float scrollX = (t + 0.35f) * speedX * k;
            float scrollY = (t + 0.35f) * speedY * k;
            int shiftX = (int)Math.Floor(scrollX / stepX);
            int shiftY = (int)Math.Floor(scrollY / stepY);
            int ox = (int)Math.Floor(wr.X + 0.046f * wr.Width - 20f * k - (scrollX - shiftX * stepX));
            int oy = (int)Math.Floor(wr.Y - 20f * k - (scrollY - shiftY * stepY));
            int colMax = (int)Math.Ceiling((wr.Right - ox) / stepX) + 1;
            int rowMax = (int)Math.Ceiling((wr.Bottom - oy) / stepY) + 1;
            for (int row = -1; row <= rowMax; row++)
            {
                for (int col = -1; col <= colMax; col++)
                {
                    int tx = ox + col * stepX;
                    int ty = oy + row * stepY;
                    if (tx > wr.Right - 10f * k || ty > wr.Bottom - 10f * k) continue;
                    if (tx + cellW < wr.X + 10f * k || ty + cellH < wr.Y + 10f * k) continue;
                    if (focus != null)
                    {
                        int variant = (((col + row) % 3) + 3) % 3;
                        Bitmap tb = GetArtTile(focus, variant, variant, cellW, cellH, k);
                        if (tb != null) g.DrawImageUnscaled(tb, tx, ty);
                    }
                    else
                    {
                        int idx = ((col + shiftX) * 7 + (row + shiftY) * 13 + 3) % count;
                        if (idx < 0) idx += count;
                        Game game = list[idx];
                        if (game == null) continue;
                        int fxVariant = idx % 3;
                        Bitmap tb = GetArtTile(game, 0, fxVariant, cellW, cellH, k);
                        if (tb != null) g.DrawImageUnscaled(tb, tx, ty);
                    }
                }
            }
        }

        void DrawNSweep(Graphics g, RectangleF wr, float k, float t, float speed)
        {
            float sweep = ((t * speed + 0.1f) % 1f + 1f) % 1f;
            float x0 = wr.X + 0.046f * wr.Width;
            float span = 0.908f * wr.Width;
            float sx = x0 - 260f * k + sweep * (span + 520f * k);
            PointF[] pts = new PointF[] {
                new PointF(sx, wr.Y - 10f * k), new PointF(sx + 130f * k, wr.Y - 10f * k),
                new PointF(sx - 80f * k, wr.Bottom + 10f * k), new PointF(sx - 210f * k, wr.Bottom + 10f * k)
            };
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(pts);
                using (var br = new LinearGradientBrush(new RectangleF(sx - 210f * k, wr.Y, Math.Max(4f, 350f * k), Math.Max(4f, wr.Height)), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(42, 255, 255, 255), 0f))
                    g.FillPath(br, p);
            }
        }

        void DrawNRim(Graphics g, GraphicsPath wp, RectangleF wr, float k)
        {
            if (markSkin == 2 || markSkin >= 5)
            {
                Color edgeColor = markSkin == 2 ? Color.FromArgb(255, 210, 139) : Accent1;
                using (var shadow = new Pen(Color.FromArgb(225, 24, 22, 29), Math.Max(1f, 15f*k)))
                using (var bronze = new Pen(Color.FromArgb(210, edgeColor), Math.Max(1f, 9f*k)))
                using (var edge = new Pen(edgeColor, Math.Max(1f, 4f*k)))
                using (var glint = new Pen(Color.FromArgb(220, 255, 240, 211), Math.Max(1f, 1.2f*k)))
                {
                    shadow.LineJoin = bronze.LineJoin = edge.LineJoin = glint.LineJoin = LineJoin.Round;
                    g.DrawPath(shadow, wp); g.DrawPath(bronze, wp); g.DrawPath(edge, wp); g.DrawPath(glint, wp);
                }
                return;
            }
            using (var p = new Pen(Color.FromArgb(150, 3, 4, 14), Math.Max(1f, 16f * k)))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, wp);
            }
            using (var p = new Pen(Color.FromArgb(255, 9, 11, 30), Math.Max(1f, 10f * k)))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, wp);
            }
            using (var br = new LinearGradientBrush(new RectangleF(wr.X, wr.Y, Math.Max(4f, wr.Width), Math.Max(4f, wr.Height)), Color.FromArgb(255, 222, 246, 255), Color.FromArgb(255, 255, 255, 255), 90f))
            {
                var cb = new ColorBlend(5);
                cb.Colors = new Color[] {
                    Color.FromArgb(255, 120, 225, 255),
                    Color.FromArgb(255, 245, 250, 255),
                    Color.FromArgb(255, 167, 139, 250),
                    Color.FromArgb(255, 255, 225, 250),
                    Color.FromArgb(255, 120, 225, 255)
                };
                cb.Positions = new float[] { 0f, 0.26f, 0.52f, 0.77f, 1f };
                br.InterpolationColors = cb;
                using (var p = new Pen(br, Math.Max(1f, 5f * k)))
                {
                    p.LineJoin = LineJoin.Round;
                    g.DrawPath(p, wp);
                }
            }
            using (var p = new Pen(Color.FromArgb(190, 255, 255, 255), Math.Max(1f, 1.3f * k)))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, wp);
            }
        }

        static void DrawNSpark(Graphics g, float cx, float cy, float outer, float inner, int alpha)
        {
            if (outer <= 1f || alpha <= 0) return;
            using (var p = SparkPath(cx, cy, outer, inner))
            using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, alpha), 255, 255, 255)))
                g.FillPath(b, p);
        }

        void DrawNSparkles(Graphics g, RectangleF wr, float k)
        {
            float tw1 = 0.78f + 0.22f * (float)Math.Sin(time * 2.6f);
            float tw2 = 0.78f + 0.22f * (float)Math.Sin(time * 2.1f + 1.7f);
            float sx = wr.X + 0.954f * wr.Width + 6f * k, sy = wr.Y + 26f * k;
            DrawNSpark(g, sx, sy, 46f * k * tw1, 11.5f * k * tw1, 22);
            DrawNSpark(g, sx, sy, 27f * k * tw1, 6.8f * k * tw1, 255);
            DrawNSpark(g, wr.X + 0.048f * wr.Width - 14f * k, wr.Y + wr.Height - 34f * k, 16f * k * tw2, 4f * k * tw2, 235);
            DrawNSpark(g, wr.X + 0.09f * wr.Width, wr.Y + 16f * k, 10f * k * tw1, 2.8f * k * tw1, 210);
        }

        // ================= blocos (tiles) com as artes dos jogos =================

        class TileEntry
        {
            public Bitmap Bmp;
            public Image Banner, Logo, Icon;
        }

        readonly Dictionary<string, TileEntry> tileCache = new Dictionary<string, TileEntry>();

        void ClearTileCache()
        {
            foreach (var kv in tileCache)
            {
                try { if (kv.Value != null && kv.Value.Bmp != null) kv.Value.Bmp.Dispose(); } catch { }
            }
            tileCache.Clear();
        }

        static void CoverAt(Graphics g, Image img, RectangleF dest, float fx, float fy)
        {
            if (img == null) return;
            float ia = (float)img.Width / Math.Max(1, img.Height);
            float da = dest.Width / Math.Max(1f, dest.Height);
            RectangleF src;
            if (ia > da)
            {
                float nw = img.Height * da;
                float maxSx = Math.Max(0f, img.Width - nw);
                src = new RectangleF(maxSx * Clamp01(fx), 0, nw, img.Height);
            }
            else
            {
                float nh = img.Width / da;
                float maxSy = Math.Max(0f, img.Height - nh);
                src = new RectangleF(0, maxSy * Clamp01(fy), img.Width, nh);
            }
            g.DrawImage(img, dest, src, GraphicsUnit.Pixel);
        }

        string TileKey(Game game, int variant, int fxVariant, int w, int h)
        {
            string id = !string.IsNullOrEmpty(game.Id) ? game.Id : (game.Source + "|" + game.Title + "|" + game.Exe);
            return id + "|" + variant + "|" + fxVariant + "|" + w + "x" + h;
        }

        // cada bloco e desenhado uma vez e guardado em um bitmap pequeno; depois e so colar
        Bitmap GetArtTile(Game game, int variant, int fxVariant, int cellW, int cellH, float k)
        {
            string key = TileKey(game, variant, fxVariant, cellW, cellH);
            TileEntry e;
            if (tileCache.TryGetValue(key, out e))
            {
                if (e != null && e.Bmp != null && ReferenceEquals(e.Banner, game.Banner) && ReferenceEquals(e.Logo, game.Logo) && ReferenceEquals(e.Icon, game.Icon))
                    return e.Bmp;
                if (e != null && e.Bmp != null) { try { e.Bmp.Dispose(); } catch { } }
            }
            Bitmap bmp = new Bitmap(cellW, cellH, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics tg = Graphics.FromImage(bmp))
            {
                tg.SmoothingMode = SmoothingMode.AntiAlias;
                tg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                tg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                tg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                tg.Clear(Color.Transparent);
                DrawArtTile(tg, game, new RectangleF(0, 0, cellW, cellH), k, variant, fxVariant);
            }
            e = new TileEntry();
            e.Bmp = bmp;
            e.Banner = game.Banner;
            e.Logo = game.Logo;
            e.Icon = game.Icon;
            tileCache[key] = e;
            return bmp;
        }

        void DrawArtTile(Graphics g, Game game, RectangleF r, float k, int variant, int fxVariant)
        {
            if (game == null || r.Width < 4f || r.Height < 4f) return;
            float rad = Math.Max(2f, 10f * k);
            if (rad * 2f > r.Width) rad = r.Width / 2f;
            if (rad * 2f > r.Height) rad = r.Height / 2f;
            using (var clip = Round(r, rad))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                try
                {
                    Font titleFont = F("Segoe UI", Math.Max(7f, 13f * k), FontStyle.Bold);
                    bool bannerTile = game.Banner != null && (variant % 3) != 1;
                    if (bannerTile)
                    {
                        float fx = 0.25f + 0.15f * fxVariant;
                        CoverAt(g, game.Banner, new RectangleF(r.X - 3f * k, r.Y - 3f * k, r.Width + 6f * k, r.Height + 6f * k), fx, 0.35f);
                        float low = r.Y + r.Height * 0.44f;
                        using (var shade = new LinearGradientBrush(new RectangleF(r.X, low, Math.Max(4f, r.Width), Math.Max(4f, r.Height * 0.56f)), Color.FromArgb(0, 5, 6, 18), Color.FromArgb(240, 5, 6, 18), 90f))
                            g.FillRectangle(shade, r.X, low, r.Width, r.Height * 0.56f);
                        if (game.Logo != null && (variant % 3) != 2)
                        {
                            float maxW = r.Width * 0.68f, maxH = r.Height * 0.30f;
                            float sc = Math.Min(maxW / Math.Max(1, game.Logo.Width), maxH / Math.Max(1, game.Logo.Height));
                            float lw = game.Logo.Width * sc, lh = game.Logo.Height * sc;
                            if (lw > 2f && lh > 2f)
                                g.DrawImage(game.Logo, new RectangleF(r.X + 12f * k, r.Bottom - 16f * k - lh, lw, lh));
                        }
                        else
                        {
                            DrawText(g, game.Title, titleFont, Color.FromArgb(250, 250, 252, 255),
                                new RectangleF(r.X + 11f * k, r.Bottom - 32f * k, Math.Max(4f, r.Width - 22f * k), Math.Max(4f, 22f * k)),
                                StringAlignment.Near, StringAlignment.Center, true);
                        }
                    }
                    else
                    {
                        float hue = game.Tint >= 0 ? game.Tint : HueOf(game.Id ?? "");
                        Color c1 = Hsv(hue + 12f, 0.58f, 0.52f);
                        Color c2 = Hsv(hue + 55f, 0.68f, 0.17f);
                        using (var br = new LinearGradientBrush(new RectangleF(r.X - 2f, r.Y - 2f, Math.Max(4f, r.Width + 4f), Math.Max(4f, r.Height + 4f)), c1, c2, 38f))
                            g.FillRectangle(br, r);
                        using (var ring = new Pen(Color.FromArgb(26, 255, 255, 255), Math.Max(1f, 1.6f * k)))
                        {
                            g.DrawEllipse(ring, r.X + r.Width * 0.50f, r.Y - r.Height * 0.34f, r.Height * 0.92f, r.Height * 0.92f);
                            g.DrawEllipse(ring, r.X + r.Width * 0.22f, r.Y - r.Height * 0.68f, r.Height * 1.58f, r.Height * 1.58f);
                        }
                        float low = r.Y + r.Height * 0.55f;
                        using (var shade = new LinearGradientBrush(new RectangleF(r.X, low, Math.Max(4f, r.Width), Math.Max(4f, r.Height * 0.45f)), Color.FromArgb(0, 5, 6, 18), Color.FromArgb(150, 5, 6, 18), 90f))
                            g.FillRectangle(shade, r.X, low, r.Width, r.Height * 0.45f);

                        bool drew = false;
                        if (game.Logo != null && (variant % 3) != 2)
                        {
                            float maxW = r.Width * 0.80f, maxH = r.Height * 0.44f;
                            float sc = Math.Min(maxW / Math.Max(1, game.Logo.Width), maxH / Math.Max(1, game.Logo.Height));
                            float lw = game.Logo.Width * sc, lh = game.Logo.Height * sc;
                            if (lw > 2f && lh > 2f)
                            {
                                g.DrawImage(game.Logo, new RectangleF(r.X + (r.Width - lw) / 2f, r.Y + r.Height * 0.40f - lh / 2f, lw, lh));
                                drew = true;
                            }
                        }
                        if (!drew && game.Icon != null)
                        {
                            float isz = r.Height * 0.56f;
                            float ix = r.X + (r.Width - isz) / 2f, iy = r.Y + r.Height * 0.40f - isz / 2f;
                            using (var shb = new SolidBrush(Color.FromArgb(64, 0, 0, 0)))
                                g.FillEllipse(shb, ix + isz * 0.08f, iy + isz * 0.82f, isz * 0.84f, isz * 0.24f);
                            g.DrawImage(game.Icon, new RectangleF(ix, iy, isz, isz));
                            drew = true;
                        }
                        if (!drew)
                        {
                            string letter = string.IsNullOrEmpty(game.Title) ? "?" : game.Title.Substring(0, 1).ToUpperInvariant();
                            Font lf = F("Segoe UI", Math.Max(9f, r.Height * 0.34f), FontStyle.Bold);
                            DrawText(g, letter, lf, Color.FromArgb(235, 255, 255, 255),
                                new RectangleF(r.X, r.Y + r.Height * 0.08f, r.Width, r.Height * 0.64f),
                                StringAlignment.Center, StringAlignment.Center, true);
                        }
                        DrawText(g, game.Title, titleFont, Color.FromArgb(250, 250, 252, 255),
                            new RectangleF(r.X + 11f * k, r.Bottom - 32f * k, Math.Max(4f, r.Width - 22f * k), Math.Max(4f, 22f * k)),
                            StringAlignment.Near, StringAlignment.Center, true);
                    }
                }
                finally
                {
                    g.Restore(st);
                }
                using (var pen = new Pen(Color.FromArgb(38, 255, 255, 255), Math.Max(1f, 1.1f * k)))
                    g.DrawPath(pen, clip);
            }
        }
    }
}
