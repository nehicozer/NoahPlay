// ============================================================
//  NOAH PLAY - manual da primeira abertura e "Adicionar um jogo".
//  O manual usa a mesma camada da ajuda (showHelp): B fecha,
//  A ou a seta avanca.
// ============================================================
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        int manualPage = -1; // -1 = a camada aberta e a ajuda, nao o manual

        bool ManualOpen { get { return showHelp && manualPage >= 0; } }

        static readonly string[][] ManualPages = {
            new string[] { "Bem-vindo ao Noah Play",
                "O Noah Play junta os jogos instalados no seu PC em uma tela só, para jogar com controle, no monitor ou na TV.",
                "Ele não vende nem baixa jogos: você continua comprando e instalando nas lojas de sempre.",
                "No menu: Continuar abre o último jogo, Biblioteca mostra todos e Configurações muda som, aparência e tela." },
            new string[] { "Seus jogos",
                "O Noah procura sozinho o que veio da Steam, Xbox e Game Pass, Epic, GOG, Riot, EA, Ubisoft, Rockstar e Battle.net, além de pastas como Jogos e Games.",
                "Cada jogo abre pelo programa em que foi instalado. Se a loja pedir login, entre nela uma vez.",
                "Instalou um jogo agora? Aperte Y (ou R) na biblioteca para procurar de novo.",
                "Faltou algum? Configurações > Geral > Adicionar um jogo, e escolha o programa ou o atalho dele." },
            new string[] { "Controle e teclado",
                "Ligue o controle pelo cabo ou por Bluetooth antes ou depois de abrir o Noah.",
                "A abre o jogo, B volta, X marca favorito, LB e RB trocam de aba.",
                "Jogo só de mouse e teclado fica numa aba própria. Caiu no lado errado? Aperte Select (ou T).",
                "Durante o jogo, Start + Y (no teclado, Ctrl+Shift+Y) abre o menu rápido.",
                "Start (ou H) mostra todos os botões e teclas." },
            new string[] { "Jogar na TV (Noah Plus)",
                "1. Na TV, instale o app Moonlight. PC e TV na mesma rede.",
                "2. Para o Fire TV: ligue a Depuração ADB em Minha Fire TV > Opções do desenvolvedor.",
                "3. No Noah, aperte Y (ou F7). O Noah instala o que faltar no PC: clique em Sim quando o Windows perguntar. Na TV, marque \"Sempre permitir\" e OK.",
                "4. Na primeira vez, escolha este PC no Moonlight, digite o PIN no Sunshine (https://localhost:47990) e abra Noah Play.",
                "Teste 7 dias de graça em Configurações > Plus." },
            new string[] { "Pronto",
                "Este manual fica em Configurações > Geral > Como usar o Noah.",
                "Achou um problema ou tem uma ideia? Aperte F9 ou use Feedback no menu.",
                "Bom jogo!" }
        };

        // o Sunshine e quem manda o jogo para a TV; quem quiser instala pelo site oficial
        const string SunshineSite = "https://sunshine.lizardbyte.dev/";
        RectangleF manualSunshineRect;

        void OpenSunshineSite()
        {
            Sfx("confirmar");
            LeaveTop(); // o navegador precisa aparecer na frente
            try { System.Diagnostics.Process.Start(SunshineSite); }
            catch (Exception ex) { Log.Error("abrir o site do Sunshine", ex); Toast("Não consegui abrir o navegador. O site é sunshine.lizardbyte.dev"); }
            Invalidate();
        }

        void OpenManual()
        {
            manualPage = 0;
            showHelp = true;
            Invalidate();
        }

        void CloseManual()
        {
            manualPage = -1;
            showHelp = false;
            if (!config.ManualSeen) { config.ManualSeen = true; config.Save(); }
            Sfx("voltar");
            Invalidate();
        }

        bool ManualOnTvPage { get { return manualPage >= 0 && manualPage < ManualPages.Length && ManualPages[manualPage][0].StartsWith("Jogar na TV"); } }

        void ManualButton(Pad.Btn b)
        {
            if (b == Pad.Btn.Y && ManualOnTvPage) { CloseManual(); PrepareTv(); return; }
            if (b == Pad.Btn.X && ManualOnTvPage) { OpenSunshineSite(); return; }
            if (b == Pad.Btn.B || b == Pad.Btn.Back || b == Pad.Btn.Start) { CloseManual(); return; }
            if (b == Pad.Btn.A || b == Pad.Btn.Right || b == Pad.Btn.RB)
            {
                if (manualPage < ManualPages.Length - 1) { manualPage++; Sfx("categoria"); Invalidate(); }
                else if (b == Pad.Btn.A) CloseManual();
            }
            else if ((b == Pad.Btn.Left || b == Pad.Btn.LB) && manualPage > 0) { manualPage--; Sfx("categoria"); Invalidate(); }
        }

        KeyHint[] ManualHints()
        {
            bool last = manualPage == ManualPages.Length - 1;
            if (ManualOnTvPage)
                return new KeyHint[] { new KeyHint("X", "F", "Baixar o Sunshine"), new KeyHint("Y", "R", "Configurar a TV agora"), new KeyHint("A", "Enter", "Próximo"), new KeyHint("B", "Esc", "Fechar") };
            return new KeyHint[] { new KeyHint("A", "Enter", last ? "Começar" : "Próximo"), new KeyHint("LB RB", "Q E", "Página"), new KeyHint("B", "Esc", "Fechar") };
        }

        void DrawManual(Graphics g)
        {
            float u = Math.Min(U * 1.24f, Math.Min((W - 60f * U) / 1200f, (H - 150f * U) / 700f));
            using (var dim = new SolidBrush(Color.FromArgb(215, 5, 6, 18))) g.FillRectangle(dim, 0, 0, W, H);
            var p = new RectangleF((W - 1200f * u) / 2f, (H - 700f * u) / 2f, 1200f * u, 700f * u);
            DrawPanelBox(g, p, 28f * u, Accent1);

            string[] page = ManualPages[manualPage];
            float x = p.X + 70f * u, width = p.Width - 140f * u, y = p.Y + 50f * u;
            DrawText(g, page[0], F("Segoe UI", 34f * u, FontStyle.Bold), TextMain,
                new RectangleF(x, y, width, 56f * u), StringAlignment.Near, StringAlignment.Center, true);
            y += 90f * u;

            Font body = F("Segoe UI", 20f * u, FontStyle.Regular);
            using (var brush = new SolidBrush(TextMain))
                for (int i = 1; i < page.Length; i++)
                {
                    var area = new RectangleF(x, y, width, p.Bottom - 80f * u - y);
                    g.DrawString(page[i], body, brush, area);
                    y += g.MeasureString(page[i], body, (int)width).Height + 26f * u;
                }

            manualSunshineRect = RectangleF.Empty;
            if (ManualOnTvPage)
            {
                // botao para clicar (ou X / F): abre o site oficial na hora
                string label = "Baixar o Sunshine no site oficial";
                Font bold = F("Segoe UI", 20f * u, FontStyle.Bold);
                float bw = g.MeasureString(label, bold).Width + 60f * u, bh = 52f * u;
                manualSunshineRect = new RectangleF(x, p.Bottom - 130f * u, bw, bh);
                DrawPanelBox(g, manualSunshineRect, 14f * u, Accent1);
                DrawText(g, label, bold, Accent1, manualSunshineRect, StringAlignment.Center, StringAlignment.Center, true);
                var side = new RectangleF(manualSunshineRect.Right + 24f * u, manualSunshineRect.Y, p.Right - manualSunshineRect.Right - 70f * u, bh);
                DrawText(g, "Baixe para Windows, instale e volte aqui.", F("Segoe UI", 17f * u, FontStyle.Regular), TextMain, side, StringAlignment.Near, StringAlignment.Center, true);
            }

            float dot = 12f * u, gap = 14f * u;
            float dx = p.X + (p.Width - ManualPages.Length * dot - (ManualPages.Length - 1) * gap) / 2f;
            for (int i = 0; i < ManualPages.Length; i++)
                using (var b = new SolidBrush(i == manualPage ? Accent1 : Color.FromArgb(60, 255, 255, 255)))
                    g.FillEllipse(b, dx + i * (dot + gap), p.Bottom - 50f * u, dot, dot);
        }

        // ================= adicionar um jogo a mao =================

        void AddGame()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Escolha o jogo (programa ou atalho)";
                dialog.Filter = "Jogos e atalhos|*.exe;*.lnk;*.url";
                dialog.DereferenceLinks = false; // o atalho vale como esta, com os parametros dele
                pickingFile = true;
                try { if (dialog.ShowDialog(this) != DialogResult.OK) return; }
                finally { pickingFile = false; }
                try
                {
                    string source = dialog.FileName, name = Path.GetFileNameWithoutExtension(source);
                    string ext = Path.GetExtension(source).ToLowerInvariant();
                    Directory.CreateDirectory(config.CustomDir);
                    if (ext == ".exe") CreateShortcut(Path.Combine(config.CustomDir, name + ".lnk"), source);
                    else if (ext == ".lnk" || ext == ".url") File.Copy(source, Path.Combine(config.CustomDir, name + ext), true);
                    else { Toast("Escolha um programa (.exe) ou um atalho."); return; }
                    Toast(name + " adicionado.");
                    RefreshLibrary();
                }
                catch (Exception ex)
                {
                    Log.Error("adicionar jogo", ex);
                    Toast("Não consegui adicionar o jogo. Veja o log.txt.");
                }
            }
        }

        static void CreateShortcut(string link, string target)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object s = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
            s.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, s, new object[] { target });
            s.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, s, new object[] { Path.GetDirectoryName(target) });
            s.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }
    }
}
