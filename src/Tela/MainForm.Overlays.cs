using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace NoahPlay
{
    public partial class MainForm
    {
        RectangleF confirmNoRect = RectangleF.Empty;
        Frame paintBuffer;
        bool screenBuffered = true;
        void DisposePaintBuffer()
        {
            if (paintBuffer != null) { try { paintBuffer.Dispose(); } catch { } paintBuffer = null; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics target = e.Graphics;
            // minimizada, a janela fica sem area: nao ha o que desenhar
            if (WindowState == FormWindowState.Minimized || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            if (HomeOnScreen) { PaintHome(target, e.ClipRectangle); return; }
            // so a logo pediu para ser redesenhada: nao mexe no resto da tela
            if (!screenBuffered && fullCache != null && HeaderLogoLive && LogoArea().Contains(e.ClipRectangle)) { PaintIdleLogo(target); return; }
            if (idleOnlyFrame && !screenBuffered) { PaintIdleStars(target); PaintIdleLogo(target); return; }
            int pw = Math.Max(1, ClientSize.Width), ph = Math.Max(1, ClientSize.Height);
            if (paintBuffer == null || paintBuffer.Width != pw || paintBuffer.Height != ph)
            {
                DisposePaintBuffer();
                paintBuffer = new Frame(pw, ph);
            }
            // base do quadro (fundo da abertura ou biblioteca pronta): copia direta de memoria
            if (splashActive) { EnsureBgCache(pw, ph); paintBuffer.CopyFrom(bgCache); }
            else { EnsureSceneCache(); paintBuffer.CopyFrom(fullCache); }
            using (Graphics bg = Graphics.FromImage(paintBuffer.Bmp)) PaintScene(bg);
            paintBuffer.Show(target, 0, 0);
        }
        // desenha o que muda por cima da base, que ja precisa estar no quadro (ver OnPaint)
        void PaintScene(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            if (splashActive) { DrawSplash(g); return; }
            DrawSceneStars(g);
            if (launching == null || (launchPresented && !closingGame)) EndLoader();
            LayoutInfo l = GetLayout();
            if (HeaderLogoLive) DrawHeaderLogo(g, l);
            DrawToast(g, l);
            if (launching != null && (!launchPresented || closingGame)) DrawLaunchOverlay(g);
            DrawUpdate(g);
            DrawSplashFade(g);
        }
        void DrawPanelBox(Graphics g, RectangleF p, float rad, Color glowColor)
        {
            float u = U;
            FillRound(g, new RectangleF(p.X + 2f * u, p.Y + 10f * u, p.Width, p.Height), rad, Color.FromArgb(95, 0, 0, 0));
            FillRound(g, RectangleF.Inflate(p, 8f * u, 8f * u), rad + 8f * u, A(glowColor, 18));
            using (var path = Round(p, rad))
            using (var bg = new LinearGradientBrush(new RectangleF(p.X, p.Y, Math.Max(4f, p.Width), Math.Max(4f, p.Height)), A(Look.PanelTop, 252), A(Look.PanelBottom, 252), 90f))
            {
                g.FillPath(bg, path);
                using (var pen = new Pen(A(glowColor, 95), Math.Max(1f, 1.4f * u))) g.DrawPath(pen, path);
            }
        }
        void DrawLaunchOverlay(Graphics g) { DrawLaunch(g); }
        void DrawExitConfirm(Graphics g)
        {
            float u = U;
            using (var dim = new SolidBrush(Color.FromArgb(186, 5, 7, 20))) g.FillRectangle(dim, 0, 0, W, H);
            float pw = Math.Min(W - 60f * u, 720f * u), ph = 330f * u;
            var p = new RectangleF((W - pw) / 2f, (H - ph) / 2f, pw, ph);
            DrawPanelBox(g, p, 28f * u, Accent1);
            float x = p.X + 44f * u, w = pw - 88f * u;
            DrawText(g, "Fechar o Noah Play?", F("Segoe UI", 34f * u, FontStyle.Bold), TextMain,
                new RectangleF(x, p.Y + 34f * u, w, 48f * u), StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, "Os jogos abertos continuam rodando.", F("Segoe UI", 22f * u, FontStyle.Regular), TextSub,
                new RectangleF(x, p.Y + 104f * u, w, 36f * u), StringAlignment.Center, StringAlignment.Center, true);
            float gap = 18f * u, bw = (w - gap) / 2f, bh = 64f * u, by = p.Bottom - 40f * u - bh;
            confirmNoRect = new RectangleF(x, by, bw, bh);
            confirmYesRect = new RectangleF(x + bw + gap, by, bw, bh);
            DrawConfirmButton(g, confirmNoRect, "Cancelar", Color.FromArgb(228, 218, 226, 250), Color.FromArgb(64, 255, 255, 255));
            DrawConfirmButton(g, confirmYesRect, "Fechar", Color.FromArgb(255, 255, 196, 200), Color.FromArgb(230, 255, 112, 132));
        }
        // botao escuro: a cor fica so na letra e no contorno fino
        void DrawConfirmButton(Graphics g, RectangleF r, string text, Color letter, Color edge)
        {
            float u = U;
            FillRound(g, r, 18f * u, Color.FromArgb(110, 8, 10, 18));
            FillRound(g, r, 18f * u, A(edge, 22));
            StrokeRound(g, r, 18f * u, edge, Math.Max(1f, 1.6f * u));
            DrawText(g, text, F("Segoe UI", 22f * u, FontStyle.Bold), letter, r, StringAlignment.Center, StringAlignment.Center, true);
        }
    }
}
