// ============================================================
//  NOAH PLAY - adianta o desenho dos cartoes
//  Reduzir uma capa e a parte cara de trocar de jogo. Com a tela
//  tranquila, os cartoes e as capas perto da selecao sao preparados
//  aos poucos; quando a pessoa navega, eles so precisam ser colados.
// ============================================================
using System;
using System.Drawing;

namespace NoahPlay
{
    public partial class MainForm
    {
        const double WarmQuietMs = 250;             // espera depois do ultimo comando
        const double WarmSliceMs = 6;               // tempo por vez, para nao travar a animacao
        // PC mais fraco (8 GB de memoria ou menos, ou 4 nucleos ou menos): o Noah guarda menos
        // desenho pronto, anima com menos quadros e descansa antes
        static readonly bool WeakPc = LowMemoryPc() || Environment.ProcessorCount <= 4;
        static readonly long WarmBudget = (WeakPc ? 64L : 160L) * 1024 * 1024;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);

        static bool LowMemoryPc()
        {
            try { long kb; return GetPhysicallyInstalledSystemMemory(out kb) && kb <= 8L * 1024 * 1024; }
            catch { return false; }
        }

        double lastInputMs = -100000;
        string warmDone = "";
        Bitmap warmMeasure;

        void WarmCards()
        {
            if (trimmed || launching != null || assist != null || feedback != null || viewGames.Count == 0) return;
            // no menu inicial, so depois da entrada e sem atrapalhar a saida
            if (HomeOnScreen && (homeLeaveAt >= 0f || homeOther != null || time - homeAt < EnterSeconds + 0.5f || panelT > 0f)) return;
            if (scrollY != scrollTarget) return;
            double start = frameClock.Elapsed.TotalMilliseconds;
            if (start - lastInputMs < WarmQuietMs) return;
            string state = SceneKey();
            if (state == warmDone) return;

            LayoutInfo l = GetLayout();
            long card = 4L * (l.TileW + CardPad * 2) * (l.TileH + CardPad * 2);
            long cover = (long)(4f * l.Detail.Width * l.Detail.Width * CoverRatio);
            int limit = (int)Math.Max(12, Math.Min(120, WarmBudget / (card * 2 + cover)));
            // do jogo selecionado para fora
            for (int step = 0; step < limit * 2; step++)
            {
                int i = selected + (step % 2 == 0 ? step / 2 : -(step + 1) / 2);
                if (i < 0 || i >= viewGames.Count) continue;
                Game game = viewGames[i];
                if (game.Banner == null) continue; // a capa ainda esta sendo lida
                if (!WarmGame(game, l)) continue;
                if (frameClock.Elapsed.TotalMilliseconds - start >= WarmSliceMs) return;
            }
            warmDone = state;
        }

        // prepara o que falta de um jogo; false = ja estava tudo pronto
        bool WarmGame(Game game, LayoutInfo l)
        {
            foreach (bool focus in new bool[] { false, true })
            {
                CardEntry e;
                if (cardCache.TryGetValue(CardKey(game, l.TileW, l.TileH, focus), out e) && e.Matches(game)) continue;
                CardBitmap(game, l.TileW, l.TileH, focus);
                return true;
            }
            if (warmMeasure == null) warmMeasure = new Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(warmMeasure))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                RectangleF rect = DetailBannerRect(g, l.Detail, game);
                if (HasCover(game.Banner, rect)) return false;
                CoverBitmap(game.Banner, rect);
            }
            return true;
        }
    }
}
