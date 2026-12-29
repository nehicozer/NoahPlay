using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        // Layout da abertura do jogo: tres zonas sem sobreposicao.
        void DrawLaunch(Graphics g)
        {
            Game gm = launching;
            if (gm == null) return;
            float k = SceneScale();
            float cx = W / 2f;
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(235, 4, 10, 22)))
                g.FillRectangle(dim, 0, 0, W, H);

            float progress = closingGame ? 0.46f : LaunchProgress();
            StepLoader(gm, progress, LaunchStops);

            // Logo oficial na parte superior, inclusive em telas menores.
            bool cover = loaderModel == LoaderCover;
            float logoH = Math.Min(H * (cover ? 0.20f : 0.49f), W * 0.70f * LogoH / LogoW);
            float logoTop = Math.Max(10f * k, H * 0.035f);
            DrawNoahLogo(g, cx, logoTop, logoH);

            // Nome e informacoes abaixo da logo, nunca por cima dela.
            float titleTop = Math.Max(logoTop + logoH + 34f * k, H * 0.57f);
            if (cover)
            {
                // a capa do jogo ocupa o centro e o contorno dela e o carregamento
                float ch = Math.Min(H * 0.41f, W * 0.8f * 9f / 16f), top = logoTop + logoH + 38f * k;
                DrawCover(g, gm.Banner, new RectangleF(cx - ch * 8f / 9f, top, ch * 16f / 9f, ch), k);
                titleTop = top + ch + 58f * k;
            }
            float titleH = Math.Max(32f * k, H * 0.06f);
            string title = string.IsNullOrEmpty(gm.Title) ? "JOGO" : gm.Title.ToUpperInvariant();
            float titleSize = Math.Max(12f, 38f * k);
            Font titleFont = F("Segoe UI", titleSize, FontStyle.Bold);
            float maxWidth = W * 0.86f;
            while (TextW(g, title, titleFont) > maxWidth && titleSize > 12f)
            {
                titleSize -= 2f;
                titleFont = F("Segoe UI", titleSize, FontStyle.Bold);
            }
            DrawText(g, closingGame ? "FECHANDO" : "ABRINDO", F("Segoe UI", Math.Max(10f, 12f * k), FontStyle.Bold),
                A(Accent1, 220), new RectangleF(cx - maxWidth / 2f, titleTop - 24f * k, maxWidth, 20f * k),
                StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, title, titleFont, Color.FromArgb(245, 233, 246, 255),
                new RectangleF(cx - maxWidth / 2f, titleTop, maxWidth, titleH),
                StringAlignment.Center, StringAlignment.Center, true);

            float subTop = titleTop + titleH + 10f * k;
            DrawText(g, closingGame ? "Aguardando o jogo encerrar." : LaunchSubtitle(gm),
                F("Segoe UI", Math.Max(10f, 13f * k), FontStyle.Regular), TextSub,
                new RectangleF(cx - W * 0.42f, subTop, W * 0.84f, 36f * k),
                StringAlignment.Center, StringAlignment.Center, true);

            // Progresso ancorado na base da tela, com distancia do bloco de titulo.
            float barW = Math.Min(W * 0.72f, 860f * k);
            float barH = (loaderModel == LoaderSteps ? 84f : loaderModel == LoaderBlocks ? 44f : 24f) * k;
            float barY = Math.Max(subTop + 46f * k, H - (loaderModel == LoaderSteps ? 176f : loaderModel == LoaderBlocks ? 142f : 126f) * k);
            RectangleF bar = new RectangleF(cx - barW / 2f, barY, barW, barH);
            if (cover) bar = new RectangleF(bar.X, H - 104f * k, barW, 0f);
            else DrawLoader(g, bar, LaunchStops, LaunchStepNames, k);
            DrawFooterText(g, LaunchStatusText(), FooterFont(Math.Max(10f, 16f * k)),
                FooterColor, new RectangleF(cx - W * 0.42f, bar.Bottom + 10f * k, W * 0.84f, 26f * k), StringAlignment.Center);
            if (!launchPresented && !closingGame)
                DrawKeyHints(g, (handoffWaiting || (DateTime.UtcNow - launchStartedUtc).TotalSeconds >= 20)
                    ? new KeyHint[] { new KeyHint("A", "Enter", "Ir ao jogo"), new KeyHint("B", "Esc", "Cancelar") }
                    : new KeyHint[] { new KeyHint("B", "Esc", "Cancelar abertura") },
                    new RectangleF(cx - W * 0.42f, Math.Min(H - 38f * k, bar.Bottom + 46f * k), W * 0.84f, 32f * k), k);
        }
    }
}
