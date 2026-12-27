using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        // Layout da abertura do jogo: tres zonas sem sobreposicao.
        void DrawLaunchRefined(Graphics g)
        {
            Game gm = launching;
            if (gm == null) return;
            float k = SceneScale();
            float cx = W / 2f;
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(235, 4, 10, 22)))
                g.FillRectangle(dim, 0, 0, W, H);

            // A marca ocupa somente a parte superior, inclusive em telas menores.
            float available = Math.Min(H * 0.43f, W * 0.54f);
            float markW = Math.Min(W * 0.54f, available * 1.55f);
            float markH = markW * 634f / 990f;
            float markY = Math.Max(20f * k, H * 0.075f);
            RectangleF mark = new RectangleF(cx - markW / 2f, markY, markW, markH);
            DrawPremiumMark(g, mark, markW / 990f);

            // Nome e informacoes abaixo da logo, nunca por cima dela.
            float titleTop = Math.Max(mark.Bottom + 24f * k, H * 0.56f);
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
            float progress = closingGame ? 0.46f : LaunchProgress();
            float barW = Math.Min(W * 0.56f, 480f * k);
            float barH = Math.Max(4f, 7f * k);
            float barY = Math.Max(subTop + 56f * k, H - 104f * k);
            barY = Math.Min(barY, H - 60f * k);
            RectangleF bar = new RectangleF(cx - barW / 2f, barY, barW, barH);
            FillRound(g, bar, barH / 2f, Color.FromArgb(55, 255, 255, 255));
            if (progress > 0f)
                FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(barH, barW * Clamp01(progress)), barH), barH / 2f, Accent1);
            DrawText(g, LaunchStatusText(), F("Segoe UI", Math.Max(10f, 12f * k), FontStyle.Regular),
                Color.FromArgb(230, 176, 238, 255), new RectangleF(cx - W * 0.42f, bar.Bottom + 7f * k, W * 0.84f, 24f * k),
                StringAlignment.Center, StringAlignment.Center, true);
            if (!launchPresented && !closingGame)
                DrawText(g, "B / Esc  ·  Cancelar abertura", F("Segoe UI", Math.Max(9f, 11f * k), FontStyle.Regular),
                    TextSub, new RectangleF(cx - W * 0.42f, Math.Min(H - 24f * k, bar.Bottom + 30f * k), W * 0.84f, 22f * k),
                    StringAlignment.Center, StringAlignment.Center, true);
        }
    }
}
