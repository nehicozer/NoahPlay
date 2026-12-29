// ============================================================
//  NOAH PLAY - tela de abertura (splash): estado, tempos e desenho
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
            Sounds.FadeOut(200);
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

        // ================= tela de abertura =================

        void DrawSplash(Graphics g)
        {
            DrawBackground(g);
            float k = SceneScale();
            float cx = W / 2f, cy = H / 2f;
            // logo oficial completa, o maior que couber acima do texto de carregamento
            float logoH = Math.Min(H * 0.72f, W * 0.90f * LogoH / LogoW);
            float logoTop = Math.Max(12f * k, cy - logoH / 2f - 58f * k);
            DrawNoahLogo(g, cx, logoTop, logoH);
            string status = SplashStatusText();
            Font sf = FooterFont(Math.Max(10f, 18f * k));
            float sw = FooterTextW(g, status, sf);
            StepLoader(splashArt, SplashProgress(), SplashStops);
            float barW = Math.Min(W * 0.6f, 620f * k), barH = (loaderModel == LoaderSteps ? 84f : 40f) * k;
            float sy = Math.Min(H - barH - 58f * k, logoTop + logoH + 14f * k);
            if (loaderModel == LoaderCover)
            {
                // sem capa para mostrar aqui: o contorno se fecha em volta do texto
                var pill = new RectangleF(cx - sw / 2f - 38f * k, H - 104f * k, sw + 76f * k, 60f * k);
                FillRound(g, pill, 30f * k, Color.FromArgb(150, 6, 11, 22));
                DrawRing(g, pill, 29.9f * k, k * 0.72f);
                DrawFooterText(g, status, sf, FooterColor, pill, StringAlignment.Center);
                return;
            }
            DrawLoader(g, new RectangleF(cx - barW / 2f, sy, barW, barH), SplashStops, SplashStepNames, k);
            DrawFooterText(g, status, sf, FooterColor, new RectangleF(cx - W * 0.42f, sy + barH + 8f * k, W * 0.84f, 30f * k), StringAlignment.Center);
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
    }
}
