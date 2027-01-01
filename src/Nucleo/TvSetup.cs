// ============================================================
//  NOAH PLAY - assistente da TV
//  Instala o que faltar para jogar na TV com o monitor livre (Sunshine e a tela virtual)
//  e desfaz ao desinstalar. A parte que instala roda como administrador: o Windows pede
//  permissao uma vez. Tudo vem das paginas oficiais, em versao fixa e conferida (SHA-256).
//  So remove o que o proprio Noah instalou.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NoahPlay
{
    static class TvSetup
    {
        public const int NoDownload = 6, NoSunshine = 7, NoDriver = 8;

        class Package
        {
            public readonly string File, Url, Sha256;
            public Package(string file, string url, string sha256) { File = file; Url = url; Sha256 = sha256; }
        }

        static readonly Package Sunshine = new Package("sunshine.msi",
            "https://github.com/SunshineStream/Sunshine/releases/download/v2026.914.233613/Sunshine-Windows-AMD64-installer.msi",
            "1d7fed8beecd5889dc7ff14cf9f42d6d38f37c3066c13c6c2a5f4e91847e0ccf");
        static readonly Package Driver = new Package("tela.zip",
            "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/25.7.23/VirtualDisplayDriver-x86.Driver.Only.zip",
            "e24210692b442b39af763536330ce78b423f19342b7a7792c26de3944e418b3a");
        static readonly Package Nefcon = new Package("nefcon.zip",
            "https://github.com/nefarius/nefcon/releases/download/v1.14.0/nefcon_v1.14.0.zip",
            "a15557da24a9efca203158de3b43b0eaf982db231f0194031f1ed428bc13e669");

        const string HardwareId = @"Root\MttVDD", DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
        const string DriverData = @"C:\VirtualDisplayDriver"; // o driver le a configuracao daqui

        // so administrador escreve aqui
        static string Home { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Noah Play TV"); } }
        static string Installed { get { return Path.Combine(Home, "instalado.txt"); } }
        static string NefconExe { get { return Path.Combine(Home, "nefconw.exe"); } }
        static string StepFile { get { return Path.Combine(Tv.Folder, "assistente-tv.txt"); } }

        public static bool InstalledSomething { get { try { return File.Exists(Installed); } catch { return false; } } }

        // falta instalar ou ligar alguma coisa?
        public static bool Needed
        {
            get
            {
                string service, root;
                return !Tv.FindSunshine(out service, out root) || !TvScreen.Installed || !TvScreen.Enabled;
            }
        }

        // ================= chamado pela janela do Noah (sem permissao) =================

        // step recebe o que esta sendo feito, para mostrar na tela
        public static int Run(string cover, Action<string> step)
        {
            try { Directory.CreateDirectory(Tv.Folder); File.Delete(StepFile); }
            catch (Exception ex) { Log.Error("assistente da TV", ex); }
            var done = new ManualResetEvent(false);
            var watch = new Thread(delegate()
            {
                string last = "";
                while (!done.WaitOne(700))
                {
                    string now = "";
                    try { if (File.Exists(StepFile)) now = File.ReadAllText(StepFile, Encoding.UTF8).Trim(); }
                    catch (IOException) { }
                    if (now.Length > 0 && now != last) step(last = now);
                }
            });
            watch.IsBackground = true;
            watch.Start();
            try
            {
                return Tv.RunAsAdmin("--instalar-tv \"" + Tv.Self + "\" \"" + cover + "\" " +
                    WindowsIdentity.GetCurrent().User.Value + " \"" + StepFile + "\"");
            }
            finally { done.Set(); }
        }

        // ================= instalar (como administrador) =================

        static void Step(string file, string text)
        {
            Log.WriteLine("[TV] assistente: " + text);
            try { File.WriteAllText(file, text, new UTF8Encoding(false)); } catch (Exception ex) { Log.Error("assistente da TV", ex); }
        }

        public static int Install(string program, string cover, string user, string stepFile)
        {
            // pasta nova dentro de Windows\Temp: outro programa sem permissao nao troca o que foi baixado
            string temp = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), "NoahPlay-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                Directory.CreateDirectory(Home);
                string service, root;
                if (!Tv.FindSunshine(out service, out root))
                {
                    Step(stepFile, "Baixando o Sunshine...");
                    string msi = Fetch(Sunshine, temp);
                    if (msi == null) return NoDownload;
                    Step(stepFile, "Instalando o Sunshine...");
                    int code = Tv.Run("msiexec.exe", "/i \"" + msi + "\" /qn /norestart", 600000);
                    for (int i = 0; i < 60 && !Tv.FindSunshine(out service, out root); i++) Thread.Sleep(1000);
                    if (!Tv.FindSunshine(out service, out root)) { Log.WriteLine("[TV] o Sunshine nao instalou: " + code); return NoSunshine; }
                    Mark("sunshine");
                }

                if (!TvScreen.Installed)
                {
                    Step(stepFile, "Baixando a tela virtual...");
                    string zip = Fetch(Driver, temp), tool = Fetch(Nefcon, temp);
                    if (zip == null || tool == null) return NoDownload;
                    string driver = Path.Combine(temp, "driver"), nefcon = Path.Combine(temp, "nefcon");
                    ZipFile.ExtractToDirectory(zip, driver);
                    ZipFile.ExtractToDirectory(tool, nefcon);
                    driver = Path.Combine(driver, "VirtualDisplayDriver");
                    File.Copy(Path.Combine(nefcon, Environment.Is64BitOperatingSystem ? @"x64\nefconw.exe" : @"x86\nefconw.exe"), NefconExe, true);
                    Directory.CreateDirectory(DriverData);
                    string settings = Path.Combine(DriverData, "vdd_settings.xml");
                    if (!File.Exists(settings)) File.Copy(Path.Combine(driver, "vdd_settings.xml"), settings);
                    Step(stepFile, "Instalando a tela virtual. Se o Windows perguntar, clique em Instalar.");
                    Mark("tela"); // antes: instalada pela metade tambem e removida
                    int code = Tv.Run(NefconExe, "install \"" + Path.Combine(driver, "MttVDD.inf") + "\" \"" + HardwareId + "\"", 600000);
                    for (int i = 0; i < 30 && !TvScreen.Installed; i++) Thread.Sleep(1000);
                    if (!TvScreen.Installed) { Log.WriteLine("[TV] a tela virtual nao instalou: " + code); return NoDriver; }
                    Thread.Sleep(3000);
                    TvScreen.Detach(); // nasce ligada: desliga, quem liga e o Sunshine na hora de transmitir
                }

                Step(stepFile, "Configurando o Sunshine...");
                int result = Tv.Configure(program, cover, user);
                if (result != Tv.Ok) return result;
                return Tv.ConfigureScreen(true);
            }
            catch (Exception ex) { Log.Error("assistente da TV", ex); return Tv.Failed; }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        static void Mark(string what)
        {
            try
            {
                var lines = new List<string>(File.Exists(Installed) ? File.ReadAllLines(Installed) : new string[0]);
                if (!lines.Contains(what)) lines.Add(what);
                File.WriteAllLines(Installed, lines.ToArray());
            }
            catch (Exception ex) { Log.Error("assistente da TV", ex); }
        }

        // null = nao baixou ou o arquivo nao e o esperado
        static string Fetch(Package p, string folder)
        {
            string file = Path.Combine(folder, p.File);
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                using (var web = new WebClient())
                {
                    web.Headers[HttpRequestHeader.UserAgent] = "NoahPlay";
                    web.DownloadFile(p.Url, file);
                }
                string got;
                using (var sha = SHA256.Create())
                using (var s = File.OpenRead(file)) got = BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
                if (got == p.Sha256) return file;
                Log.WriteLine("[TV] arquivo diferente do esperado, nao usado: " + p.Url);
            }
            catch (Exception ex) { Log.Error("baixar " + p.File, ex); }
            return null;
        }

        // ================= desfazer =================

        // chamado pelo desinstalador: so pede permissao se ha o que desfazer
        public static int Remove()
        {
            if (!InstalledSomething && !TvScreen.Enabled) return Tv.Ok;
            int result = Tv.RunAsAdmin("--remover-tv-admin");
            if (result == Tv.Ok) TvScreen.Remember(false);
            return result;
        }

        public static int RemoveAsAdmin()
        {
            try
            {
                var done = new List<string>(File.Exists(Installed) ? File.ReadAllLines(Installed) : new string[0]);
                string service, root;
                if (Tv.FindSunshine(out service, out root))
                {
                    Tv.ConfigureScreen(false); // sunshine.conf como era
                    Tv.RemoveApp(root);
                }
                if (done.Contains("tela") && File.Exists(NefconExe))
                    Tv.Run(NefconExe, "--remove-device-node --hardware-id " + HardwareId + " --class-guid " + DisplayClass, 300000);
                if (done.Contains("sunshine"))
                {
                    string product = SunshineProduct();
                    if (product != null) Tv.Run("msiexec.exe", "/x " + product + " /qn /norestart", 600000);
                }
                if (Directory.Exists(Home)) Directory.Delete(Home, true);
                return Tv.Ok;
            }
            catch (Exception ex) { Log.Error("desfazer a TV", ex); return Tv.Failed; }
        }

        // codigo do Sunshine na lista de programas do Windows
        static string SunshineProduct()
        {
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var all = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                foreach (string name in all.GetSubKeyNames())
                    using (var k = all.OpenSubKey(name))
                        if (k != null && name.StartsWith("{") && string.Equals(k.GetValue("DisplayName") as string, "Sunshine", StringComparison.OrdinalIgnoreCase))
                            return name;
            return null;
        }
    }
}
