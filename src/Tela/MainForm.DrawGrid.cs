// ============================================================
//  NOAH PLAY - desenho: grade de jogos, cartoes, rolagem, dicas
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
        void DrawGrid(Graphics g, LayoutInfo l)
        {
            tileHits.Clear();
            recentHits.Clear();
            DrawRecent(g, l);
            if (viewGames.Count == 0) { DrawEmptyGrid(g, l); return; }
            bool inRecent = InRecent;
            GraphicsState state = g.Save();
            // a area de recorte tem folga para o contorno do jogo selecionado aparecer inteiro
            RectangleF view = RectangleF.Inflate(l.Grid, FocusRoom, FocusRoom);
            g.SetClip(view, CombineMode.Intersect);
            for (int i = 0; i < viewGames.Count; i++)
            {
                int row = i / l.Cols, col = i % l.Cols;
                float x = l.Grid.X + col * (l.TileW + l.GapX);
                float y = l.Grid.Y + row * (l.TileH + l.GapY) - scrollY;
                var r = new RectangleF(x, y, l.TileW, l.TileH);
                if (r.Bottom < view.Top || r.Top > view.Bottom) continue;
                DrawCard(g, viewGames[i], r, i == selected && !inRecent);
                if (r.Bottom > l.Grid.Top && r.Top < l.Grid.Bottom)
                    tileHits.Add(new Hit { Rect = r, Index = i });
            }
            g.Restore(state);
            DrawScrollbar(g, l);
        }

        // cada cartao e desenhado uma vez; ao navegar, so e colado na posicao certa
        class CardEntry { public Bitmap Bmp; public Image Banner, Icon; public bool Favorite; }
        readonly Dictionary<string, CardEntry> cardCache = new Dictionary<string, CardEntry>();
        readonly Dictionary<Image, Bitmap> coverCache = new Dictionary<Image, Bitmap>();

        void ClearCardCache()
        {
            foreach (var e in cardCache.Values) e.Bmp.Dispose();
            cardCache.Clear();
            foreach (var b in coverCache.Values) b.Dispose();
            coverCache.Clear();
        }

        void DrawCard(Graphics g, Game game, RectangleF r, bool focus)
        {
            int pad = (int)Math.Ceiling(FocusRoom) + 2;
            string key = game.Id + "|" + (int)r.Width + "x" + (int)r.Height + (focus ? "f" : "");
            CardEntry e;
            bool found = cardCache.TryGetValue(key, out e);
            if (!found || e.Banner != game.Banner || e.Icon != game.Icon || e.Favorite != game.Favorite)
            {
                if (found) e.Bmp.Dispose();
                else if (cardCache.Count > 600) ClearCardCache();
                e = new CardEntry { Banner = game.Banner, Icon = game.Icon, Favorite = game.Favorite };
                e.Bmp = new Bitmap((int)r.Width + pad * 2, (int)r.Height + pad * 2, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var cg = Graphics.FromImage(e.Bmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    DrawTile(cg, game, new RectangleF(pad, pad, (int)r.Width, (int)r.Height), focus);
                }
                cardCache[key] = e;
            }
            g.DrawImageUnscaled(e.Bmp, (int)Math.Round(r.X) - pad, (int)Math.Round(r.Y) - pad);
        }

        // capa grande do painel: redimensionada uma unica vez
        void CachedCover(Graphics g, Image img, RectangleF dest)
        {
            int w = (int)Math.Ceiling(dest.Width), h = (int)Math.Ceiling(dest.Height);
            Bitmap b;
            if (!coverCache.TryGetValue(img, out b) || b.Width != w || b.Height != h)
            {
                if (b != null) b.Dispose();
                b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var cg = Graphics.FromImage(b))
                {
                    cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    CoverWhole(cg, img, new RectangleF(0, 0, w, h));
                }
                coverCache[img] = b;
            }
            g.DrawImage(b, new Rectangle((int)dest.X, (int)dest.Y, w, h));
        }

        void DrawTile(Graphics g, Game game, RectangleF r, bool focus)
        {
            float u = U;
            Color sc = SourceColor(game.Source);
            float rad = 16f * u;
            if (focus) r = RectangleF.Inflate(r, 3f*u, 3f*u);

            // brilho em volta do cartao selecionado
            if (focus)
            {
                for (int k = 3; k >= 1; k--)
                {
                    float grow = 2.5f * u + k * 3.0f * u;
                    FillRound(g, RectangleF.Inflate(r, grow, grow), rad + grow, A(sc, 17 - k * 4));
                }
            }

            using (var clip = Round(r, rad))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (var baseB = new SolidBrush(Color.FromArgb(255, 13, 15, 36))) g.FillRectangle(baseB, r);

                if (game.Banner != null)
                {
                    // a capa preenche o cartao inteiro, sem bordas (o cartao tem o formato dela)
                    CoverWhole(g, game.Banner, RectangleF.Inflate(r, 1f, 1f));
                    float topH = r.Height * 0.30f;
                    using (var top = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1f, r.Width, topH + 2f), Color.FromArgb(120, 4, 6, 18), Color.FromArgb(0, 4, 6, 18), 90f))
                        g.FillRectangle(top, r.X, r.Y, r.Width, topH);
                    float lowY = r.Bottom - r.Height * 0.62f;
                    using (var shade = new LinearGradientBrush(new RectangleF(r.X, lowY - 2f, Math.Max(4f, r.Width), r.Height * 0.62f + 2f), Color.FromArgb(0, 6, 8, 22), Color.FromArgb(236, 6, 8, 22), 90f))
                        g.FillRectangle(shade, r.X, lowY, r.Width, r.Height * 0.62f);
                }
                else
                {
                    float hue = game.Tint >= 0 ? game.Tint : HueOf(game.Id);
                    Color c1 = Hsv(hue, 0.56f, 0.40f);
                    Color c2 = Hsv(hue + 40f, 0.62f, 0.15f);
                    using (var br = new LinearGradientBrush(new RectangleF(r.X - 2f, r.Y - 2f, r.Width + 4f, r.Height + 4f), c1, c2, 35f))
                        g.FillRectangle(br, r);

                    // aneis decorativos
                    using (var pen = new Pen(Color.FromArgb(30, 255, 255, 255), Math.Max(1f, 1.6f * u)))
                    {
                        float ccx = r.X + r.Width * 0.84f, ccy = r.Y + r.Height * 0.16f;
                        float rr = r.Height * 0.52f;
                        g.DrawEllipse(pen, ccx - rr, ccy - rr, rr * 2f, rr * 2f);
                        rr = r.Height * 0.80f;
                        g.DrawEllipse(pen, ccx - rr, ccy - rr, rr * 2f, rr * 2f);
                    }

                    float isz = r.Height * 0.44f;
                    if (game.Icon != null)
                    {
                        var ir = new RectangleF(r.X + 18f * u, r.Y + r.Height * 0.14f, isz, isz);
                        FillRound(g, new RectangleF(ir.X + 2f * u, ir.Y + 3f * u, ir.Width, ir.Height), 10f * u, Color.FromArgb(70, 0, 0, 0));
                        g.DrawImage(game.Icon, ir);
                    }
                    else
                    {
                        string letter = string.IsNullOrEmpty(game.Title) ? "?" : game.Title.Substring(0, 1).ToUpperInvariant();
                        var lf = F("Segoe UI", r.Height * 0.40f, FontStyle.Bold);
                        DrawText(g, letter, lf, Color.FromArgb(225, 255, 255, 255),
                            new RectangleF(r.X + 14f * u, r.Y + 6f * u, isz + 14f * u, isz + 10f * u), StringAlignment.Center, StringAlignment.Center, true);
                    }

                    float lowY = r.Bottom - r.Height * 0.5f;
                    using (var shade = new LinearGradientBrush(new RectangleF(r.X, lowY - 2f, Math.Max(4f, r.Width), r.Height * 0.5f + 2f), Color.FromArgb(0, 4, 6, 18), Color.FromArgb(200, 4, 6, 18), 90f))
                        g.FillRectangle(shade, r.X, lowY, r.Width, r.Height * 0.5f);
                }

                // selo da fonte (canto superior esquerdo)
                var badgeFont = F("Segoe UI", 10.5f * u, FontStyle.Bold);
                string badge = string.IsNullOrEmpty(game.Badge) ? game.Source : game.Badge;
                float bw = TextW(g, badge, badgeFont) + 29f * u;
                float bh = 21f * u;
                var br2 = new RectangleF(r.X + 10f * u, r.Y + 10f * u, bw, bh);
                FillRound(g, br2, bh / 2f, Color.FromArgb(170, 8, 10, 26));
                StrokeRound(g, br2, bh / 2f, A(sc, 115), Math.Max(1f, 1f * u));
                using (var b = new SolidBrush(sc)) g.FillEllipse(b, br2.X + 8f * u, br2.Y + bh / 2f - 3f * u, 6f * u, 6f * u);
                DrawText(g, badge, badgeFont, Color.FromArgb(242, 236, 242, 255), new RectangleF(br2.X + 19f * u, br2.Y, bw - 19f * u, bh), StringAlignment.Near, StringAlignment.Center, true);

                // favorito (canto superior direito)
                if (game.Favorite)
                {
                    float sx = r.Right - 26f * u, sy = r.Y + 22f * u;
                    using (var c = new SolidBrush(Color.FromArgb(150, 8, 10, 26))) g.FillEllipse(c, sx - 15f * u, sy - 15f * u, 30f * u, 30f * u);
                    using (var p = StarPath(sx, sy, 10.5f * u, 4.6f * u))
                    using (var b = new SolidBrush(Color.FromArgb(255, 255, 208, 96))) g.FillPath(b, p);
                }

                // Marca do jogo quando disponivel, preservando o titulo.
                if (game.Logo != null)
                {
                    float scLogo = Math.Min(r.Width * 0.27f / game.Logo.Width, r.Height * 0.20f / game.Logo.Height);
                    float lw = game.Logo.Width * scLogo, lh = game.Logo.Height * scLogo;
                    g.DrawImage(game.Logo, new RectangleF(r.Right - (game.Favorite ? 43f : 12f)*u - lw, r.Y + 11f*u, lw, lh));
                }

                // titulo na base do cartao
                var tf = F("Segoe UI", 16.5f * u, FontStyle.Bold);
                var tr = new RectangleF(r.X + 14f * u, r.Bottom - 44f * u, r.Width - 28f * u, 32f * u);
                DrawText(g, game.Title, tf, Color.FromArgb(150, 0, 0, 0), new RectangleF(tr.X + 1.3f * u, tr.Y + 1.6f * u, tr.Width, tr.Height), StringAlignment.Near, StringAlignment.Far, true);
                DrawText(g, game.Title, tf, Color.FromArgb(250, 250, 252, 255), tr, StringAlignment.Near, StringAlignment.Far, true);

                g.Restore(st);
            }

            // borda
            DrawMirageFrame(g, r, u, focus);
            using (var bp = Round(r, rad))
            {
                if (!focus)
                {
                    using (var pen = new Pen(Color.FromArgb(32, 255, 255, 255), Math.Max(1f, 1.1f * u))) g.DrawPath(pen, bp);
                }
            }
        }

        void DrawEmptyGrid(Graphics g, LayoutInfo l)
        {
            float u = U;
            var r = l.Grid;
            using (var p = Round(r, 22f * u))
            {
                using (var fill = new SolidBrush(Color.FromArgb(14, 255, 255, 255))) g.FillPath(fill, p);
                using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1f, 1.4f * u))) { pen.DashStyle = DashStyle.Dash; g.DrawPath(pen, p); }
            }
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float pulse = 0.65f + 0.35f * (float)Math.Sin(time * 3.2f);
            using (var sp = SparkPath(cx, cy - 64f * u, 26f * u, 7f * u))
            using (var b = new SolidBrush(A(Accent1, (int)(150 + 90 * pulse)))) g.FillPath(b, sp);

            string title, sub;
            if (scanning && allGames.Count == 0)
            {
                title = "Procurando jogos...";
                sub = "Lendo Steam, Riot, Xbox e as pastas dos discos. Isso leva alguns segundos.";
            }
            else if (category == "Favoritos")
            {
                title = "Nenhum favorito ainda";
                sub = "Selecione um jogo e aperte X (ou F) para colocá-lo aqui.";
            }
            else if (category == "Todos")
            {
                title = "Nenhum jogo encontrado";
                sub = "Aperte Y (ou R) para procurar de novo. Você também pode colocar atalhos na pasta Jogos do Noah Play.";
            }
            else
            {
                title = "Nenhum jogo em " + category;
                sub = "Use LB / RB (ou Q / E) para trocar de categoria, ou Y (R) para procurar de novo.";
            }

            DrawText(g, title, F("Segoe UI", 23f * u, FontStyle.Bold), TextMain, new RectangleF(r.X + 30f * u, cy - 16f * u, r.Width - 60f * u, 40f * u), StringAlignment.Center, StringAlignment.Center, true);
            DrawText(g, sub, F("Segoe UI", 14f * u, FontStyle.Regular), TextSub, new RectangleF(r.X + 60f * u, cy + 30f * u, r.Width - 120f * u, 64f * u), StringAlignment.Center, StringAlignment.Near, false);
        }

        void DrawScrollbar(Graphics g, LayoutInfo l)
        {
            if (viewGames.Count == 0) return;
            float u = U;
            int rows = (viewGames.Count + l.Cols - 1) / l.Cols;
            float contentH = rows * (l.TileH + l.GapY) - l.GapY;
            float maxScroll = contentH - l.Grid.Height;
            if (maxScroll <= 2f) return;
            float tw = 5f * u;
            float tx = l.Grid.Right + 8f * u;
            FillRound(g, new RectangleF(tx, l.Grid.Y, tw, l.Grid.Height), tw / 2f, Color.FromArgb(24, 255, 255, 255));
            float thumbH = Math.Max(44f * u, l.Grid.Height * l.Grid.Height / contentH);
            float thumbY = l.Grid.Y + (l.Grid.Height - thumbH) * Clamp01(scrollY / maxScroll);
            FillRound(g, new RectangleF(tx, thumbY, tw, thumbH), tw / 2f, A(Accent1, 175));
        }

        // ================= notificacao (toast) =================

        void DrawToast(Graphics g, LayoutInfo l)
        {
            if (string.IsNullOrEmpty(toastText) || time >= toastUntil) return;
            float u = U;
            float total = Math.Max(0.01f, toastUntil - toastStart);
            float elapsed = time - toastStart;
            float alpha = Math.Min(Clamp01(elapsed / 0.16f), Clamp01((total - elapsed) / 0.35f));
            if (alpha <= 0.01f) return;
            var font = F("Segoe UI", 13.5f * u, FontStyle.Bold);
            float tw = TextW(g, toastText, font);
            float h = 38f * u, w = tw + 52f * u;
            float y = l.Hints.Y - 48f * u;
            float x = (W - w) / 2f;
            var r = new RectangleF(x, y, w, h);
            FillRound(g, r, h / 2f, Color.FromArgb((int)(238 * alpha), 16, 19, 46));
            StrokeRound(g, r, h / 2f, A(Accent1, (int)(120 * alpha)), Math.Max(1f, 1.2f * u));
            using (var b = new SolidBrush(A(Accent1, (int)(255 * alpha)))) g.FillEllipse(b, r.X + 18f * u, r.Y + h / 2f - 4f * u, 8f * u, 8f * u);
            DrawText(g, toastText, font, A(Color.FromArgb(245, 247, 255), (int)(255 * alpha)),
                new RectangleF(r.X + 34f * u, r.Y, tw + 6f * u, h), StringAlignment.Near, StringAlignment.Center, true);
        }

        // ================= barra de dicas (rodape) =================

        void DrawHints(Graphics g, LayoutInfo l)
        {
            float u = U;
            string[][] items;
            if (exitConfirm)
                items = new string[][] { new string[] { "A / Enter", "Fechar" }, new string[] { "B / Esc", "Cancelar" } };
            else if (showHelp)
                items = new string[][] { new string[] { "A / B / Esc", "Fechar ajuda" } };
            else if (launching != null && launchPresented && launchReady && !closingGame)
                items = new string[][] { new string[] { "A / Enter", "Voltar ao jogo" } };
            else if (launching != null)
                items = new string[][] { new string[] { "Aguarde", "abrindo o jogo..." } };
            else
                items = new string[][] {
                    new string[] { "A / Enter", "Jogar" },
                    new string[] { "X / F", "Favorito" },
                    new string[] { "Y / R", "Atualizar" },
                    new string[] { "LB / RB / Q E", "Categoria" },
                    new string[] { "Start / H", "Ajuda e TV" },
                    new string[] { "F3 / F4", "Skin / Tela" },
                    new string[] { "B / Esc", "Sair" }
                };

            // linha fina acima
            float ly = l.Hints.Y - 3f * u;
            using (var line = new LinearGradientBrush(new RectangleF(l.Hints.X, ly, Math.Max(4f, l.Hints.Width), 2f * u), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(34, 255, 255, 255), 0f))
            {
                var blend = new ColorBlend(3);
                blend.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(36, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                blend.Positions = new float[] { 0f, 0.5f, 1f };
                line.InterpolationColors = blend;
                g.FillRectangle(line, l.Hints.X, ly, l.Hints.Width, Math.Max(1f, 1.2f * u));
            }

            DrawKeyHints(g, items, l.Hints);
        }

        // ================= letras de rodape (todas as telas) =================

        // Letra pequena, fina e acinzentada fica embacada, ainda mais na TV. Aqui ela e maior,
        // mais grossa, quase branca e encaixada nos pontos da tela.
        const float FooterSize = 16f, FooterKeySize = 15f;
        static readonly Color FooterColor = Color.FromArgb(232, 238, 252);

        Font FooterFont(float px) { return F("Segoe UI Semibold", px, FontStyle.Regular); }

        static float FooterTextW(Graphics g, string text, Font font)
        {
            var before = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float w = TextW(g, text, font);
            g.TextRenderingHint = before;
            return w;
        }

        static void DrawFooterText(Graphics g, string text, Font font, Color color, RectangleF r, StringAlignment align)
        {
            var before = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            DrawText(g, text, font, color, r, align, StringAlignment.Center, true);
            g.TextRenderingHint = before;
        }

        float KeyHintWidth(Graphics g, string key, string label, float u)
        {
            return FooterTextW(g, key, FooterFont(FooterKeySize * u)) + 30f * u +
                FooterTextW(g, label, FooterFont(FooterSize * u));
        }

        // um botao e o que ele faz; devolve onde comeca o proximo
        float DrawKeyHint(Graphics g, string key, string label, float x, float cy, float u, bool main)
        {
            Font keyFont = FooterFont(FooterKeySize * u), textFont = FooterFont(FooterSize * u);
            float kw = FooterTextW(g, key, keyFont) + 22f * u, lw = FooterTextW(g, label, textFont);
            var r = new RectangleF(x, cy - 15f * u, kw, 30f * u);
            FillRound(g, r, 9f * u, main ? A(Accent1, 58) : Color.FromArgb(34, 255, 255, 255));
            StrokeRound(g, r, 9f * u, main ? A(Accent1, 190) : Color.FromArgb(105, 255, 255, 255), 1.2f * u);
            DrawFooterText(g, key, keyFont, Color.White, r, StringAlignment.Center);
            DrawFooterText(g, label, textFont, FooterColor, new RectangleF(r.Right + 8f * u, r.Y, lw + 8f * u, r.Height), StringAlignment.Near);
            return r.Right + 8f * u + lw + 24f * u;
        }

        // fileira de botoes no meio da area; em telas estreitas diminui para caber inteira
        void DrawKeyHints(Graphics g, string[][] items, RectangleF area)
        {
            float u = U, total = -24f * u;
            foreach (string[] it in items) total += KeyHintWidth(g, it[0], it[1], u) + 24f * u;
            if (total > area.Width) { u *= area.Width / total; total = area.Width; }
            float x = area.X + (area.Width - total) / 2f;
            for (int i = 0; i < items.Length; i++)
                x = DrawKeyHint(g, items[i][0], items[i][1], x, area.Y + area.Height / 2f, u, i == 0);
        }
    }
}
