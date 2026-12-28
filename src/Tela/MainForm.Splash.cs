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
            DrawSplashStars(g);
            float k = SceneScale();
            float cx = W / 2f, cy = H / 2f;
            // logo oficial completa, o maior que couber acima do texto de carregamento
            float logoH = Math.Min(H * 0.72f, W * 0.90f * LogoH / LogoW);
            float logoTop = Math.Max(12f * k, cy - logoH / 2f - 40f * k);
            DrawNoahLogo(g, cx, logoTop, logoH);
            string status = SplashStatusText();
            bool busy = scanning || artLoading;
            Font sf = F("Segoe UI", Math.Max(9f, 14f * k), FontStyle.Regular);
            float sw = TextW(g, status, sf);
            float dot = Math.Max(3f, 4f * k), gap = 12f * k;
            float x = cx - (sw + 2f * dot + gap) / 2f;
            float sy = Math.Min(H - 40f * k, logoTop + logoH + 30f * k);
            float pulse = 0.65f + 0.35f * (float)Math.Sin(time * 5.5f);
            using (SolidBrush brush = new SolidBrush(A(Accent1, busy ? (int)(165 + 90f * pulse) : 230)))
                g.FillEllipse(brush, x, sy + 9f * k - dot, dot * 2f, dot * 2f);
            DrawText(g, status, sf, Color.FromArgb(225, 210, 224, 243),
                new RectangleF(x + dot * 2f + gap, sy - 4f * k, sw + 12f * k, 26f * k),
                StringAlignment.Near, StringAlignment.Center, true);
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
