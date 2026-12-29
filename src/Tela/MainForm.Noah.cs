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
        Form settingsDialog;
        ListBox settingsList;

        DialogResult ShowSettings(Form dialog, ListBox list)
        {
            settingsDialog = dialog; settingsList = list;
            try { return dialog.ShowDialog(this); }
            finally { settingsDialog = null; settingsList = null; }
        }

        void NavigateSettings(Pad.Btn button)
        {
            if (settingsDialog == null || settingsList == null) return;
            if (button == Pad.Btn.Up || button == Pad.Btn.Down)
            {
                int step = button == Pad.Btn.Up ? -1 : 1;
                settingsList.SelectedIndex = Math.Max(0, Math.Min(settingsList.Items.Count - 1, settingsList.SelectedIndex + step));
            }
            else if (button == Pad.Btn.A) settingsDialog.DialogResult = DialogResult.OK;
            else if (button == Pad.Btn.B || button == Pad.Btn.Back) settingsDialog.DialogResult = DialogResult.Cancel;
        }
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

        void ChooseSkin()
        {
            using (var dialog = new Form())
            using (var list = new ListBox())
            using (var apply = new Button())
            using (var cancel = new Button())
            {
                dialog.Text = "Aparência do Noah";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ClientSize = new Size(360, 310);
                dialog.BackColor = Color.FromArgb(18, 25, 41);
                dialog.ForeColor = Color.White;
                list.SetBounds(16, 16, 328, 235);
                list.Font = new Font("Segoe UI", 11f);
                list.BackColor = Color.FromArgb(29, 38, 57);
                list.ForeColor = Color.White;
                list.Items.Add("Aleatória a cada abertura");
                foreach (string name in SkinNames) list.Items.Add(name);
                list.SelectedIndex = skinMode;
                apply.Text = "Aplicar"; apply.SetBounds(156, 266, 90, 30);
                apply.DialogResult = DialogResult.OK;
                cancel.Text = "Cancelar"; cancel.SetBounds(254, 266, 90, 30);
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.AddRange(new Control[] { list, apply, cancel });
                dialog.AcceptButton = apply; dialog.CancelButton = cancel;
                if (ShowSettings(dialog, list) != DialogResult.OK || list.SelectedIndex < 0) return;
                skinMode = list.SelectedIndex;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(SkinPreferencePath));
                    File.WriteAllText(SkinPreferencePath, skinMode == 0 ? "random" : SkinKeys[skinMode - 1]);
                }
                catch (Exception ex) { Log.Error("salvar preferencia de skin", ex); }
                ApplySkin(skinMode == 0 ? RandomSkin() : skinMode - 1);
                ClearBackdropCaches();
                Invalidate();
            }
        }

        void ChooseCover()
        {
            Game game = Current;
            if (game == null) return;
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Escolher capa para " + game.Title;
                dialog.Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp|Todos os arquivos|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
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

        void ChooseDisplay()
        {
            Screen[] screens = Screen.AllScreens;
            using (var dialog = new Form())
            using (var list = new ListBox())
            using (var button = new Button())
            {
                dialog.Text = "Tela do Noah";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MinimizeBox = false; dialog.MaximizeBox = false;
                dialog.ClientSize = new Size(390, 210);
                list.SetBounds(14, 14, 362, 145);
                int selectedScreen = 0;
                for (int i = 0; i < screens.Length; i++)
                {
                    Screen s = screens[i];
                    list.Items.Add("Tela " + (i+1) + "  ·  " + s.Bounds.Width + " × " + s.Bounds.Height +
                        (s.Primary ? "  ·  Principal" : ""));
                    if (s.DeviceName == Screen.FromControl(this).DeviceName) selectedScreen = i;
                }
                list.SelectedIndex = selectedScreen;
                button.Text = "Usar esta tela"; button.SetBounds(242, 170, 134, 28);
                button.DialogResult = DialogResult.OK;
                dialog.Controls.Add(list); dialog.Controls.Add(button); dialog.AcceptButton = button;
                if (ShowSettings(dialog, list) != DialogResult.OK || list.SelectedIndex < 0) return;
                Screen target = screens[list.SelectedIndex];
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(DisplayPreferencePath));
                    File.WriteAllText(DisplayPreferencePath, target.DeviceName);
                }
                catch (Exception ex) { Log.Error("salvar preferencia de tela", ex); }
                WindowState = FormWindowState.Normal;
                Bounds = target.Bounds;
                WindowState = FormWindowState.Maximized;
                ClearBackdropCaches(); ClearFonts(); Invalidate();
            }
        }

        protected override void WndProc(ref Message m)
        {
            int message = m.Msg;
            base.WndProc(ref m);
            if ((message == 0x007E || message == 0x02E0) && IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || !IsHandleCreated) return;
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
