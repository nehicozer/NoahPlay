using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        // Abertura limpa: simbolo menor, contorno mais delicado e assinatura no rodape.
        void DrawSplashRefined(Graphics g)
        {
            DrawBackground(g);
            float k = SceneScale();
            float cx = W / 2f, cy = H / 2f;
            float width = (markSkin == 2 ? 640f : 990f) * k * 0.68f;
            float height = 634f * k * 0.68f;
            RectangleF mark = new RectangleF(cx - width / 2f, cy - 250f * k, width, height);
            // Escala propria da marca para manter o brilho e a espessura proporcionais.
            float mk = k * 0.68f;
            DrawNLoader(g, mark, mk, null, 16f, 7f, time);
            DrawBrandLight(g, mark, mk * 0.72f, false);

            // Status separado da marca, com respiro suficiente.
            string status = SplashStatusText();
            bool busy = scanning || artLoading;
            Font sf = F("Segoe UI", Math.Max(9f, 14f * k), FontStyle.Regular);
            float sw = TextW(g, status, sf);
            float dot = Math.Max(3f, 4f * k);
            float gap = 12f * k;
            float x = cx - (sw + 2f * dot + gap) / 2f;
            float sy = cy + 235f * k;
            float pulse = 0.65f + 0.35f * (float)Math.Sin(time * 5.5f);
            using (var brush = new SolidBrush(A(Accent1, busy ? (int)(165 + 90f * pulse) : 230)))
                g.FillEllipse(brush, x, sy + 9f * k - dot, dot * 2f, dot * 2f);
            DrawText(g, status, sf, Color.FromArgb(225, 210, 224, 243),
                new RectangleF(x + dot * 2f + gap, sy - 4f * k, sw + 12f * k, 26f * k),
                StringAlignment.Near, StringAlignment.Center, true);

            // Nome pequeno no rodape, sem slogan e sem texto sobreposto.
            float fy = H - Math.Max(34f * k, 24f);
            Font footer = F("Segoe UI", Math.Max(9f, 12f * k), FontStyle.Bold);
            using (var ink = new SolidBrush(Color.FromArgb(175, 160, 205, 225)))
                DrawTracked(g, "NOAH PLAY", footer, ink, cx, fy, 2.5f * k);
        }
    }
}
