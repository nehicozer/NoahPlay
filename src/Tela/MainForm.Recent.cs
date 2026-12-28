// ============================================================
//  NOAH PLAY - faixa "Continuar jogando"
//  Fica em cima da grade, em todas as abas, com os ultimos jogos
//  abertos. Aceita controle, teclado e mouse.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        // jogo selecionado na faixa ("" = a selecao esta na grade)
        string recentId = "";
        readonly List<Hit> recentHits = new List<Hit>();

        bool InRecent { get { return RecentIndex(RecentGames(GetLayout())) >= 0; } }

        List<Game> RecentGames(LayoutInfo l)
        {
            var list = new List<Game>();
            if (l.Recent.Height <= 0f) return list;
            foreach (Game g in allGames) if (g.LastPlayed > 0) list.Add(g);
            list.Sort(delegate(Game a, Game b)
            {
                int c = b.LastPlayed.CompareTo(a.LastPlayed);
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            if (list.Count > l.Cols) list.RemoveRange(l.Cols, list.Count - l.Cols);
            return list;
        }

        int RecentIndex(List<Game> list)
        {
            if (recentId.Length == 0) return -1;
            return list.FindIndex(delegate(Game g) { return g.Id == recentId; });
        }

        // Reserva a faixa no topo e deixa a grade com fileiras inteiras, terminando junto com o painel.
        void PlaceRecent(LayoutInfo l)
        {
            if (!allGames.Exists(delegate(Game g) { return g.LastPlayed > 0; })) return;
            float u = U, step = l.TileH + l.GapY, total = l.Grid.Height;
            int rows = (int)Math.Floor((total - 126f * u + l.GapY) / step);
            if (rows < 1) return; // tela baixa demais: fica so a grade
            float strip = Math.Min(total - (rows * step - l.GapY), 160f * u);
            l.Recent = new RectangleF(l.Grid.X, l.Grid.Y, l.Grid.Width, strip - l.GapY);
            l.Grid = new RectangleF(l.Grid.X, l.Grid.Y + strip, l.Grid.Width, rows * step - l.GapY);
        }

        // Trata o direcional entre a faixa e a grade. Devolve true quando ja resolveu o movimento.
        bool MoveRecent(int dx, int dy, LayoutInfo l)
        {
            var list = RecentGames(l);
            int index = RecentIndex(list);
            if (index < 0)
            {
                recentId = "";
                if (dy >= 0 || selected >= l.Cols || list.Count == 0) return false;
                recentId = list[Math.Min(selected, list.Count - 1)].Id;
                return true;
            }
            if (dy > 0)
            {
                if (viewGames.Count == 0) return true;
                recentId = "";
                selected = Math.Min(index, viewGames.Count - 1);
                UpdateScrollTarget(l);
            }
            else if (dx != 0) recentId = list[Math.Max(0, Math.Min(list.Count - 1, index + dx))].Id;
            return true;
        }

        void DrawRecent(Graphics g, LayoutInfo l)
        {
            recentHits.Clear();
            var list = RecentGames(l);
            if (list.Count == 0) return;
            float u = U, top = l.Recent.Y;
            int focus = RecentIndex(list);

            DrawText(g, "CONTINUAR JOGANDO", F("Segoe UI", 12f * u, FontStyle.Bold), Mix(Accent1, Color.White, 0.35f),
                new RectangleF(l.Grid.X + 2f * u, top, 300f * u, 20f * u), StringAlignment.Near, StringAlignment.Center, true);
            using (var line = new LinearGradientBrush(new RectangleF(l.Grid.X, top, Math.Max(4f, l.Grid.Width), 20f * u), A(Accent1, 110), A(Accent1, 0), 0f))
                g.FillRectangle(line, l.Grid.X + 170f * u, top + 10f * u, l.Grid.Width - 170f * u, Math.Max(1f, 1f * u));

            float y = top + 28f * u, h = l.Recent.Bottom - y;
            for (int i = 0; i < list.Count; i++)
            {
                Game game = list[i];
                var r = new RectangleF(l.Grid.X + i * (l.TileW + l.GapX), y, l.TileW, h);
                recentHits.Add(new Hit { Rect = r, Index = i });
                DrawRecentCard(g, game, r, i == focus);
            }
        }

        // cada item da faixa e desenhado uma vez (reduzir a capa e caro); depois so e colado
        readonly Dictionary<string, KeyValuePair<Image, Bitmap>> recentCache = new Dictionary<string, KeyValuePair<Image, Bitmap>>();

        void ClearRecentCache()
        {
            foreach (var e in recentCache.Values) e.Value.Dispose();
            recentCache.Clear();
        }

        void DrawRecentCard(Graphics g, Game game, RectangleF r, bool on)
        {
            string when = FormatLastPlayed(game.LastPlayed);
            int pad = CardPad;
            // guarda a parte quebrada da posicao: o resultado sai identico ao desenho direto
            int left = (int)Math.Floor(r.X) - pad, top = (int)Math.Floor(r.Y) - pad;
            string key = game.Id + "|" + game.Title + "|" + when + "|" + r + (on ? "f" : "");
            KeyValuePair<Image, Bitmap> entry;
            bool found = recentCache.TryGetValue(key, out entry);
            if (!found || entry.Key != game.Banner)
            {
                if (found) { entry.Value.Dispose(); recentCache.Remove(key); }
                else if (recentCache.Count >= 24) ClearRecentCache();
                var bmp = new Bitmap((int)Math.Ceiling(r.Width) + pad * 2 + 1, (int)Math.Ceiling(r.Height) + pad * 2 + 1, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics cg = Graphics.FromImage(bmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    PaintRecentCard(cg, game, new RectangleF(r.X - left, r.Y - top, r.Width, r.Height), on, when);
                }
                entry = new KeyValuePair<Image, Bitmap>(game.Banner, bmp);
                recentCache[key] = entry;
            }
            Blit(g, entry.Value, left, top);
        }

        void PaintRecentCard(Graphics g, Game game, RectangleF r, bool on, string when)
        {
            float u = U, rad = 14f * u;
            if (on) r = RectangleF.Inflate(r, 3f * u, 3f * u);
            if (on) FillRound(g, RectangleF.Inflate(r, 5f * u, 5f * u), rad + 5f * u, A(Accent1, 26));
            using (var path = Round(r, rad))
            {
                using (var fill = new SolidBrush(Color.FromArgb(255, 17, 24, 40))) g.FillPath(fill, path);
                if (on) using (var tint = new SolidBrush(A(Accent1, 30))) g.FillPath(tint, path);
                float tw = r.Height / CoverRatio;
                if (game.Banner != null)
                {
                    GraphicsState st = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    CoverWhole(g, game.Banner, new RectangleF(r.X - 1f, r.Y - 1f, tw + 1f, r.Height + 2f));
                    g.Restore(st);
                }
                using (var pen = new Pen(on ? A(Accent1, 225) : Color.FromArgb(46, 255, 255, 255), Math.Max(1f, (on ? 1.8f : 1.1f) * u))) g.DrawPath(pen, path);
                float x = r.X + tw + 14f * u, w = r.Right - x - 12f * u;
                DrawText(g, game.Title, F("Segoe UI", 15.5f * u, FontStyle.Bold), TextMain, new RectangleF(x, r.Y + r.Height / 2f - 24f * u, w, 24f * u), StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, char.ToUpper(when[0]) + when.Substring(1), F("Segoe UI", 12.5f * u, FontStyle.Regular), TextSub, new RectangleF(x, r.Y + r.Height / 2f + 2f * u, w, 20f * u), StringAlignment.Near, StringAlignment.Center, true);
            }
        }

        // Mouse na faixa: devolve o jogo embaixo do ponteiro.
        Game RecentAt(Point p)
        {
            foreach (Hit h in recentHits)
                if (h.Rect.Contains(p))
                {
                    var list = RecentGames(GetLayout());
                    return h.Index < list.Count ? list[h.Index] : null;
                }
            return null;
        }
    }
}
