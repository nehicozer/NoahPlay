// ============================================================
//  NOAH PLAY - desenho: pintura geral, abertura e confirmacao
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        RectangleF confirmNoRect = RectangleF.Empty;

        // ================= pintura com buffer proprio =================
        // Animacoes desenham o quadro inteiro em um bitmap e copiam de uma vez (sem tremor).
        // Parado, os pequenos retangulos das estrelas sao desenhados direto na tela,
        // sem recriar o buffer de 1920x1080 a cada quadro.

        Bitmap paintBuffer;
        int paintBufferW, paintBufferH;
        bool screenBuffered = true;

        void DisposePaintBuffer()
        {
            ReleaseFullGdi();
            if (paintBuffer != null) { try { paintBuffer.Dispose(); } catch { } paintBuffer = null; }
            paintBufferW = 0;
            paintBufferH = 0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics target = e.Graphics;
            // parado: so os retangulos das estrelas sao refeitos, direto na tela
            if (idleOnlyFrame && !screenBuffered)
            {
                PaintIdleStars(target);
                return;
            }
            // animacoes e quadros inteiros: desenha em um bitmap e copia de uma vez (sem tremor)
            int pw = Math.Max(1, ClientSize.Width), ph = Math.Max(1, ClientSize.Height);
            if (paintBuffer == null || paintBufferW != pw || paintBufferH != ph)
            {
                DisposePaintBuffer();
                paintBuffer = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                paintBufferW = pw;
                paintBufferH = ph;
            }
            // chat aberto: enquanto so ele anima, recompinta apenas o painel sobre a cena
            if (chatOpen && chatOnlyFrame)
            {
                Rectangle clip = ChatInvalidateRect();
                if (fullCache != null && clip.Contains(e.ClipRectangle))
                {
                    using (Graphics bg = Graphics.FromImage(paintBuffer))
                    {
                        bg.SetClip(clip);
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.DrawImageUnscaled(fullCache, 0, 0);
                        DrawSceneStars(bg);
                        LayoutInfo l = GetLayout();
                        DrawToast(bg, l);
                        DrawChat(bg);
                    }
                    GraphicsState state = target.Save();
                    target.SetClip(clip);
                    target.DrawImageUnscaled(paintBuffer, 0, 0);
                    target.Restore(state);
                    return;
                }
                chatOnlyFrame = false; // precisa de um quadro inteiro
            }
            using (Graphics bg = Graphics.FromImage(paintBuffer))
            {
                PaintScene(bg);
            }
            target.DrawImageUnscaled(paintBuffer, 0, 0);
        }

        void PaintScene(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            // tela de abertura (W gigante com as artes dos jogos)
            if (splashActive) { DrawSplash(g); return; }

            // cena completa em cache + estrelas dos espacos vazios (o resto fica guardado no bitmap)
            EnsureSceneCache();
            if (fullCache != null)
            {
                g.DrawImageUnscaled(fullCache, 0, 0);
                DrawSceneStars(g);
            }
            else
            {
                g.Clear(Color.FromArgb(255, 10, 16, 29));
                DrawBackground(g);
                if (sceneCache != null) g.DrawImageUnscaled(sceneCache, 0, 0);
            }

            LayoutInfo l = GetLayout();
            if (brandHover && !showHelp && !exitConfirm && launching == null)
                DrawBrandLight(g, HeaderBrandRect(l), U, true);
            if (!chatOpen) DrawAiBarStatus(g, l);
            DrawToast(g, l);
            if (launching != null && (!launchPresented || closingGame)) DrawLaunchOverlay(g);
            DrawSplashFade(g);
            if (chatOpen) DrawChat(g);
        }

        void DrawPanelBox(Graphics g, RectangleF p, float rad, Color glowColor)
        {
            float u = U;
            FillRound(g, new RectangleF(p.X + 2f * u, p.Y + 10f * u, p.Width, p.Height), rad, Color.FromArgb(95, 0, 0, 0));
            FillRound(g, RectangleF.Inflate(p, 8f * u, 8f * u), rad + 8f * u, A(glowColor, 18));
            using (var path = Round(p, rad))
            using (var bg = new LinearGradientBrush(new RectangleF(p.X, p.Y, Math.Max(4f, p.Width), Math.Max(4f, p.Height)), Color.FromArgb(252, 26, 36, 57), Color.FromArgb(252, 13, 20, 34), 90f))
            {
                g.FillPath(bg, path);
                using (var pen = new Pen(A(glowColor, 95), Math.Max(1f, 1.4f * u))) g.DrawPath(pen, path);
            }
        }

        // ================= abrindo o jogo =================

        void DrawLaunchOverlay(Graphics g)
        {
            DrawLaunchScene(g);
        }

        // ================= confirmar saida =================

        void DrawExitConfirm(Graphics g)
        {
            float u = U;
            using (var dim = new SolidBrush(Color.FromArgb(186, 5, 7, 20))) g.FillRectangle(dim, 0, 0, W, H);
            float pw = Math.Min(W - 60f * u, 590f * u), ph = 272f * u;
            var p = new RectangleF((W - pw) / 2f, (H - ph) / 2f, pw, ph);
            DrawPanelBox(g, p, 28f * u, Accent3);

            DrawText(g, "Fechar o Noah Play?", F("Segoe UI", 26f * u, FontStyle.Bold), TextMain,
                new RectangleF(p.X + 24f * u, p.Y + 28f * u, pw - 48f * u, 40f * u), StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, "Os jogos que estiverem abertos continuam rodando. Você pode abrir o Noah Play de novo quando quiser.",
                F("Segoe UI", 14f * u, FontStyle.Regular), TextSub,
                new RectangleF(p.X + 40f * u, p.Y + 78f * u, pw - 80f * u, 64f * u), StringAlignment.Center, StringAlignment.Near, false);

            float pad = 34f * u;
            float bh = 52f * u;
            float bw = (pw - pad * 2f - 14f * u) / 2f;
            float by = p.Bottom - 28f * u - bh;
            confirmNoRect = new RectangleF(p.X + pad, by, bw, bh);
            confirmYesRect = new RectangleF(p.X + pad + bw + 14f * u, by, bw, bh);

            FillRound(g, confirmNoRect, 15f * u, Color.FromArgb(20, 255, 255, 255));
            StrokeRound(g, confirmNoRect, 15f * u, Color.FromArgb(64, 255, 255, 255), Math.Max(1f, 1.2f * u));
            DrawText(g, "Cancelar", F("Segoe UI", 16f * u, FontStyle.Bold), Color.FromArgb(228, 218, 226, 250), confirmNoRect, StringAlignment.Center, StringAlignment.Center, true);

            using (var bp = Round(confirmYesRect, 15f * u))
            using (var br = new LinearGradientBrush(new RectangleF(confirmYesRect.X - 2f, confirmYesRect.Y, confirmYesRect.Width + 4f, confirmYesRect.Height), Color.FromArgb(255, 255, 110, 140), Color.FromArgb(255, 255, 160, 110), 0f))
                g.FillPath(br, bp);
            DrawText(g, "Fechar", F("Segoe UI", 16f * u, FontStyle.Bold), Color.FromArgb(255, 28, 14, 34), confirmYesRect, StringAlignment.Center, StringAlignment.Center, true);
        }
    }
}
