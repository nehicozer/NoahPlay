// ============================================================
// NOAH PLAY - ponto de entrada
// Uso normal: NoahPlay.exe
// Diagnostico: NoahPlay.exe --scan relatorio.txt
// ============================================================
using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace NoahPlay
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            MigrateProfile();
            if (args != null && args.Length > 0 && args[0] == "--scan")
            {
                string outPath = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "noah-scan.txt");
                try { WriteScanReport(outPath); }
                catch (Exception ex)
                {
                    try { File.WriteAllText(outPath + ".erro.txt", ex.ToString()); } catch { }
                }
                return;
            }

            try
            {
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs ue)
                {
                    try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "noah-erro.txt"), DateTime.Now.ToString("s") + " " + ue.ExceptionObject + "\r\n"); } catch { }
                };
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                MainForm form = new MainForm();
                // A barra de tarefas do Windows usa o Icon da janela principal.
                // O executavel recebe noah.ico pelo parametro /win32icon em compilar.bat.
                try
                {
                    using (Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                    {
                        if (exeIcon != null) form.Icon = (Icon)exeIcon.Clone();
                    }
                }
                catch (Exception) { /* Mantem o icone padrao se nao houver recurso. */ }
                form.ShowIcon = true;
                Application.Run(form);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "noah-erro.txt"), ex.ToString()); } catch { }
                MessageBox.Show("Ocorreu um erro ao abrir o Noah Play:\n\n" + ex.Message, "Noah Play", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static void MigrateProfile()
        {
            try
            {
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string old = Path.Combine(app, "WuchangPlay-Editavel");
                string current = Path.Combine(app, "NoahPlay");
                if (!Directory.Exists(old) || Directory.Exists(current)) return;
                Directory.CreateDirectory(current);
                foreach (string dir in Directory.GetDirectories(old, "*", SearchOption.AllDirectories))
                    Directory.CreateDirectory(Path.Combine(current, dir.Substring(old.Length).TrimStart(Path.DirectorySeparatorChar)));
                foreach (string file in Directory.GetFiles(old, "*", SearchOption.AllDirectories))
                {
                    string dest = Path.Combine(current, file.Substring(old.Length).TrimStart(Path.DirectorySeparatorChar));
                    if (!File.Exists(dest)) File.Copy(file, dest);
                }
            }
            catch { }
        }

        static string Flag(bool b) { return b ? "sim" : "nao"; }

        static void WriteScanReport(string outPath)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var games = Scanner.Scan();
            sw.Stop();
            var sb = new StringBuilder();
            sb.AppendLine("Noah Play - relatorio de varredura");
            sb.AppendLine("Tempo: " + sw.ElapsedMilliseconds + " ms");
            sb.AppendLine("Jogos: " + games.Count);
            sb.AppendLine("Riot: " + Scanner.RiotClientExe + " | base: " + Scanner.RiotBase);
            sb.AppendLine("Discos:");
            foreach (var dm in Scanner.DriveList)
                sb.AppendLine("  " + dm.Letter + " | " + dm.Label + " | " + dm.ChipText() + " | total " + dm.TotalGB.ToString("0.0") + " GB | livre " + dm.FreeGB.ToString("0.0") + " GB | detectado=" + Flag(dm.Known));
            sb.AppendLine();
            foreach (var g in games)
            {
                Scanner.LoadArt(g);
                sb.AppendLine("[" + g.Source + "] " + g.Title + "  (" + g.Id + ")");
                sb.AppendLine("   modo=" + g.LaunchMode + "  disco=" + g.DriveLabel + "  fav=" + Flag(g.Favorite));
                sb.AppendLine("   exe=" + g.Exe);
                sb.AppendLine("   url=" + g.Url);
                sb.AppendLine("   watch=" + g.Watch);
                sb.AppendLine("   capa=" + (g.Banner != null ? "OK " + g.Banner.Width + "x" + g.Banner.Height : "nao") + "  caminho=" + g.BannerPath);
                sb.AppendLine("   logo=" + (g.Logo != null ? "OK " + g.Logo.Width + "x" + g.Logo.Height : "nao") + "  caminho=" + g.LogoPath);
                sb.AppendLine("   icone=" + (g.Icon != null ? "OK " + g.Icon.Width + "x" + g.Icon.Height : "nao") + "  exe=" + g.IconExe + "  png=" + g.IconPng);
            }
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
