// ============================================================
//  NOAH PLAY - uso na TV (Sunshine no PC + Moonlight na TV)
//  F7 prepara tudo uma unica vez: Sunshine liga com o Windows e
//  "Noah Play" aparece na lista do Moonlight.
//
//  O Sunshine chama o proprio NoahPlay.exe com --tv. Se o Noah mudar de
//  pasta, ele percebe e pede um F7. Versoes antigas deixavam uma copia
//  do programa (NoahTV.exe) em %APPDATA%; copia escondida de si mesmo e
//  o que um virus faz, e o antivirus do Windows bloqueava. Nao recriar.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace NoahPlay
{
    public static class Tv
    {
        public const int Ok = 0, NotInstalled = 2, Failed = 3, Cancelled = 4;
        const string AppName = "Noah Play";
        const string OpenName = @"Local\NoahPlay.Aberto", ShowName = @"Local\NoahPlay.Mostrar", ShowTvName = @"Local\NoahPlay.MostrarNaTv";

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        internal static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay"); } }
        static string OldCopy { get { return Path.Combine(Folder, "NoahTV.exe"); } }
        static string OldPointer { get { return Path.Combine(Folder, "pasta.txt"); } }
        static string ShortcutFile { get { return Path.Combine(Folder, "tv-atalho.txt"); } } // programa que o Sunshine chama
        static string CoverFile { get { return Path.Combine(Folder, "tv-capa.png"); } }
        static string AppIdFile { get { return Path.Combine(Folder, "tv-jogo.txt"); } }
        internal static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        // ================= uma janela so =================

        static Mutex open;
        static EventWaitHandle show, showTv;

        // Devolve false se o Noah ja esta aberto (e pede para ele vir para a frente).
        public static bool ClaimSingleInstance()
        {
            bool created;
            open = new Mutex(false, OpenName, out created);
            // atualizacao: a versao anterior ainda esta aberta e fecha logo depois desta aparecer
            if (created || Updater.Restarted) return true;
            open.Close();
            open = null;
            ShowRunning(ShowName);
            return false;
        }

        // Fechando, ja com tudo salvo: quem abrir de novo neste instante abre um Noah novo,
        // em vez de chamar a janela que esta sumindo.
        public static void ReleaseInstance()
        {
            if (show != null) { show.Close(); show = null; }
            if (showTv != null) { showTv.Close(); showTv = null; }
            if (open != null) { open.Close(); open = null; }
        }

        static bool IsOpen()
        {
            try { Mutex.OpenExisting(OpenName).Close(); return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
        }

        static bool ShowRunning(string name)
        {
            try
            {
                AllowSetForegroundWindow(-1);
                using (var e = EventWaitHandle.OpenExisting(name)) e.Set();
                return true;
            }
            catch { return false; }
        }

        // chamado pela janela principal: executa a acao quando outro Noah (ou a TV) pedir para mostrar
        public static void OnShowRequest(Action action, Action fromTv)
        {
            try
            {
                show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
                ThreadPool.RegisterWaitForSingleObject(show, delegate { action(); }, null, -1, false);
                showTv = new EventWaitHandle(false, EventResetMode.AutoReset, ShowTvName);
                ThreadPool.RegisterWaitForSingleObject(showTv, delegate { fromTv(); }, null, -1, false);
            }
            catch (Exception ex) { Log.Error("pedido de mostrar a janela", ex); }
        }

        // ================= aberto pela TV =================

        // Abre o Noah (ou mostra o que ja esta aberto) e so termina quando ele fechar:
        // e isso que faz a transmissao encerrar junto.
        public static void RunFromTv()
        {
            SaveAppId();
            TvScreen.WaitReady();
            if (IsOpen()) { if (!ShowRunning(ShowTvName)) ShowRunning(ShowName); } // sem o segundo: Noah de antes desta versao
            else
            {
                var psi = new ProcessStartInfo(Self, FromTvArg);
                psi.WorkingDirectory = Path.GetDirectoryName(Self);
                psi.UseShellExecute = false;
                Process.Start(psi);
                for (int i = 0; i < 60 && !IsOpen(); i++) Thread.Sleep(500);
            }
            while (IsOpen()) Thread.Sleep(500);
        }

        // O Sunshine diz o numero do Noah na lista do Moonlight. Com ele, o aviso da TV
        // abre a transmissao direto; ate la, abre a tela inicial do Moonlight.
        static void SaveAppId()
        {
            string id = Environment.GetEnvironmentVariable("SUNSHINE_APP_ID");
            if (string.IsNullOrEmpty(id)) return;
            try { File.WriteAllText(AppIdFile, id); } catch (Exception ex) { Log.Error("numero do Noah no Moonlight", ex); }
        }

        // ================= ao abrir o Noah =================

        public const string FromTvArg = "--da-tv";
        public static bool OpenedFromTv; // ja esta sendo visto na TV: sem aviso

        // Em segundo plano, depois da janela aparecer: liga o Sunshine se estiver parado e avisa a TV.
        // sunshineStarted recebe true se o Sunshine foi ligado e false se o Windows nao deixou.
        public static void OnAppOpened(bool sunshineOn, bool padStart, Action<bool> sunshineStarted)
        {
            var t = new Thread(delegate()
            {
                try
                {
                    Thread.Sleep(1500); // a abertura do app vem primeiro
                    if (!sunshineOn)
                    {
                        string service, root;
                        if (!FindSunshine(out service, out root)) return;
                        int code = Run("sc.exe", "start \"" + service + "\"");
                        bool ok = code == 0 || code == 1056; // 1056: ja estava ligado
                        sunshineStarted(ok);
                        if (!ok) { Log.WriteLine("[TV] o Sunshine nao ligou: sc start = " + code); return; }
                    }
                    FireTv.Notify(PcId(), AppId(), padStart, !OpenedFromTv);
                }
                catch (Exception ex) { Log.Error("TV ao abrir", ex); }
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        static string AppId() { return File.Exists(AppIdFile) ? File.ReadAllText(AppIdFile).Trim() : ""; }

        // F7, depois do Sunshine pronto
        public static int SetupFireTv(bool padStart, Action asking, Action<string> step) { return FireTv.Setup(PcId(), AppId(), padStart, asking, step); }

        // Mudou um ajuste da TV: leva para ela agora. Desligada, recebe na proxima vez que o Noah abrir.
        public static void UpdateFireTv(bool padStart)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { FireTv.Notify(PcId(), AppId(), padStart, false); }
                catch (Exception ex) { Log.Error("ajuste da TV", ex); }
            });
        }

        // Identidade deste PC no Moonlight. Espera o Sunshine terminar de ligar.
        static string PcId()
        {
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    using (var web = new WebClient())
                    {
                        web.Proxy = null;
                        Match m = Regex.Match(web.DownloadString("http://127.0.0.1:47989/serverinfo"), "<uniqueid>([^<]+)</uniqueid>");
                        return m.Success ? m.Groups[1].Value : "";
                    }
                }
                catch (WebException) { Thread.Sleep(1000); }
            }
            return "";
        }

        // A TV foi preparada, mas o atalho dela aponta para outra pasta ou para a copia antiga?
        public static bool ShortcutIsOld()
        {
            try
            {
                if (File.Exists(ShortcutFile))
                    return !string.Equals(File.ReadAllText(ShortcutFile, Encoding.UTF8).Trim(), Self, StringComparison.OrdinalIgnoreCase);
                if (!File.Exists(CoverFile)) return false; // o F7 nunca foi usado
                // atalho da versao antiga: enquanto o F7 nao for apertado, ele segue abrindo a pasta certa
                File.WriteAllText(OldPointer, Self, new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex) { Log.Error("atalho da TV", ex); return false; }
        }

        static void SaveShortcut()
        {
            try
            {
                File.WriteAllText(ShortcutFile, Self, new UTF8Encoding(false));
                File.Delete(OldPointer);
                File.Delete(OldCopy); // o Sunshine ja nao usa a copia
            }
            catch (Exception ex) { Log.Error("guardar o atalho da TV", ex); }
        }

        // ================= preparar o Sunshine =================

        // Roda fora da tela: o Windows pede permissao uma vez. Devolve um dos codigos acima.
        public static int Prepare()
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            try { Directory.CreateDirectory(Folder); SaveCover(); } catch (Exception ex) { Log.Error("capa da TV", ex); }
            try
            {
                int code = RunAsAdmin("--configurar-sunshine \"" + Self + "\" \"" + CoverFile + "\" " + WindowsIdentity.GetCurrent().User.Value);
                if (code == Ok) SaveShortcut();
                return code;
            }
            catch (Exception ex) { Log.Error("preparar a TV", ex); return Failed; }
        }

        // Assistente: instala o que faltar, configura e liga a tela so da TV (ver TvSetup.cs).
        public static int Assist(Action<string> step)
        {
            try { Directory.CreateDirectory(Folder); SaveCover(); } catch (Exception ex) { Log.Error("capa da TV", ex); }
            try
            {
                int code = TvSetup.Run(CoverFile, step);
                if (code == Ok) SaveShortcut();
                return code;
            }
            catch (Exception ex) { Log.Error("assistente da TV", ex); return Failed; }
        }

        // Liga ou desliga a tela so da TV (ver TvScreen.cs).
        public static int PrepareScreen(bool on)
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            return RunAsAdmin("--configurar-tela " + (on ? "ligar" : "desligar"));
        }

        public static int ConfigureScreen(bool on)
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            try
            {
                int result = TvScreen.Configure(on, root, delegate
                {
                    Run("net.exe", "stop \"" + service + "\"");
                    return Run("net.exe", "start \"" + service + "\"") == 0;
                });
                Log.WriteLine("[TV] tela so da TV: " + (on ? "ligar" : "desligar") + " = " + result);
                return result;
            }
            catch (Exception ex) { Log.Error("configurar a tela da TV", ex); return Failed; }
        }

        // O Windows pede permissao. Devolve o codigo do Noah que rodou como administrador.
        internal static int RunAsAdmin(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(Self, args);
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

        // O Sunshine ja tinha uma senha: troca pela do Noah (pede permissao do Windows).
        public static int ResetLogin(string password)
        {
            try { return RunAsAdmin("--senha-sunshine " + password); }
            catch (Exception ex) { Log.Error("senha do Sunshine", ex); return Failed; }
        }

        public static int ResetLoginAsAdmin(string password)
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            try
            {
                Run("net.exe", "stop \"" + service + "\"");
                int code = Run(Path.Combine(root, "sunshine.exe"), "--creds " + SunshineApi.User + " " + password, 60000);
                int started = Run("net.exe", "start \"" + service + "\"");
                Log.WriteLine("[TV] senha nova no Sunshine: " + code + ", servico iniciado=" + (started == 0));
                return code == 0 && started == 0 ? Ok : Failed;
            }
            catch (Exception ex) { Log.Error("senha do Sunshine", ex); return Failed; }
        }

        // parte com permissao de administrador
        public static int Configure(string program, string cover, string user)
        {
            string service, root;
            if (!FindSunshine(out service, out root)) return NotInstalled;
            try
            {
                string file = Path.Combine(root, "config", "apps.json");
                string text = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : "";
                string changed = AddApp(text, program, cover);
                if (changed == null) { Log.WriteLine("[TV] apps.json ilegivel; nada foi alterado: " + file); return Failed; }
                if (text.Length > 0 && !File.Exists(file + ".antes-do-noah")) File.Copy(file, file + ".antes-do-noah");
                File.WriteAllText(file, changed, new UTF8Encoding(false));

                Run("sc.exe", "config \"" + service + "\" start= auto");
                AllowStart(service, user);
                Run("net.exe", "stop \"" + service + "\"");
                int started = Run("net.exe", "start \"" + service + "\"");
                Log.WriteLine("[TV] Sunshine configurado em " + root + "; servico " + service + " iniciado=" + (started == 0));
                return started == 0 ? Ok : Failed;
            }
            catch (Exception ex) { Log.Error("configurar o Sunshine", ex); return Failed; }
        }

        // Deixa a pessoa ligar o Sunshine sem a pergunta do Windows. So ligar: parar e mudar seguem protegidos.
        static void AllowStart(string service, string user)
        {
            string before;
            if (Run("sc.exe", "sdshow \"" + service + "\"", out before) != 0) return;
            string after = AddStartRight(before.Trim(), user);
            if (after == null) { Log.WriteLine("[TV] permissao do servico em formato desconhecido; nada foi alterado"); return; }
            if (after != before.Trim()) Run("sc.exe", "sdset \"" + service + "\" \"" + after + "\"");
        }

        // null = texto que nao deu para entender
        internal static string AddStartRight(string sddl, string user)
        {
            if (!Regex.IsMatch(user, @"^S-1-[0-9-]+$")) return null;
            Match m = Regex.Match(sddl, @"^(D:[A-Z]*(?:\([^()]*\))+)(S:.*)?$");
            if (!m.Success) return null;
            string right = "(A;;LCRP;;;" + user + ")"; // LC = ver o estado, RP = ligar
            if (sddl.Contains(right)) return sddl;
            return m.Groups[1].Value + right + m.Groups[2].Value;
        }

        static int Run(string exe, string args)
        {
            string output;
            return Run(exe, args, out output);
        }

        // instalacoes: demoram mais (exe pode ser caminho completo)
        internal static int Run(string exe, string args, int timeout)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
                return p.WaitForExit(timeout) ? p.ExitCode : -1;
        }

        // tira o "Noah Play" da lista do Moonlight (desinstalacao)
        internal static void RemoveApp(string root)
        {
            try
            {
                string file = Path.Combine(root, "config", "apps.json");
                if (!File.Exists(file)) return;
                Dictionary<string, object> data = Json.Obj(File.ReadAllText(file, Encoding.UTF8).TrimStart('\uFEFF'));
                List<object> apps = data == null ? null : Json.GetList(data, "apps");
                if (apps == null) return;
                int removed = apps.RemoveAll(delegate(object o) { var d = o as Dictionary<string, object>; return d != null && Json.S(d, "name", "") == AppName; });
                if (removed == 0) return;
                data["apps"] = apps;
                File.WriteAllText(file, Json.Stringify(data), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Error("tirar o Noah do Moonlight", ex); }
        }

        static int Run(string exe, string args, out string output)
        {
            output = "";
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            var text = new StringBuilder();
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) text.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                if (!p.WaitForExit(40000)) return -1;
                p.WaitForExit(); // termina de ler a saida
                output = text.ToString();
                return p.ExitCode;
            }
        }

        // Coloca o Noah no comeco da lista, sem mexer nos outros. null = arquivo que nao deu para ler.
        internal static string AddApp(string text, string program, string cover)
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
            mine["cmd"] = "\"" + program + "\" --tv";
            mine["working-dir"] = Path.GetDirectoryName(program);
            if (File.Exists(cover)) mine["image-path"] = cover;
            apps.Insert(0, mine);
            data["apps"] = apps;
            return Json.Stringify(data);
        }

        // saida de som que o Sunshine manda para a TV, ou null (ver AppAudio)
        public static string StreamAudioDevice()
        {
            string service, root;
            return FindSunshine(out service, out root) ? AppAudio.StreamDevice(root) : null;
        }

        // acha o servico pelo programa que ele executa (o nome muda entre versoes)
        internal static bool FindSunshine(out string service, out string root)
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
