using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        const float ClosingSeconds = 3.5f;     // tempo que o Noah espera para confirmar que o jogo fechou
        static readonly object loaderClosing = new object();

        // Layout da abertura do jogo: logo, capa e textos sem sobreposicao.
        void DrawLaunch(Graphics g)
        {
            Game gm = launching;
            if (gm == null) return;
            float k = SceneScale();
            float cx = W / 2f;
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(235, 4, 10, 22)))
                g.FillRectangle(dim, 0, 0, W, H);

            // abrindo, a luz se fecha em volta da capa; fechando, ela se desfaz
            if (closingGame) StepLoader(loaderClosing, 1f, 1f - 0.94f * Clamp01(loaderFor == loaderClosing ? (time - loaderStart) / ClosingSeconds : 0f));
            else StepLoader(gm, 0f, LaunchProgress());

            // Logo oficial na parte superior, inclusive em telas menores.
            float logoH = Math.Min(H * 0.20f, W * 0.70f * LogoH / LogoW);
            float logoTop = Math.Max(10f * k, H * 0.035f);
            DrawNoahLogo(g, cx, logoTop, logoH);

            // A capa do jogo ocupa o centro e o contorno dela e o carregamento.
            float coverH = Math.Min(H * 0.41f, W * 0.8f * 9f / 16f), coverTop = logoTop + logoH + 38f * k;
            DrawCover(g, gm, new RectangleF(cx - coverH * 8f / 9f, coverTop, coverH * 16f / 9f, coverH), k);

            // Nome e informacoes abaixo da capa.
            float titleTop = coverTop + coverH + 58f * k;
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
            DrawText(g, closingGame ? "FECHANDO" : "ABRINDO", F("Segoe UI", Math.Max(10f, 15f * k), FontStyle.Bold),
                A(Accent1, 220), new RectangleF(cx - maxWidth / 2f, titleTop - Math.Max(19f, 25f * k), maxWidth, Math.Max(19f, 24f * k)),
                StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, title, titleFont, Color.FromArgb(245, 233, 246, 255),
                new RectangleF(cx - maxWidth / 2f, titleTop, maxWidth, titleH),
                StringAlignment.Center, StringAlignment.Center, true);

            float subTop = titleTop + titleH + 10f * k;
            DrawText(g, closingGame ? "Aguardando o jogo encerrar." : LaunchSubtitle(gm),
                F("Segoe UI", Math.Max(10f, 17f * k), FontStyle.Regular), TextSub,
                new RectangleF(cx - W * 0.42f, subTop, W * 0.84f, 36f * k),
                StringAlignment.Center, StringAlignment.Center, true);

            // Etapa e botoes ancorados na base da tela.
            float baseY = H - 104f * k;
            DrawFooterText(g, LaunchStatusText(), FooterFont(Math.Max(10f, 16f * k)),
                FooterColor, new RectangleF(cx - W * 0.42f, baseY + 10f * k, W * 0.84f, 26f * k), StringAlignment.Center);
            if (!launchPresented && !closingGame)
                DrawKeyHints(g, (handoffWaiting || (DateTime.UtcNow - launchStartedUtc).TotalSeconds >= 20)
                    ? new KeyHint[] { new KeyHint("A", "Enter", "Ir ao jogo"), new KeyHint("B", "Esc", "Cancelar") }
                    : new KeyHint[] { new KeyHint("B", "Esc", "Cancelar abertura") },
                    new RectangleF(cx - W * 0.46f, Math.Min(H - 38f * k, baseY + 46f * k), W * 0.84f, 35f * k), k);
        }
    }
}
