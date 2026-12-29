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
            if (config.HomeMenu && launching == null) OpenHome();
            if (!Tv.OpenedFromTv && Tv.ShortcutIsOld()) { Toast("O atalho da TV ficou na pasta antiga do Noah. Aperte F7 uma vez para acertar."); toastUntil = time + 9f; }
            WarnTvImage();
            Invalidate();
        }

        // a TV pediu uma imagem menor que a do PC: diz como acertar
        void WarnTvImage()
        {
            string text = TvImage.Warning(Screen.FromControl(this).Bounds.Size);
            if (text == null) return;
            Toast(text);
            toastUntil = time + 12f;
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
            float cx = W / 2f;
            // logo oficial completa, o maior que couber acima do texto de carregamento
            RectangleF logo = SplashLogoRect(); // o menu inicial parte deste mesmo lugar
            DrawNoahLogo(g, cx, logo.Y, logo.Height);
            string status = SplashStatusText();
            Font sf = FooterFont(Math.Max(10f, 18f * k));
            float sw = FooterTextW(g, status, sf);
            // o contorno de luz se fecha em volta do texto
            StepLoader(splashArt, 0f, SplashProgress());
            var pill = new RectangleF(cx - sw / 2f - 38f * k, H - 104f * k, sw + 76f * k, 60f * k);
            FillRound(g, pill, 30f * k, Color.FromArgb(150, 6, 11, 22));
            DrawRing(g, pill, 29.9f * k, k * 0.72f);
            DrawFooterText(g, status, sf, FooterColor, pill, StringAlignment.Center);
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
            string launcher = WaitingLauncher();
            if (launcher.Length > 0) return "Termine o que ele está pedindo e o jogo abre em seguida.";
            string first;
            switch (game.LaunchMode)
            {
                case 1: first = game.Source == "Steam" ? "A Steam vai abrir o jogo para você." : "O jogo vai iniciar em instantes."; break;
                case 2: first = "O Riot Client vai abrir o jogo para você."; break;
                case 3: first = "O jogo do Xbox vai iniciar em instantes."; break;
                case 0: first = game.ByStore ? "O jogo vai abrir pelo " + LauncherOfFolder(game) + "." : "O jogo vai iniciar em instantes."; break;
                default: first = "O jogo vai iniciar em instantes."; break;
            }
            return first + " O Noah Play volta sozinho quando você fechar o jogo.";
        }
    }
}
