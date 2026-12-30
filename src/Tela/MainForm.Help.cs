// ============================================================
//  NOAH PLAY - desenho: tela de ajuda (controles, TV e Riot)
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
        float HelpSection(Graphics g, float x, float y, string title, float u)
        {
            using (var b = new SolidBrush(Accent1)) g.FillRectangle(b, x, y + 2f * u, 4f * u, 15f * u);
            DrawText(g, title, F("Segoe UI", 12.5f * u, FontStyle.Bold), Color.FromArgb(235, 228, 246, 255),
                new RectangleF(x + 12f * u, y, 400f * u, 20f * u), StringAlignment.Near, StringAlignment.Near, true);
            return y + 30f * u;
        }

        void DrawHelp(Graphics g)
        {
            if (ManualOpen) { DrawManual(g); return; }
            float u = Math.Min(U * 1.24f, Math.Min((W - 60f * U) / 1200f, (H - 150f * U) / 700f)); // grande o bastante para ler do sofa
            using (var dim = new SolidBrush(Color.FromArgb(172, 5, 6, 18))) g.FillRectangle(dim, 0, 0, W, H);
            float pw = 1200f * u;
            float ph = 700f * u;
            var p = new RectangleF((W - pw) / 2f, (H - ph) / 2f, pw, ph);
            DrawPanelBox(g, p, 28f * u, Accent1);

            float pad = 36f * u;

            // ---- cabecalho do painel ----
            float scx = p.X + pad + 13f * u, scy = p.Y + 43f * u;
            using (var sp = SparkPath(scx, scy, 13f * u, 3.6f * u))
            using (var b = new SolidBrush(Accent1)) g.FillPath(b, sp);

            // chip de fechar (canto direito)
            var closeFont = F("Segoe UI", 11.5f * u, FontStyle.Bold);
            string closeTxt = "Start / H ou Esc  para fechar";
            float closeW = TextW(g, closeTxt, closeFont) + 28f * u, closeH = 30f * u;
            var closeR = new RectangleF(p.Right - pad - closeW, p.Y + 30f * u, closeW, closeH);
            FillRound(g, closeR, closeH / 2f, Color.FromArgb(18, 255, 255, 255));
            StrokeRound(g, closeR, closeH / 2f, Color.FromArgb(56, 255, 255, 255), Math.Max(1f, 1.1f * u));
            DrawText(g, closeTxt, closeFont, Color.FromArgb(214, 206, 216, 242), closeR, StringAlignment.Center, StringAlignment.Center, true);

            float titleX = p.X + pad + 36f * u;
            DrawText(g, "Ajuda do Noah Play", F("Segoe UI", 28f * u, FontStyle.Bold), TextMain,
                new RectangleF(titleX, p.Y + 24f * u, closeR.X - 16f * u - titleX, 38f * u), StringAlignment.Near, StringAlignment.Center, true);
            DrawText(g, "Controle, TV pelo Moonlight e Riot Games", F("Segoe UI", 13f * u, FontStyle.Regular), TextSub,
                new RectangleF(titleX, p.Y + 62f * u, closeR.X - 16f * u - titleX, 22f * u), StringAlignment.Near, StringAlignment.Center, true);

            using (var lp = new Pen(Color.FromArgb(26, 255, 255, 255), Math.Max(1f, 1f * u)))
                g.DrawLine(lp, p.X + pad, p.Y + 96f * u, p.Right - pad, p.Y + 96f * u);

            // ---- colunas ----
            float top = p.Y + 112f * u;
            float colGap = 34f * u;
            float colW = (pw - pad * 2f - colGap) / 2f;
            float c1 = p.X + pad, c2 = c1 + colW + colGap;
            float footerY = p.Bottom - 36f * u;

            // ================= COLUNA ESQUERDA: CONTROLE E TECLADO =================
            float y = HelpSection(g, c1, top, "CONTROLE E TECLADO", u);
            string[][] rows = new string[][] {
                new string[] { "A / Enter", "Abrir o jogo selecionado" },
                new string[] { "B / Esc", "Voltar para o menu inicial" },
                new string[] { "X / F", "Marcar ou desmarcar favorito" },
                new string[] { "Select / T", "Passar o jogo para mouse e teclado, ou de volta" },
                new string[] { "Y / R", "Procurar jogos de novo (atualizar)" },
                new string[] { "Setas / D-pad", "Andar pelos jogos" },
                new string[] { "LB / RB / Q E", "Trocar de categoria" },
                new string[] { "Start / H", "Abrir ou fechar esta ajuda" },
                new string[] { "Start + Y / Ctrl+Shift+Y", "Menu rápido durante o jogo" },
                new string[] { "M", Sounds.Enabled ? "Sons: ligados" : "Sons: desligados" },
                new string[] { "+ / - ", "Volume dos sons: " + Sounds.Volume + "%" },
                new string[] { "F3 / Y na ajuda", "Escolher skin" },
                new string[] { "F4 / X na ajuda", "Escolher tela" },
                new string[] { "F6", "Escolher capa local do jogo" },
                new string[] { "F7", "Preparar o PC para jogar na TV" },
                new string[] { "F9 / RB na ajuda", "Dar sua opinião sobre o Noah" },
                new string[] { "J (na ajuda)", config.SkipLauncher ? "Clique em JOGAR no iniciador: ligado" : "Clique em JOGAR no iniciador: desligado" }
            };
            var keyFont = F("Segoe UI", 11.5f * u, FontStyle.Bold);
            var labFont = F("Segoe UI", 13f * u, FontStyle.Regular);
            float keyColW = 0f;
            foreach (var row in rows) keyColW = Math.Max(keyColW, TextW(g, row[0], keyFont) + 22f * u);
            float rowH = 24f * u, rowStep = 26f * u;
            foreach (var row in rows)
            {
                var kr = new RectangleF(c1, y, keyColW, rowH);
                FillRound(g, kr, 9f * u, A(Accent1, 26));
                StrokeRound(g, kr, 9f * u, A(Accent1, 92), Math.Max(1f, 1.1f * u));
                DrawText(g, row[0], keyFont, Color.FromArgb(240, 240, 250, 255), kr, StringAlignment.Center, StringAlignment.Center, true);
                DrawText(g, row[1], labFont, Color.FromArgb(218, 206, 216, 242),
                    new RectangleF(c1 + keyColW + 12f * u, y, colW - keyColW - 12f * u, rowH), StringAlignment.Near, StringAlignment.Center, true);
                y += rowStep;
            }
            y += 4f * u;

            var noteFont = F("Segoe UI", 12.5f * u, FontStyle.Regular);
            string note1 = "Mouse: clique para selecionar, clique duas vezes (ou no botão JOGAR) para abrir, botão direito marca favorito e a roda do mouse rola a lista.";
            y += DrawWrapped(g, note1, noteFont, TextSub, c1, y, colW) + 8f * u;
            string note2 = "Pode usar controle com fio ou sem fio (Xbox ou PC). Ele é reconhecido na hora — o teclado continua funcionando junto.";
            DrawWrapped(g, note2, noteFont, TextMuted, c1, y, colW);

            // ================= COLUNA DIREITA: TV PELO MOONLIGHT =================
            float y2 = HelpSection(g, c2, top, "JOGAR NA TV COM MOONLIGHT", u);

            // status do Sunshine
            Color stCol = sunshineOn ? Good : Warn;
            using (var b = new SolidBrush(stCol)) g.FillEllipse(b, c2, y2 + 6f * u, 9f * u, 9f * u);
            string stTxt = sunshineOn ? "Sunshine ligado neste PC — pronto para o Moonlight." : "Sunshine desligado — aperte F7 para preparar este PC.";
            DrawText(g, stTxt, F("Segoe UI", 13.5f * u, FontStyle.Bold), Mix(stCol, Color.White, 0.35f),
                new RectangleF(c2 + 16f * u, y2, colW - 16f * u, 22f * u), StringAlignment.Near, StringAlignment.Center, true);
            y2 += 26f * u;

            List<string> ips = LocalIPs();
            string ipTxt = ips.Count > 0
                ? "IP deste PC na rede local: " + string.Join(" ou ", ips.ToArray())
                : "Sem rede local detectada. Conecte o PC e a TV na mesma rede Wi-Fi ou cabo.";
            y2 += DrawWrapped(g, ipTxt, noteFont, TextSub, c2, y2, colW) + 8f * u;

            // passos
            string[] steps = new string[] {
                "Só na primeira vez: ligue a Depuração ADB no Fire TV, aperte F7 neste PC e escolha Sim.",
                "Depois disso, abra o Noah Play na tela inicial do Fire TV, ou só ligue o controle nele.",
                "Se o Moonlight pedir um PIN, digite o código que aparecer no Sunshine deste PC.",
                "Na primeira vez, escolha Noah Play no Moonlight. Daí em diante ele abre direto."
            };
            var stepFont = F("Segoe UI", 13f * u, FontStyle.Regular);
            var numFont = F("Segoe UI", 11f * u, FontStyle.Bold);
            float numD = 22f * u;
            for (int i = 0; i < steps.Length; i++)
            {
                var nr = new RectangleF(c2, y2, numD, numD);
                using (var np = Round(nr, numD / 2f))
                {
                    using (var b = new SolidBrush(A(Accent2, 62))) g.FillPath(b, np);
                    using (var pen = new Pen(A(Accent2, 170), Math.Max(1f, 1.1f * u))) g.DrawPath(pen, np);
                }
                DrawText(g, (i + 1).ToString(), numFont, Color.FromArgb(248, 236, 238, 255), nr, StringAlignment.Center, StringAlignment.Center, true);
                float th = DrawWrapped(g, steps[i], stepFont, Color.FromArgb(216, 206, 216, 242), c2 + 32f * u, y2 + 1f * u, colW - 32f * u);
                y2 += Math.Max(th, numD) + 9f * u;
            }

            // caixa de dica
            string tip = "Dica: não precisa deixar o Noah Play aberto antes. Ao sair dele, a transmissão encerra junto.";
            float tipH = MeasureWrapped(g, tip, noteFont, colW - 24f * u) + 20f * u;
            var tipR = new RectangleF(c2, y2, colW, tipH);
            FillRound(g, tipR, 12f * u, A(Accent1, 15));
            StrokeRound(g, tipR, 12f * u, A(Accent1, 55), Math.Max(1f, 1f * u));
            DrawWrapped(g, tip, noteFont, Color.FromArgb(206, 214, 240), c2 + 12f * u, y2 + 10f * u, colW - 24f * u);
            y2 += tipH + 16f * u;

            // Riot Games
            if (y2 + 96f * u < footerY)
            {
                y2 = HelpSection(g, c2, y2, "RIOT GAMES", u);
                bool riotOk = !string.IsNullOrEmpty(Scanner.RiotClientExe);
                Color rCol = riotOk ? Good : Warn;
                using (var b = new SolidBrush(rCol)) g.FillEllipse(b, c2, y2 + 6f * u, 9f * u, 9f * u);
                DrawText(g, riotOk ? "Riot Client encontrado neste PC." : "Riot Client não encontrado neste PC.", F("Segoe UI", 13.5f * u, FontStyle.Bold), Mix(rCol, Color.White, 0.35f),
                    new RectangleF(c2 + 16f * u, y2, colW - 16f * u, 22f * u), StringAlignment.Near, StringAlignment.Center, true);
                y2 += 25f * u;
                string riotTxt = "League of Legends, Teamfight Tactics, VALORANT e Legends of Runeterra aparecem no Noah e abrem pelo Riot Client já instalado.";
                DrawWrapped(g, riotTxt, noteFont, TextSub, c2, y2, colW);
            }

            // ---- rodape ----
            using (var lp = new Pen(Color.FromArgb(20, 255, 255, 255), Math.Max(1f, 1f * u)))
                g.DrawLine(lp, p.X + pad, footerY - 6f * u, p.Right - pad, footerY - 6f * u);
            var footParts = new List<string>();
            footParts.Add(allGames.Count + (allGames.Count == 1 ? " jogo encontrado" : " jogos encontrados"));
            foreach (var dm in Scanner.DriveList) footParts.Add(dm.ChipText());
            footParts.Add(Updater.VersionText + " (F8 / LB: procurar atualização)");
            footParts.Add("Configurações em %APPDATA%\\NoahPlay");
            string foot = string.Join("  ·  ", footParts.ToArray());
            DrawFooterText(g, foot, FooterFont(14.5f * u), FooterColor,
                new RectangleF(p.X + pad, footerY, pw - pad * 2f, 24f * u), StringAlignment.Center);
        }
    }
}
