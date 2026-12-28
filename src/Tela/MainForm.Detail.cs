// ============================================================
//  NOAH PLAY - desenho: painel de detalhes do jogo selecionado
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        static readonly Color CardTop = Color.FromArgb(255, 24, 34, 52);
        static readonly Color CardBot = Color.FromArgb(255, 13, 20, 34);

        float DrawPill(Graphics g, string text, float x, float y, float h, Color color, bool tinted)
        {
            float u = U;
            var font = F("Segoe UI", 11.5f * u, FontStyle.Bold);
            float w = TextW(g, text, font) + 22f * u;
            var r = new RectangleF(x, y, w, h);
            if (tinted)
            {
                FillRound(g, r, h / 2f, A(color, 42));
                StrokeRound(g, r, h / 2f, A(color, 125), Math.Max(1f, 1f * u));
            }
            else
            {
                FillRound(g, r, h / 2f, Color.FromArgb(16, 255, 255, 255));
                StrokeRound(g, r, h / 2f, Color.FromArgb(42, 255, 255, 255), Math.Max(1f, 1f * u));
            }
            Color tc = tinted ? Mix(color, Color.White, 0.55f) : Color.FromArgb(214, 206, 216, 242);
            DrawText(g, text, font, tc, new RectangleF(r.X, r.Y, r.Width, r.Height), StringAlignment.Center, StringAlignment.Center, true);
            return r.Right;
        }

        static string DefaultDesc(Game game)
        {
            switch (game.Source)
            {
                case "Steam": return "Jogo da sua biblioteca Steam. Abre pela Steam com sua conta já conectada.";
                case "Riot": return "Jogo da Riot Games. Abre pelo Riot Client instalado neste PC.";
                case "Xbox": return "Jogo Xbox / Microsoft Store instalado neste PC.";
                case "Epic": return "Jogo da Epic Games Store.";
                case "GOG": return "Jogo da GOG.";
                case "Ubisoft": return "Jogo da Ubisoft instalado neste PC.";
                default: return "Jogo instalado neste PC.";
            }
        }

        static string WhereText(Game game)
        {
            if (game.LaunchMode == 1 && game.Url != null && game.Url.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
                return "Steam · " + game.Exe;
            if (game.LaunchMode == 3) return "Xbox · " + game.Url;
            if (game.LaunchMode == 2) return "Riot Client · " + game.Exe;
            return game.Exe;
        }

        static string FormatLastPlayed(long unix)
        {
            if (unix <= 0) return "nunca jogado";
            try
            {
                DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToLocalTime();
                DateTime today = DateTime.Today;
                if (dt.Date == today) return "hoje às " + dt.ToString("HH:mm");
                if (dt.Date == today.AddDays(-1)) return "ontem às " + dt.ToString("HH:mm");
                return dt.ToString("dd/MM/yyyy");
            }
            catch { return "nunca jogado"; }
        }

        void DrawDetail(Graphics g, LayoutInfo l)
        {
            playButtonRect = RectangleF.Empty;
            float u = U;
            var d = l.Detail;
            float rad = 24f * u;
            using (var card = Round(d, rad))
            {
                using (var bg = new LinearGradientBrush(new RectangleF(d.X, d.Y - 2f, Math.Max(4f, d.Width), d.Height + 4f), CardTop, CardBot, 90f))
                    g.FillPath(bg, card);

                Game game = Current;
                if (game == null)
                {
                    float cx = d.X + d.Width / 2f, cy = d.Y + d.Height * 0.40f;
                    using (var sp = SparkPath(cx, cy, 30f * u, 8f * u))
                    using (var b = new SolidBrush(A(Accent1, 200))) g.FillPath(b, sp);
                    DrawText(g, "Escolha um jogo", F("Segoe UI", 25f * u, FontStyle.Bold), TextMain, new RectangleF(d.X + 30f * u, cy + 48f * u, d.Width - 60f * u, 40f * u), StringAlignment.Center, StringAlignment.Center, true);
                    string msg = (scanning && allGames.Count == 0)
                        ? "Procurando jogos instalados no PC, no SSD e no HD..."
                        : "Use as setas ou o direcional do controle para navegar e aperte A (ou Enter) para abrir.";
                    DrawText(g, msg, F("Segoe UI", 14f * u, FontStyle.Regular), TextSub, new RectangleF(d.X + 40f * u, cy + 100f * u, d.Width - 80f * u, 80f * u), StringAlignment.Center, StringAlignment.Near, false);
                }
                else
                {
                    DrawDetailContent(g, d, rad, card, game);
                }

                using (var pen = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1f, 1.2f * u))) g.DrawPath(pen, card);
                DrawMirageFrame(g, d, u, true);
            }
        }

        // altura dos textos e do botao JOGAR: a capa usa o que sobra, sem empurrar o botao para fora
        float DetailTextHeight(Graphics g, Game game, float cw)
        {
            float u = U;
            int lines = TextW(g, game.Title, F("Segoe UI", 26f * u, FontStyle.Bold)) <= cw ? 1 : 2;
            string desc = string.IsNullOrEmpty(game.Desc) ? DefaultDesc(game) : game.Desc;
            float dh = Math.Min(120f * u, MeasureWrapped(g, desc, F("Segoe UI", 14.5f * u, FontStyle.Regular), cw));
            float wh = Math.Min(60f * u, MeasureWrapped(g, WhereText(game), F("Segoe UI", 12.5f * u, FontStyle.Regular), cw));
            // espacos fixos entre os textos (142) + dica, botao e folga da base (134)
            return lines * 33f * u + dh + wh + 276f * u;
        }

        // lugar da capa grande no painel
        RectangleF DetailBannerRect(Graphics g, RectangleF d, Game game)
        {
            float cw = d.Width - 48f * U;
            return new RectangleF(d.X, d.Y, d.Width, Math.Min(d.Width * CoverRatio, d.Height - DetailTextHeight(g, game, cw)));
        }

        void DrawDetailContent(Graphics g, RectangleF d, float rad, GraphicsPath card, Game game)
        {
            float u = U;
            float pad = 24f * u;
            float cw = d.Width - pad * 2f;
            RectangleF bannerRect = DetailBannerRect(g, d, game);
            float bannerH = bannerRect.Height;
            Color seam = Mix(CardTop, CardBot, Clamp01(bannerH / d.Height));
            Color sc = SourceColor(game.Source);

            GraphicsState st = g.Save();
            g.SetClip(card, CombineMode.Intersect);

            // ----- capa / banner -----
            if (game.Banner != null)
            {
                CachedCover(g, game.Banner, bannerRect);
            }
            else
            {
                float hue = game.Tint >= 0 ? game.Tint : HueOf(game.Id);
                using (var br = new LinearGradientBrush(bannerRect, Hsv(hue, 0.58f, 0.46f), Hsv(hue + 45f, 0.62f, 0.16f), 35f))
                    g.FillRectangle(br, bannerRect);
                using (var pen = new Pen(Color.FromArgb(26, 255, 255, 255), Math.Max(1f, 2f * u)))
                {
                    float ccx = bannerRect.X + bannerRect.Width * 0.72f, ccy = bannerRect.Y + bannerRect.Height * 0.42f;
                    for (int i = 1; i <= 3; i++)
                    {
                        float rr = bannerH * 0.34f * i;
                        g.DrawEllipse(pen, ccx - rr, ccy - rr, rr * 2f, rr * 2f);
                    }
                }
                float isz = bannerH * 0.50f;
                float icx = d.X + d.Width / 2f - isz / 2f, icy = d.Y + bannerH / 2f - isz / 2f - 6f * u;
                if (game.Icon != null)
                {
                    FillRound(g, new RectangleF(icx + 3f * u, icy + 5f * u, isz, isz), 18f * u, Color.FromArgb(80, 0, 0, 0));
                    g.DrawImage(game.Icon, new RectangleF(icx, icy, isz, isz));
                }
                else
                {
                    string letter = string.IsNullOrEmpty(game.Title) ? "?" : game.Title.Substring(0, 1).ToUpperInvariant();
                    DrawText(g, letter, F("Segoe UI", isz * 0.9f, FontStyle.Bold), Color.FromArgb(230, 255, 255, 255), new RectangleF(icx, icy, isz, isz), StringAlignment.Center, StringAlignment.Center, true);
                }
            }

            // degrade para fundir a capa com o cartao
            float fadeY = d.Y + bannerH * 0.42f;
            float fadeH = bannerH * 0.58f + 2f;
            using (var fade = new LinearGradientBrush(new RectangleF(d.X, fadeY - 1f, Math.Max(4f, d.Width), fadeH + 1f), A(seam, 0), seam, 90f))
                g.FillRectangle(fade, d.X, fadeY, d.Width, fadeH);

            // logotipo do jogo sobre a capa (Steam)
            if (game.Logo != null)
            {
                float maxW = cw, maxH = bannerH * 0.36f;
                float s = Math.Min(maxW / Math.Max(1, game.Logo.Width), maxH / Math.Max(1, game.Logo.Height));
                float lw = game.Logo.Width * s, lh = game.Logo.Height * s;
                if (lw > 20f * u && lh > 12f * u)
                {
                    var lr = new RectangleF(d.X + pad, d.Y + bannerH - 16f * u - lh, lw, lh);
                    g.DrawImage(game.Logo, lr);
                }
            }
            g.Restore(st);

            // ----- textos -----
            float x = d.X + pad;
            float y = d.Y + bannerH + 14f * u;

            var titleFont = F("Segoe UI", 26f * u, FontStyle.Bold);
            int lines = TextW(g, game.Title, titleFont) <= cw ? 1 : 2;
            float lineH = 33f * u;
            DrawText(g, game.Title, titleFont, TextMain, new RectangleF(x, y, cw, lines * lineH + 6f * u), StringAlignment.Near, StringAlignment.Near, false);
            y += lines * lineH + 6f * u;

            // selos
            float pillH = 26f * u;
            float px = DrawPill(g, string.IsNullOrEmpty(game.Badge) ? game.Source : game.Badge, x, y, pillH, sc, true);
            px += 8f * u;
            if (!string.IsNullOrEmpty(game.DriveLabel) && px + 60f * u < x + cw)
                px = DrawPill(g, game.DriveLabel, px, y, pillH, sc, false) + 8f * u;
            int plays = game.PlayCount;
            string playsTxt = plays > 0 ? (plays == 1 ? "Jogado 1 vez" : "Jogado " + plays + " vezes") : "Ainda não jogado";
            if (px + TextW(g, playsTxt, F("Segoe UI", 11.5f * u, FontStyle.Bold)) + 22f * u < x + cw)
                px = DrawPill(g, playsTxt, px, y, pillH, sc, false) + 8f * u;
            if (game.Favorite && px + 80f * u < x + cw)
                px = DrawPill(g, "Favorito", px, y, pillH, Color.FromArgb(255, 208, 96), true) + 8f * u;
            y += pillH + 16f * u;

            // descricao
            var descFont = F("Segoe UI", 14.5f * u, FontStyle.Regular);
            string desc = string.IsNullOrEmpty(game.Desc) ? DefaultDesc(game) : game.Desc;
            float dh = MeasureWrapped(g, desc, descFont, cw);
            DrawWrapped(g, desc, descFont, Color.FromArgb(198, 206, 232), x, y, cw);
            y += Math.Min(dh, 120f * u) + 14f * u;

            // linha divisoria
            using (var lp = new Pen(Color.FromArgb(22, 255, 255, 255), Math.Max(1f, 1f * u))) g.DrawLine(lp, x, y, x + cw, y);
            y += 14f * u;

            // onde esta
            DrawText(g, "ONDE ESTÁ", F("Segoe UI", 11f * u, FontStyle.Bold), TextMuted, new RectangleF(x, y, cw, 18f * u), StringAlignment.Near, StringAlignment.Near, true);
            y += 20f * u;
            var whereFont = F("Segoe UI", 12.5f * u, FontStyle.Regular);
            float wh = DrawWrapped(g, WhereText(game), whereFont, Color.FromArgb(180, 190, 224), x, y, cw);
            y += Math.Min(wh, 60f * u) + 10f * u;

            // ultima vez
            string stat = "Última vez: " + FormatLastPlayed(game.LastPlayed);
            DrawText(g, stat, F("Segoe UI", 12.5f * u, FontStyle.Regular), TextSub, new RectangleF(x, y, cw, 22f * u), StringAlignment.Near, StringAlignment.Near, true);

            // ----- botao JOGAR (fixo na base) -----
            float hintH = 18f * u;
            float hintY = d.Bottom - pad - hintH + 3f * u;
            float bh = 58f * u;
            var btn = new RectangleF(x, hintY - 7f * u - bh, cw, bh);
            if (btn.Y > y + 26f * u)
            {
                float pulse = 0.5f + 0.5f * (float)Math.Sin(time * 3.2f);
                FillRound(g, RectangleF.Inflate(btn, 5f * u, 5f * u), 20f * u, A(Accent1, (int)(24 + 22 * pulse)));
                using (var bp = Round(btn, 16f * u))
                using (var grad = new LinearGradientBrush(new RectangleF(btn.X - 2f, btn.Y, btn.Width + 4f, btn.Height), Accent1, Accent2, 0f))
                {
                    g.FillPath(grad, bp);
                    using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, 1.1f * u))) g.DrawPath(pen, bp);
                    DrawMirageFrame(g, btn, u, true);
                }
                var bf = F("Segoe UI", 20f * u, FontStyle.Bold);
                string label = "JOGAR";
                float lw = TextW(g, label, bf);
                float triW = 15f * u, gapT = 11f * u;
                float x0 = btn.X + (btn.Width - (triW + gapT + lw)) / 2f;
                float cy = btn.Y + btn.Height / 2f;
                var tri = new PointF[] { new PointF(x0, cy - 9.5f * u), new PointF(x0, cy + 9.5f * u), new PointF(x0 + triW, cy) };
                using (var tb = new SolidBrush(Color.FromArgb(255, 12, 16, 44))) g.FillPolygon(tb, tri);
                DrawText(g, label, bf, Color.FromArgb(255, 12, 16, 44), new RectangleF(x0 + triW + gapT, btn.Y, lw + 8f * u, btn.Height), StringAlignment.Near, StringAlignment.Center, true);
                DrawText(g, "A ou Enter para abrir  ·  X ou F para favoritar", F("Segoe UI", 12f * u, FontStyle.Regular), TextMuted,
                    new RectangleF(x, hintY, cw, hintH), StringAlignment.Center, StringAlignment.Center, true);
                playButtonRect = btn;
            }
        }
    }
}
