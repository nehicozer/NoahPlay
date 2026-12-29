// ============================================================
//  NOAH PLAY - tira a moldura do jogo que abriu em janela do tamanho da tela
// ============================================================
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowStyle(IntPtr hWnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowStyle(IntPtr hWnd, int index, int value);

        const int GwlStyle = -16, GwlExStyle = -20;
        const int WsCaption = 0x00C00000, WsFrame = 0x00CF0000; // titulo, borda de redimensionar, menu e botoes
        const int WsExEdges = 0x00020301; // filetes em volta da imagem
        const int FrameTries = 3; // se o jogo devolve a moldura, nao fica brigando com ele

        // CS2 e os jogos da Riot ficam exatamente como a pessoa configurou.
        static bool KeepsOwnWindow(Game g)
        {
            return g == null || g.LaunchMode == 2 || g.Source == "Riot"
                || (g.Url ?? "").TrimEnd('/').EndsWith("/730", StringComparison.Ordinal)
                || (";" + (g.Watch ?? "") + ";").IndexOf(";cs2;", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static readonly string[] AntiCheatMarks = { "anticheat", "battleye", "xigncode", "gameguard", "start_protected" };

        // Jogo com antitrapaca: o Noah nao mexe na janela, para nunca levantar suspeita.
        static bool HasAntiCheat(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            try
            {
                if (AnyAntiCheatMark(dir)) return true;
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    try { if (AnyAntiCheatMark(sub)) return true; } catch { } // pasta sem permissao
                }
                return false;
            }
            catch { return true; } // na duvida, nao mexe
        }

        static bool AnyAntiCheatMark(string dir)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(dir))
            {
                string name = Path.GetFileName(path);
                foreach (string mark in AntiCheatMarks)
                    if (name.IndexOf(mark, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        // Jogo em modo janela com a imagem do tamanho da tela: a moldura empurra a imagem
        // para fora do monitor. So esse caso muda; janela menor foi escolha da pessoa.
        static bool HasFullSizeFrame(IntPtr h, out Rectangle screen)
        {
            screen = Rectangle.Empty;
            if (h == IntPtr.Zero || !IsWindow(h) || !IsWindowVisible(h) || IsIconic(h)) return false;
            if ((GetWindowStyle(h, GwlStyle) & WsCaption) != WsCaption) return false;
            RECT c;
            if (!GetClientRect(h, out c)) return false;
            screen = Screen.FromHandle(h).Bounds;
            return c.Right - c.Left >= screen.Width && c.Bottom - c.Top >= screen.Height;
        }

        static bool RemoveFullSizeFrame(IntPtr h)
        {
            Rectangle screen;
            if (!HasFullSizeFrame(h, out screen) || !WindowResponds(h)) return false;
            SetWindowStyle(h, GwlStyle, GetWindowStyle(h, GwlStyle) & ~WsFrame);
            SetWindowStyle(h, GwlExStyle, GetWindowStyle(h, GwlExStyle) & ~WsExEdges);
            // sem mudar a ordem nem o foco, refazendo a moldura, sem esperar o jogo
            return SetWindowPos(h, IntPtr.Zero, screen.X, screen.Y, screen.Width, screen.Height, 0x0004 | 0x0010 | 0x0020 | 0x0200 | 0x4000);
        }

        void FitGameWindow(Game g, LaunchSession s, ref int tries)
        {
            if (tries >= FrameTries || KeepsOwnWindow(g)) return;
            foreach (WinInfo w in TopLevelWindows())
            {
                if (!w.Visible || w.Iconic || !IsSessionGameAlive(g, s, w.Pid)) continue;
                Rectangle screen;
                if (!HasFullSizeFrame(w.Hwnd, out screen)) continue;
                if (HasAntiCheat(g.Dir)) { tries = FrameTries; return; }
                if (!RemoveFullSizeFrame(w.Hwnd)) continue;
                tries++;
                if (s.Diag != null) s.Diag.LogLine("janela do tamanho da tela com moldura: moldura retirada (" + tries + ")");
                return;
            }
        }
    }
}
