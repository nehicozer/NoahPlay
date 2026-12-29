// ============================================================
//  NOAH PLAY - atualizacao pelo proprio app
//  A versao instalada e o commit gravado em versao.txt: o GitHub
//  preenche esse arquivo sozinho no zip que ele entrega.
//
//  Baixa o codigo da versao nova, compila com o mesmo compilar.bat,
//  confere o programa e so entao troca os arquivos. Os antigos ficam
//  em .atualizacao\antiga e voltam sozinhos se a nova nao abrir.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public static class Updater
    {
        const string Api = "https://api.github.com/repos/nehicozer/noahplay/";
        const string Zip = "https://codeload.github.com/nehicozer/noahplay/zip/";
        const string ReadyName = @"Local\NoahPlay.Atualizado";
        const string RestartArg = "--atualizado", CheckArg = "--conferir-versao";

        public class Info
        {
            public string Commit = "";
            public bool Newer;       // false: esta copia tem mudancas que nao estao na versao oficial
            public List<string> News = new List<string>();
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }
        static string Root { get { return Path.GetDirectoryName(Exe); } }
        static string Work { get { return Path.Combine(Root, ".atualizacao"); } }
        static string Fresh { get { return Path.Combine(Work, "nova"); } }
        static string Backup { get { return Path.Combine(Work, "antiga"); } }

        // ================= versao instalada =================

        static string[] installed;
        static string[] Installed
        {
            get
            {
                if (installed != null) return installed;
                string text = "";
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("versao.txt"))
                    if (s != null) using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
                return installed = text.Replace("\r", "").Split('\n');
            }
        }

        // "" quando o Noah nao veio do zip do GitHub (pasta de desenvolvimento)
        public static string Commit
        {
            get { return Regex.IsMatch(Installed[0], "^[0-9a-f]{40}$") ? Installed[0] : ""; }
        }

        public static string VersionText
        {
            get
            {
                DateTime d;
                if (Commit.Length == 0 || Installed.Length < 2 || !DateTime.TryParse(Installed[1], out d)) return "Versão de desenvolvimento";
                return "Versão de " + d.ToString("dd/MM/yyyy HH:mm");
            }
        }

        // ================= argumentos do programa =================

        public static bool Restarted { get; private set; } // aberto pela versao anterior, que ainda espera

        // Devolve true quando o programa deve terminar com o codigo indicado.
        public static bool HandleArgs(ref string[] args, out int code)
        {
            code = 0;
            if (args == null || args.Length == 0) return false;
            if (args[0] == CheckArg)
            {
                code = args.Length > 1 && args[1] == Commit ? 0 : 1;
                return true;
            }
            if (args[0] == RestartArg)
            {
                Restarted = true;
                var rest = new List<string>(args);
                rest.RemoveAt(0);
                args = rest.ToArray(); // o resto e tratado como em uma abertura normal
            }
            return false;
        }

        static bool proven; // esta versao ja mostrou que abre bem

        // Erro na tela antes disso: fecha, e a versao anterior percebe e volta sozinha.
        public static void GiveUpIfNew()
        {
            if (Restarted && !proven) Environment.Exit(1);
        }

        // Conta para a versao anterior que esta abriu bem. Dois segundos na tela bastam para
        // pegar erro na abertura e no primeiro desenho.
        public static void ReportReady(Form form)
        {
            if (!Restarted) return;
            form.Shown += delegate
            {
                var t = new System.Windows.Forms.Timer();
                t.Interval = 2000;
                t.Tick += delegate
                {
                    t.Dispose();
                    proven = true;
                    try { using (var e = EventWaitHandle.OpenExisting(ReadyName)) e.Set(); }
                    catch (Exception ex) { Log.Error("avisar que a versao nova abriu", ex); }
                };
                t.Start();
            };
        }

        // ================= procurar =================

        // Uma falha de conexao costuma passar sozinha. Ao abrir, ha tempo para insistir com calma;
        // com a pessoa esperando (F8), so duas repeticoes rapidas.
        // Hurry: a pessoa pediu enquanto a busca automatica esperava; tenta na hora.
        public static readonly AutoResetEvent Hurry = new AutoResetEvent(false);

        public static Info CheckWithRetry(bool personWaiting)
        {
            int[] quick = { 1500, 3000 };
            int[] waits = personWaiting ? quick : new int[] { 10000, 30000, 90000 };
            for (int i = 0; ; i++)
            {
                try { return Check(); }
                catch (WebException ex)
                {
                    var res = ex.Response as HttpWebResponse;
                    int code = res == null ? 0 : (int)res.StatusCode;
                    if (res != null) res.Close();
                    string inside = ex.InnerException == null ? "" : " | " + ex.InnerException.Message;
                    Log.WriteLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] procurar versao nova, tentativa " + (i + 1) + ": " + ex.Status + " " + code + inside);
                    // resposta do GitHub (ex.: 403, limite por hora) nao muda insistindo; queda dele (5xx) sim
                    if (i >= waits.Length || (code != 0 && code < 500)) throw;
                }
                if (Hurry.WaitOne(waits[i])) { waits = quick; i = -1; }
            }
        }

        // null = ja esta na ultima versao. Erros de rede sobem para quem chamou.
        public static Info Check()
        {
            string latest = Text(Api + "commits/main", "application/vnd.github.sha").Trim();
            if (!Regex.IsMatch(latest, "^[0-9a-f]{40}$")) throw new InvalidDataException("resposta inesperada do GitHub");
            if (latest == Commit) return null;
            var d = Json.Obj(Text(Api + "compare/" + Commit + "..." + latest, "application/vnd.github+json"));
            string status = Json.S(d, "status", "");
            if (status == "behind" || status == "identical") return null; // a copia ja tem tudo da versao oficial
            var info = new Info { Commit = latest, Newer = status == "ahead" };
            var commits = Json.GetList(d, "commits");
            if (commits != null)
                for (int i = commits.Count - 1; i >= 0; i--)
                {
                    string message = Json.S(Json.GetDict(commits[i] as Dictionary<string, object>, "commit"), "message", "");
                    if (message.Length > 0 && !message.StartsWith("Merge ")) info.News.Add(message.Split('\n')[0].Trim());
                }
            return info;
        }

        static HttpWebResponse Open(string url, string accept)
        {
            // o .NET antigo nao liga o TLS 1.2 sozinho, e o GitHub exige
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.UserAgent = "NoahPlay";
            req.Accept = accept;
            return (HttpWebResponse)req.GetResponse();
        }

        static string Text(string url, string accept)
        {
            using (var res = Open(url, accept))
            using (var r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                return r.ReadToEnd();
        }

        // ================= instalar =================

        // Deixa a versao nova no lugar da atual. Se algo falhar, a pasta fica como estava.
        public static void Install(Info info, Action<string> step)
        {
            if (Directory.Exists(Path.Combine(Root, ".git"))) throw new InvalidOperationException("pasta de desenvolvimento (.git)");
            Remove(Fresh);
            Directory.CreateDirectory(Fresh);
            File.SetAttributes(Work, File.GetAttributes(Work) | FileAttributes.Hidden);
            try
            {
                string zip = Path.Combine(Fresh, "noah.zip");
                Download(Zip + info.Commit, zip, step);
                step("Preparando os arquivos...");
                Extract(zip, Fresh);
                File.Delete(zip);
                string[] dirs = Directory.GetDirectories(Fresh);
                if (dirs.Length != 1) throw new InvalidDataException("zip em formato inesperado");
                string source = dirs[0];

                step("Montando a versão nova...");
                string exe = Path.Combine(source, "NoahPlay.exe");
                string output;
                int code = Run(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c compilar.bat", source, 180000, out output);
                if (code != 0 || !File.Exists(exe)) throw new InvalidOperationException("a versao nova nao compilou (" + code + "): " + output);
                if (Run(exe, CheckArg + " " + info.Commit, source, 30000, out output) != 0)
                    throw new InvalidOperationException("a versao nova nao passou na conferencia");

                step("Trocando a versão...");
                Swap(source);
            }
            finally { try { Remove(Fresh); } catch (Exception ex) { Log.Error("limpar a atualizacao", ex); } }
        }

        static void Download(string url, string path, Action<string> step)
        {
            using (var res = Open(url, "*/*"))
            using (var input = res.GetResponseStream())
            using (var output = File.Create(path))
            {
                var buffer = new byte[81920];
                long total = 0, shown = -1;
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    total += n;
                    long mb = total / 1048576;
                    if (mb != shown) { shown = mb; step("Baixando... " + mb + " MB"); }
                }
            }
        }

        // ZipFile vem no Windows 10/11, mas nem todo csc.exe acha a DLL sozinho: carregada aqui, a compilacao nao depende dela
        static void Extract(string zip, string dir)
        {
            Assembly.Load("System.IO.Compression.FileSystem, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089")
                .GetType("System.IO.Compression.ZipFile", true)
                .GetMethod("ExtractToDirectory", new Type[] { typeof(string), typeof(string) })
                .Invoke(null, new object[] { zip, dir });
        }

        static int Run(string exe, string args, string dir, int timeout, out string output)
        {
            var text = new StringBuilder();
            var psi = new ProcessStartInfo(exe, args);
            psi.WorkingDirectory = dir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            using (var p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (text) text.Append(e.Data).Append(" | "); };
                p.Start();
                p.StandardInput.Close(); // sem ninguem para apertar uma tecla no "pause" do .bat
                p.BeginOutputReadLine();
                bool ended = p.WaitForExit(timeout);
                if (ended) p.WaitForExit(); // termina de ler a saida
                else try { p.Kill(); } catch (InvalidOperationException) { }
                lock (text) output = text.ToString();
                return ended ? p.ExitCode : -1;
            }
        }

        // ================= trocar e voltar =================

        // Guarda cada arquivo antigo e poe o novo no lugar. O programa e o ultimo: ate ele, o Noah
        // antigo continua inteiro. O Windows deixa renomear um programa aberto, mas nao sobrescrever.
        static void Swap(string source)
        {
            Remove(Backup);
            Directory.CreateDirectory(Backup);
            var files = new List<string>();
            foreach (string f in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                files.Add(f.Substring(source.Length + 1));
            files.Remove("NoahPlay.exe");
            files.Add("NoahPlay.exe");
            var added = new List<string>();
            File.WriteAllText(AddedList, "");
            try
            {
                foreach (string name in files)
                {
                    // o programa pode ter sido renomeado: troca o que esta aberto
                    string target = name == "NoahPlay.exe" ? Exe : Path.Combine(Root, name);
                    string from = Path.Combine(source, name);
                    if (File.Exists(target))
                    {
                        if (Same(from, target)) continue;
                        string old = Path.Combine(Backup, target.Substring(Root.Length + 1));
                        Directory.CreateDirectory(Path.GetDirectoryName(old));
                        File.Move(target, old);
                    }
                    else
                    {
                        added.Add(target);
                        File.WriteAllLines(AddedList, added.ToArray());
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Move(from, target);
                }
            }
            catch { Rollback(); throw; }
        }

        static string AddedList { get { return Path.Combine(Work, "novos.txt"); } }

        // Devolve os arquivos da versao anterior e tira os que so existiam na nova.
        public static void Rollback()
        {
            foreach (string f in File.ReadAllLines(AddedList)) if (File.Exists(f)) File.Delete(f);
            foreach (string old in Directory.GetFiles(Backup, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(Root, old.Substring(Backup.Length + 1));
                File.Delete(target);
                File.Move(old, target);
            }
        }

        static bool Same(string a, string b)
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        static void Remove(string dir)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        // ================= abrir a versao nova =================

        // Abre a versao nova e espera ela aparecer. Se nao aparecer, volta a anterior e devolve false.
        // As duas ficam abertas juntas por um instante: assim a transmissao da TV nao cai.
        public static bool Restart()
        {
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyName))
            {
                Process p = null;
                bool ok = false;
                try
                {
                    var psi = new ProcessStartInfo(Exe, RestartArg);
                    psi.WorkingDirectory = Root;
                    psi.UseShellExecute = false;
                    p = Process.Start(psi);
                    AllowSetForegroundWindow(p.Id);
                    for (int i = 0; i < 120 && !ok && !p.HasExited; i++) ok = ready.WaitOne(500);
                }
                catch (Exception ex) { Log.Error("abrir a versao nova", ex); }
                if (ok) return true;
                Log.WriteLine("[Atualizacao] a versao nova nao abriu; voltando a anterior");
                try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(10000); } }
                catch (Exception ex) { Log.Error("fechar a versao nova", ex); } // ela pode ter acabado de fechar sozinha
                Session.Mark();
                Rollback();
                return false;
            }
        }
    }
}
