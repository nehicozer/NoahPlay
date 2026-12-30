using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        int skinMode;
        string SkinPreferencePath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "skin.txt"); }
        }

        static int RandomSkin()
        {
            return new Random(Guid.NewGuid().GetHashCode()).Next(SkinNames.Length);
        }

        void LoadSkin()
        {
            skinMode = 0;
            try
            {
                if (File.Exists(SkinPreferencePath))
                {
                    string saved = File.ReadAllText(SkinPreferencePath).Trim().ToLowerInvariant();
                    int index = Array.IndexOf(SkinKeys, saved);
                    if (index >= 0) skinMode = index + 1;
                    else
                    {
                        // Preferencias numericas das versoes anteriores.
                        int legacy;
                        if (int.TryParse(saved, out legacy))
                        {
                            if (legacy == 7) skinMode = 1;
                            else if (legacy == 9) skinMode = 2;
                            else if (legacy == 6) skinMode = 3;
                            else if (legacy == 3) skinMode = 4;
                        }
                    }
                }
            }
            catch { }
            if (!Licenca.Plus) skinMode = 1; // gratis: so a Noah Verde; a escolha continua guardada
            ApplySkin(skinMode == 0 ? RandomSkin() : skinMode - 1);
        }

        void ApplySkin(int index)
        {
            Look = Skins[index];
            Accent1 = Look.Primary;
            Accent2 = Accent3 = Look.Secondary;
            CardTop = Look.PanelTop; CardBot = Look.PanelBottom;
            showTarget = null; showTo = null;
        }

        void ChooseCover()
        {
            Game game = Current;
            if (game == null) return;
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Escolher capa para " + game.Title;
                dialog.Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp|Todos os arquivos|*.*";
                pickingFile = true;
                try { if (dialog.ShowDialog(this) != DialogResult.OK) return; }
                finally { pickingFile = false; }
                try
                {
                    string path = WebArt.SetCustomCover(game, dialog.FileName);
                    Bitmap cover = Scanner.LoadScaled(path, 1280);
                    if (cover == null) throw new IOException("Não foi possível abrir a imagem.");
                    game.BannerPath = path; game.Banner = cover;
                    game.Logo = null; game.LogoPath = "";
                    sceneArtEpoch++; ClearBackdropCaches(); Invalidate();
                    Toast("Capa atualizada.");
                }
                catch (Exception ex) { Toast("Não foi possível usar a capa: " + ex.Message); }
            }
        }

        string DisplayPreferencePath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "display.txt"); }
        }

        Screen PreferredScreen()
        {
            Screen tv = Tv.OpenedFromTv ? TvScreen.Find() : null;
            if (tv != null) return tv;
            try
            {
                if (File.Exists(DisplayPreferencePath))
                {
                    string name = File.ReadAllText(DisplayPreferencePath).Trim();
                    foreach (Screen screen in Screen.AllScreens)
                        if (screen.DeviceName == name) return screen;
                }
            }
            catch { }
            return Screen.PrimaryScreen;
        }

        protected override void WndProc(ref Message m)
        {
            int message = m.Msg;
            if (quietMove && message == 0x0046 /* WM_WINDOWPOSCHANGING */)
            {
                int flags = IntPtr.Size * 2 + 16; // campo flags da WINDOWPOS: depois de 2 janelas e 4 numeros
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, flags, System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, flags) | 0x0010 /* SWP_NOACTIVATE */);
            }
            if (message == 0x0112 /* WM_SYSCOMMAND */ && ((long)m.WParam & 0xFFF0) == 0xF060 /* SC_CLOSE */) closeCommand = true;
            base.WndProc(ref m);
            if (message == 0x0312 /* WM_HOTKEY */ && (int)m.WParam == AssistHotKey && launching != null)
            {
                UsedKeyboard(true);
                HandleButton(Pad.Btn.Assistant);
                if (assist != null) ForceForegroundWindow(assist.Handle); // quem apertou esta no teclado
                Invalidate();
            }
            if ((message == 0x007E || message == 0x02E0) && IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || !IsHandleCreated) return;
                        TvScreenChanged();
                        if (WindowState == FormWindowState.Minimized) return;
                        Rectangle bounds = Screen.FromHandle(Handle).Bounds;
                        if (Bounds != bounds) Bounds = bounds;
                        ClearBackdropCaches(); ClearFonts(); Invalidate();
                    });
                }
                catch { }
            }
        }
    }
}
