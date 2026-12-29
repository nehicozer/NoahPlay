// ============================================================
//  NOAH PLAY - feedback: opcoes, fila no PC e envio
//  Cada resposta e gravada em %APPDATA%\NoahPlay\Feedback antes
//  de ser enviada e so sai de la quando o servidor confirma. Sem
//  internet ou com o servidor pausado, ela vai na proxima vez.
//  A tabela e as permissoes estao em servidor/001_feedback.sql.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NoahPlay
{
    public static class Feedback
    {
        // Endereco e chave publica do Supabase. Esta chave pode ficar no codigo: ela so permite
        // enviar feedback, nunca ler. A chave secreta (sb_secret / service_role) jamais entra aqui.
        internal const string Server = "https://garlvwwrwldncczipamu.supabase.co";
        internal const string PublicKey = "sb_publishable_GtsHgQhFt2pQHVB1Kz9P7Q_KR8HPQ0X";

        public const int MaxText = 1000;
        const int MaxWaiting = 50, Timeout = 8000;

        public class Tag
        {
            public readonly string Id, Label; // Id vai para o servidor: nao mudar depois de publicado
            public Tag(string id, string label) { Id = id; Label = label; }
        }

        public class Kind
        {
            public readonly string Id, Title, Hint, Question;
            public readonly Tag[] Tags;
            public Kind(string id, string title, string hint, string question, params Tag[] tags)
            { Id = id; Title = title; Hint = hint; Question = question; Tags = tags; }
        }

        // sempre 8 opcoes: a tela mostra duas fileiras de quatro
        public static readonly Kind[] Kinds = {
            new Kind("gostei", "Gostei", "O que ficou bom", "Do que você mais gostou?",
                new Tag("visual", "Visual"), new Tag("animacoes", "Animações"), new Tag("sons", "Sons"), new Tag("rapidez", "Rapidez"),
                new Tag("facil", "Fácil de usar"), new Tag("controle", "Uso com controle"), new Tag("tv", "Jogar na TV"), new Tag("outro", "Outra coisa")),
            new Kind("ideia", "Tenho uma ideia", "O que falta ou pode melhorar", "Sua ideia é sobre o quê?",
                new Tag("visual", "Visual e skins"), new Tag("biblioteca", "Biblioteca"), new Tag("capas", "Capas"), new Tag("sons", "Sons"),
                new Tag("controle", "Controle"), new Tag("tv", "Jogar na TV"), new Tag("lojas", "Mais lojas"), new Tag("outro", "Outra coisa")),
            new Kind("problema", "Achei um problema", "Algo não funcionou", "O que aconteceu?",
                new Tag("jogo_sumiu", "Jogo não apareceu"), new Tag("jogo_nao_abriu", "Jogo não abriu"), new Tag("capa_errada", "Capa errada"), new Tag("lento", "Ficou lento"),
                new Tag("travou", "Travou ou fechou"), new Tag("som", "Som"), new Tag("controle", "Controle"), new Tag("tv", "Jogar na TV"))
        };

        public enum Result { Sent, Saved, Failed }

        static readonly object Sync = new object();

        static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "Feedback"); }
        }

        // ================= guardar e enviar =================

        // Grava no PC e tenta enviar em segundo plano. done roda fora da thread da tela.
        public static void Submit(Kind kind, int rating, List<string> tags, string text, string screen, bool pad, Action<Result> done)
        {
            var row = new Dictionary<string, object>();
            row["id"] = Guid.NewGuid().ToString();
            row["tipo"] = kind.Id;
            row["nota"] = rating > 0 ? (object)rating : null;
            var marks = new List<object>();
            foreach (string t in tags) marks.Add(t);
            row["marcas"] = marks;
            row["texto"] = Clean(text);
            row["tela"] = screen;
            row["controle"] = pad;
            Run(delegate
            {
                Result result = Result.Failed;
                try
                {
                    row["versao"] = Version();
                    row["windows"] = WindowsBuild();
                    row["instalacao"] = InstallId();
                    string file = Path.Combine(Dir, DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".json");
                    File.WriteAllText(file, Json.Stringify(row), new UTF8Encoding(false));
                    result = Result.Saved;
                    lock (Sync) if (Send(file)) result = Result.Sent;
                }
                catch (Exception ex) { Log.Error("guardar feedback", ex); }
                done(result);
                if (result == Result.Sent) SendWaiting();
            });
        }

        // chamado ao abrir o Noah: envia o que ficou esperando, sem avisar nem atrasar nada
        public static void SendWaitingLater()
        {
            Run(delegate { Thread.Sleep(15000); SendWaiting(); });
        }

        static void Run(ThreadStart work)
        {
            var t = new Thread(work);
            t.IsBackground = true;
            t.Start();
        }

        static void SendWaiting()
        {
            try
            {
                if (!Directory.Exists(Dir)) return;
                string[] files = Directory.GetFiles(Dir, "*.json");
                Array.Sort(files, StringComparer.Ordinal); // o nome comeca pela data
                for (int i = 0; i < files.Length; i++)
                {
                    if (i < files.Length - MaxWaiting) { File.Delete(files[i]); continue; }
                    // ainda na fila depois de tentar = sem servidor agora; um recusado nao segura os outros
                    lock (Sync) if (File.Exists(files[i]) && !Send(files[i]) && File.Exists(files[i])) return;
                }
            }
            catch (Exception ex) { Log.Error("enviar feedback guardado", ex); }
        }

        // true = o arquivo foi resolvido; false = continua guardado para tentar de novo
        static bool Send(string file)
        {
            if (Server.Length == 0) return false;
            try
            {
                byte[] body = File.ReadAllBytes(file);
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                var req = (HttpWebRequest)WebRequest.Create(Server + "/rest/v1/feedback");
                req.Method = "POST";
                req.Timeout = Timeout;
                req.ReadWriteTimeout = Timeout;
                req.UserAgent = "NoahPlay";
                req.ContentType = "application/json";
                req.ServicePoint.Expect100Continue = false;
                req.Headers["apikey"] = PublicKey;
                req.Headers["Prefer"] = "return=minimal"; // o app nao tem permissao de ler de volta
                req.ContentLength = body.Length;
                using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                using (req.GetResponse()) { }
                File.Delete(file);
                return true;
            }
            catch (WebException ex)
            {
                var res = ex.Response as HttpWebResponse;
                int code = res != null ? (int)res.StatusCode : 0;
                if (res != null) res.Close();
                if (code == 409) { File.Delete(file); return true; } // ja tinha chegado antes
                if (code == 400 || code == 413 || code == 422)
                {
                    // o servidor nunca vai aceitar: sai da fila, mas fica no PC
                    Log.WriteLine("feedback recusado pelo servidor (" + code + ")");
                    string refused = Path.ChangeExtension(file, ".recusado");
                    if (File.Exists(refused)) File.Delete(refused);
                    File.Move(file, refused);
                    return false;
                }
                Log.Error("enviar feedback (" + code + ")", ex);
                return false;
            }
        }

        // ================= o que vai junto =================

        static string Clean(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in (text ?? "").Replace("\r\n", "\n").Trim())
                if (c >= ' ' || c == '\n') sb.Append(c);
            if (sb.Length > MaxText) sb.Length = char.IsHighSurrogate(sb[MaxText - 1]) ? MaxText - 1 : MaxText;
            return sb.ToString();
        }

        static string Version()
        {
            try { return File.GetLastWriteTime(typeof(Feedback).Assembly.Location).ToString("yyyy-MM-dd"); }
            catch { return ""; }
        }

        static string WindowsBuild()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    return "build " + Convert.ToString(k.GetValue("CurrentBuildNumber"));
            }
            catch { return ""; }
        }

        // numero sorteado neste PC: junta respostas da mesma instalacao sem saber de quem e
        static string InstallId()
        {
            Directory.CreateDirectory(Dir);
            string file = Path.Combine(Dir, "instalacao.txt");
            Guid id;
            if (File.Exists(file) && Guid.TryParse(File.ReadAllText(file).Trim(), out id)) return id.ToString();
            id = Guid.NewGuid();
            File.WriteAllText(file, id.ToString());
            return id.ToString();
        }
    }
}
