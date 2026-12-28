// ============================================================
//  NOAH PLAY - uso na TV (Sunshine no PC + Moonlight na TV)
//  F7 prepara tudo uma unica vez: Sunshine liga com o Windows e
//  "Noah Play" aparece na lista do Moonlight.
//
//  O Sunshine chama sempre %APPDATA%\NoahPlay\NoahTV.exe, uma copia
//  que o Noah renova a cada abertura e que sabe a pasta atual dele.
//  Assim, trocar o Noah de pasta nao quebra o atalho da TV.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NoahPlay
{
    public static class Tv
    {
        public const int Ok = 0, NotInstalled = 2, Failed = 3, Cancelled = 4;
        const string AppName = "Noah Play";
        const string OpenName = @"Local\NoahPlay.Aberto", ShowName = @"Local\NoahPlay.Mostrar";

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay"); } }
        static string Stub { get { return Path.Combine(Folder, "NoahTV.exe"); } }
        static string Pointer { get { return Path.Combine(Folder, "pasta.txt"); } }
        static string CoverFile { get { return Path.Combine(Folder, "tv-capa.png"); } }
        static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        // ================= uma janela so =================

        static Mutex open;
        static EventWaitHandle show;

        // Devolve false se o Noah ja esta aberto (e pede para ele vir para a frente).
        public static bool ClaimSingleInstance()
        {
            bool created;
            open = new Mutex(false, OpenName, out created);
            // atualizacao: a versao anterior ainda esta aberta e fecha logo depois desta aparecer
            if (created || Updater.Restarted) return true;
            open.Close();
            open = null;
            ShowRunning();
            return false;
        }

        static bool IsOpen()
        {
            try { Mutex.OpenExisting(OpenName).Close(); return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
        }

        static void ShowRunning()
        {
            try
            {
                AllowSetForegroundWindow(-1);
                using (var e = EventWaitHandle.OpenExisting(ShowName)) e.Set();
            }
            catch { }
        }

        // chamado pela janela principal: executa a acao quando outro Noah pedir para mostrar
        public static void OnShowRequest(Action action)
        {
            try
            {
                show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
                ThreadPool.RegisterWaitForSingleObject(show, delegate { action(); }, null, -1, false);
            }
            catch (Exception ex) { Log.Error("pedido de mostrar a janela", ex); }
        }

        // ================= aberto pela TV =================

        // Abre o Noah (ou mostra o que ja esta aberto) e so termina quando ele fechar:
        // e isso que faz a transmissao encerrar junto.
        public static void RunFromTv()
        {
            if (IsOpen()) ShowRunning();
            else
            {
                string target = "";
                try { target = File.ReadAllText(Pointer, Encoding.UTF8).Trim(); } catch { }
                if (!File.Exists(target)) return;
                var psi = new ProcessStartInfo(target);
                psi.WorkingDirectory = Path.GetDirectoryName(target);
                psi.UseShellExecute = false;
                Process.Start(psi);
                for (int i = 0; i < 60 && !IsOpen(); i++) Thread.Sleep(500);
            }
            while (IsOpen()) Thread.Sleep(500);
        }

        // renova a copia usada pela TV e a pasta atual
        public static void RefreshStub()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Pointer, Self, new UTF8Encoding(false));
                var a = new FileInfo(Self);
                var b = new FileInfo(Stub);
                if (!b.Exists || a.Length != b.Length || a.LastWriteTimeUtc != b.LastWriteTimeUtc) File.Copy(Self, Stub, true);
            }
            catch (Exception ex) { Log.Error("copia para a TV", ex); } // em uso pela TV: renova na proxima abertura
        }

        // ================= preparar o Sunshine =================

        // Roda fora da tela: o Windows pede permissao uma vez. Devolve um dos codigos acima.
        public static int Prepare()
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            RefreshStub();
            if (!File.Exists(Stub)) return Failed;
            try { SaveCover(); } catch (Exception ex) { Log.Error("capa da TV", ex); }
            try
            {
                var psi = new ProcessStartInfo(Self, "--configurar-sunshine \"" + Stub + "\" \"" + CoverFile + "\"");
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return Cancelled; // a pessoa disse "Nao" ao Windows
                Log.Error("preparar a TV", ex);
                return Failed;
            }
        }

        // parte com permissao de administrador
        public static int Configure(string stub, string cover)
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            try
            {
                string file = Path.Combine(root, "config", "apps.json");
                string text = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : "";
                string changed = AddApp(text, stub, cover);
                if (changed == null) { Log.WriteLine("[TV] apps.json ilegivel; nada foi alterado: " + file); return Failed; }
                if (text.Length > 0 && !File.Exists(file + ".antes-do-noah")) File.Copy(file, file + ".antes-do-noah");
                File.WriteAllText(file, changed, new UTF8Encoding(false));

                Run("sc.exe", "config \"" + service + "\" start= auto");
                Run("net.exe", "stop \"" + service + "\"");
                int started = Run("net.exe", "start \"" + service + "\"");
                Log.WriteLine("[TV] Sunshine configurado em " + root + "; servico " + service + " iniciado=" + (started == 0));
                return started == 0 ? Ok : Failed;
            }
            catch (Exception ex) { Log.Error("configurar o Sunshine", ex); return Failed; }
        }

        static int Run(string exe, string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(40000)) return -1;
                return p.ExitCode;
            }
        }

        // Coloca o Noah no comeco da lista, sem mexer nos outros. null = arquivo que nao deu para ler.
        internal static string AddApp(string text, string stub, string cover)
        {
            Dictionary<string, object> data;
            if (text.Trim().Length == 0)
            {
                data = new Dictionary<string, object>();
                data["env"] = new Dictionary<string, object>();
            }
            else
            {
                data = Json.Obj(text.TrimStart('\uFEFF'));
                if (data == null) return null;
            }
            List<object> apps = Json.GetList(data, "apps");
            if (apps == null)
            {
                if (data.ContainsKey("apps")) return null;
                apps = new List<object>();
            }
            // arquivo cortado ou estranho: melhor nao tocar do que perder os atalhos da pessoa
            string body = text.Trim();
            if (body.Length > 0 && (!body.EndsWith("}") || body.Split(new string[] { "\"name\"" }, StringSplitOptions.None).Length - 1 != apps.Count)) return null;
            Dictionary<string, object> mine = null;
            foreach (object o in apps)
            {
                var d = o as Dictionary<string, object>;
                if (d != null && Json.S(d, "name", "") == AppName) mine = d;
            }
            if (mine == null) mine = new Dictionary<string, object>();
            else apps.Remove(mine);
            mine["name"] = AppName;
            mine["cmd"] = "\"" + stub + "\" --tv";
            mine["working-dir"] = Path.GetDirectoryName(stub);
            if (File.Exists(cover)) mine["image-path"] = cover;
            apps.Insert(0, mine);
            data["apps"] = apps;
            return Json.Stringify(data);
        }

        // acha o servico pelo programa que ele executa (o nome muda entre versoes)
        static bool FindSunshine(out string service, out string root)
        {
            service = ""; root = "";
            try
            {
                using (var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                {
                    if (all == null) return false;
                    foreach (string name in all.GetSubKeyNames())
                    {
                        if (name.IndexOf("sunshine", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        using (var k = all.OpenSubKey(name))
                        {
                            string image = k == null ? null : k.GetValue("ImagePath") as string;
                            if (string.IsNullOrEmpty(image)) continue;
                            image = Environment.ExpandEnvironmentVariables(image).Trim();
                            int end = image.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                            if (end < 0) continue;
                            string exe = image.Substring(0, end + 4).Trim('"');
                            // ...\Sunshine\tools\sunshinesvc.exe
                            for (string dir = Path.GetDirectoryName(exe); !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                                if (File.Exists(Path.Combine(dir, "sunshine.exe"))) { service = name; root = dir; return true; }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Error("procurar o Sunshine", ex); }
            return false;
        }

        // capa que aparece na lista do Moonlight
        static void SaveCover()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("noah_mark.png"))
            using (var mark = new Bitmap(s))
            using (var b = new Bitmap(600, 800, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (var back = new LinearGradientBrush(new Rectangle(0, 0, 600, 800), Color.FromArgb(24, 62, 84), Color.FromArgb(9, 13, 26), 65f))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.FillRectangle(back, 0, 0, 600, 800);
                    float h = 600f, w = h * mark.Width / mark.Height;
                    g.DrawImage(mark, (600f - w) / 2f, 100f, w, h);
                }
                b.Save(CoverFile, ImageFormat.Png);
            }
        }
    }
}
