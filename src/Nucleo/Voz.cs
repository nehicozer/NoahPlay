// ============================================================
//  NOAH PLAY - pedidos de voz da Alexa
//  Alexa -> servidor (servidor/alexa e servidor/002_voz.sql) -> aqui.
//  O ajudante e o proprio Noah aberto com --ouvir, sem janela: comeca com
//  o Windows e pergunta ao servidor a cada 3 segundos se ha um pedido.
//  E sempre o PC que pergunta; nada entra pela internet. O servidor so
//  pode pedir duas coisas: abrir o Noah ou um jogo que ja esta na biblioteca.
//
//  Ligada = existe voz-chave.txt em %APPDATA%\NoahPlay.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NoahPlay
{
    public static class Voz
    {
        public const string ListenArg = "--ouvir", StopArg = "--parar-voz", RemoveArg = "--remover-voz";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "NoahPlayVoz";
        const string AliveName = @"Local\NoahPlay.Voz", StopName = @"Local\NoahPlay.VozParar";
        const int AskEveryMs = 3000, RequestLifeSeconds = 120;

        static string KeyFile { get { return Path.Combine(Tv.Folder, "voz-chave.txt"); } }
        static string PairedFile { get { return Path.Combine(Tv.Folder, "voz-ligada.txt"); } }
        static string RequestFile { get { return Path.Combine(Tv.Folder, "voz-pedido.txt"); } }
        static string PlayingFile { get { return Path.Combine(Tv.Folder, "voz-jogando.txt"); } }
        static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        // ================= ligar e desligar (Configuracoes) =================

        public static bool On { get { return File.Exists(KeyFile); } }
        public static bool Paired { get { return File.Exists(PairedFile); } }

        // Liga a voz neste PC e devolve o codigo de 6 numeros para dizer a Alexa. Fora da thread da tela.
        public static string TurnOn()
        {
            Directory.CreateDirectory(Tv.Folder);
            string key = On ? File.ReadAllText(KeyFile).Trim() : NewKey();
            var d = new Dictionary<string, object>();
            d["chave"] = key;
            string code = Json.Parse(Call("voz_codigo", d)) as string;
            if (string.IsNullOrEmpty(code)) throw new InvalidDataException("o servidor nao mandou o codigo");
            File.WriteAllText(KeyFile, key); // so depois de o servidor aceitar
            StartHelper();
            return code;
        }

        public static void TurnOff()
        {
            string key = On ? File.ReadAllText(KeyFile).Trim() : "";
            RemoveHelper();
            File.Delete(KeyFile);
            File.Delete(PairedFile);
            if (key.Length == 0) return;
            var d = new Dictionary<string, object>();
            d["chave"] = key;
            try { Call("voz_desligar", d); }
            catch (WebException ex) { Log.Error("avisar o servidor que a voz foi desligada", ex); } // sem a chave, o PC ja nao ouve
        }

        static string NewKey()
        {
            var b = new byte[32];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        // ================= o ajudante =================

        // Ao abrir o Noah: garante que o ajudante esta de pe e e desta copia do programa.
        public static void StartHelper()
        {
            try
            {
                if (!On) return;
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue(RunName, "\"" + Self + "\" " + ListenArg);
                if (Exists(AliveName)) return;
                var psi = new ProcessStartInfo(Self, ListenArg);
                psi.WorkingDirectory = Path.GetDirectoryName(Self);
                psi.UseShellExecute = false;
                using (Process.Start(psi)) { }
            }
            catch (Exception ex) { Log.Error("abrir o ajudante da voz", ex); }
        }

        // Fecha o ajudante e espera ele sair, para o instalador poder trocar o programa.
        public static void StopHelper()
        {
            try { using (var e = EventWaitHandle.OpenExisting(StopName)) e.Set(); }
            catch (WaitHandleCannotBeOpenedException) { return; }
            for (int i = 0; i < 40 && Exists(AliveName); i++) Thread.Sleep(250);
        }

        public static void RemoveHelper()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(RunName, false); }
            catch (Exception ex) { Log.Error("tirar o ajudante da voz do Windows", ex); }
            StopHelper();
        }

        static bool Exists(string mutex)
        {
            try { Mutex.OpenExisting(mutex).Close(); return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
        }

        static string Stamp()
        {
            var f = new FileInfo(Self);
            return f.Exists ? f.Length + "|" + f.LastWriteTimeUtc.Ticks : "";
        }

        public static void Listen()
        {
            bool first;
            using (var alive = new Mutex(false, AliveName, out first))
            {
                if (!first) return;
                using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName))
                {
                    string version = Stamp();
                    int wait = AskEveryMs;
                    bool failing = false;
                    // o programa mudou (atualizacao): sai, e o Noah novo abre um ajudante novo
                    while (On && Stamp() == version)
                    {
                        try
                        {
                            wait = Ask() ? AskEveryMs : 60000;
                            failing = false;
                        }
                        catch (Exception ex)
                        {
                            if (!failing) Log.Error("ouvir os pedidos da Alexa (continuo tentando)", ex);
                            failing = true;
                            wait = Math.Min(wait * 2, 60000);
                        }
                        if (stop.WaitOne(wait)) return;
                    }
                }
            }
        }

        // false = o servidor nao conhece este PC
        static bool Ask()
        {
            var d = new Dictionary<string, object>();
            string key = File.ReadAllText(KeyFile).Trim();
            d["chave"] = key;
            var r = Json.Obj(Call("voz_buscar", d));
            bool paired = r.ContainsKey("ligado") && r["ligado"] is bool && (bool)r["ligado"];
            if (paired != Paired) { if (paired) File.WriteAllText(PairedFile, ""); else File.Delete(PairedFile); }
            if (!r.ContainsKey("registrado") || !(r["registrado"] is bool) || !(bool)r["registrado"]) return false;
            if (!r.ContainsKey("pedido") || r["pedido"] == null) return true;

            string action = Json.S(r, "acao", ""), id = "", title = "", answer = "ok";
            if (action != "abrir" && action != "jogo") return true;
            string playing = Playing();
            if (action == "jogo")
            {
                Game g = Find(AppConfig.Load(), Json.S(r, "jogo", ""));
                if (g == null) answer = "nao_achei";
                else
                {
                    id = g.Id; title = g.Title;
                    if (playing != null && playing.Split('\n')[0] != id) { answer = "ocupado"; title = playing.Substring(playing.IndexOf('\n') + 1); }
                }
            }
            d["pedido"] = r["pedido"];
            d["resposta"] = answer;
            d["titulo"] = title;
            // primeiro a resposta: a Alexa esta esperando para falar
            try { Call("voz_responder", d); } catch (WebException ex) { Log.Error("responder a Alexa", ex); }
            Log.WriteLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] [Voz] " + action + " " + title + " -> " + answer);
            if (answer != "ok") return true;

            if (id.Length > 0) File.WriteAllText(RequestFile, DateTime.UtcNow.Ticks + "\n" + id);
            // pela TV, quem abre o Noah e a transmissao; sem TV pronta, abre aqui no PC
            if (FireTv.OpenNoah()) return true;
            var psi = new ProcessStartInfo(Self);
            psi.WorkingDirectory = Path.GetDirectoryName(Self);
            psi.UseShellExecute = false;
            using (Process.Start(psi)) { }
            return true;
        }

        // ================= do lado da janela do Noah =================

        // O jogo pedido por voz, uma vez so. null = nenhum, ou velho demais.
        public static string TakeRequest()
        {
            try
            {
                if (!File.Exists(RequestFile)) return null;
                string[] p = File.ReadAllText(RequestFile).Split('\n');
                File.Delete(RequestFile);
                long at;
                if (p.Length < 2 || !long.TryParse(p[0], out at)) return null;
                double age = (DateTime.UtcNow - new DateTime(at, DateTimeKind.Utc)).TotalSeconds;
                return age >= -5 && age < RequestLifeSeconds ? p[1] : null;
            }
            catch (Exception ex) { Log.Error("ler o pedido de voz", ex); return null; }
        }

        static string told = "";

        // Conta ao ajudante qual jogo esta aberto, para a Alexa nao prometer abrir outro por cima.
        public static void NowPlaying(Game g)
        {
            string text = g == null ? "" : g.Id + "\n" + g.Title;
            if (text == told) return;
            told = text;
            try { if (g == null) File.Delete(PlayingFile); else if (On) File.WriteAllText(PlayingFile, text); }
            catch (Exception ex) { Log.Error("anotar o jogo aberto", ex); }
        }

        static string Playing()
        {
            if (!Tv.IsOpen() || !File.Exists(PlayingFile)) return null; // o arquivo pode ter sobrado de uma queda
            string text = File.ReadAllText(PlayingFile);
            return text.IndexOf('\n') > 0 ? text : null;
        }

        // ================= achar o jogo pelo nome falado =================

        static Game Find(AppConfig config, string spoken)
        {
            Game best = null;
            double top = 0;
            long last = 0;
            foreach (Game g in config.LoadCache())
            {
                double s = Score(spoken, g.Title);
                long played;
                config.LastPlayed.TryGetValue(g.Id, out played);
                if (s < 0.6 || s < top || (s == top && played <= last && best != null)) continue;
                best = g; top = s; last = played;
            }
            return best;
        }

        static readonly Dictionary<string, string> Same = new Dictionary<string, string> {
            { "gta", "grand theft auto" }, { "cs", "counter strike" }, { "lol", "league of legends" }, { "fifa", "fc" }, { "pvz", "plants vs zombies" },
            { "cod", "call of duty" }, { "pubg", "pubg battlegrounds" }, { "versus", "vs" }, { "contra", "vs" }, { "and", "e" },
            { "ii", "2" }, { "iii", "3" }, { "iv", "4" }, { "v", "5" }, { "vi", "6" }, { "vii", "7" }, { "viii", "8" }, { "ix", "9" },
            { "um", "1" }, { "dois", "2" }, { "duas", "2" }, { "tres", "3" }, { "quatro", "4" }, { "cinco", "5" }, { "seis", "6" }, { "sete", "7" },
            { "oito", "8" }, { "nove", "9" }, { "dez", "10" }, { "onze", "11" }, { "doze", "12" }, { "treze", "13" }, { "quatorze", "14" },
            { "catorze", "14" }, { "quinze", "15" }, { "dezesseis", "16" }, { "dezessete", "17" }, { "dezoito", "18" }, { "dezenove", "19" }
        };
        static readonly string[] Tens = { "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa" };
        static readonly HashSet<string> Small = new HashSet<string> { "o", "a", "os", "as", "e", "de", "do", "da", "the", "of", "jogo" };

        // "Cêésse dois" nao da para adivinhar, mas "C. S. 2", "gta cinco" e "fc vinte e seis" sim.
        internal static List<string> Words(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\'' || c == '’') continue;
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
                // "ea26" -> "ea 26"
                if (ok && sb.Length > 0 && sb[sb.Length - 1] != ' ' && char.IsDigit(c) != char.IsDigit(sb[sb.Length - 1])) sb.Append(' ');
                sb.Append(ok ? c : ' ');
            }
            string[] raw = sb.ToString().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new List<string>();
            for (int i = 0; i < raw.Length; i++)
            {
                string w = raw[i];
                // letras soletradas: "f c" -> "fc" ("e" sozinho e a conjuncao)
                while (w.Length < 4 && raw[i].Length == 1 && w != "e" && i + 1 < raw.Length && raw[i + 1].Length == 1 && char.IsLetter(raw[i][0]) && char.IsLetter(raw[i + 1][0])) w += raw[++i];
                int ten = Array.IndexOf(Tens, w);
                if (ten >= 0)
                {
                    int n = (ten + 2) * 10;
                    string unit;
                    if (i + 2 < raw.Length && raw[i + 1] == "e" && Same.TryGetValue(raw[i + 2], out unit) && unit.Length == 1 && char.IsDigit(unit[0])) { n += unit[0] - '0'; i += 2; }
                    w = n.ToString();
                }
                string other;
                if (Same.TryGetValue(w, out other)) w = other;
                foreach (string part in w.Split(' ')) if (!Small.Contains(part)) list.Add(part);
            }
            return list;
        }

        // 0 = nada a ver; 1 = igual. O que foi falado pesa mais que o resto do titulo ("fc 26" acha "EA SPORTS FC 26").
        internal static double Score(string spoken, string title)
        {
            List<string> a = Words(spoken), b = Words(title);
            if (a.Count == 0 || b.Count == 0) return 0;
            if (string.Concat(a) == string.Concat(b)) return 1;
            double said = 0, hit = 0;
            int used = 0;
            var left = new List<string>(b);
            foreach (string w in a)
            {
                double weight = char.IsDigit(w[0]) ? 3 : w.Length;
                said += weight;
                int at = left.FindIndex(delegate(string x) { return Alike(w, x); });
                if (at < 0) continue;
                left.RemoveAt(at);
                hit += weight;
                used++;
            }
            // numero diferente e outro jogo da serie: "Forza 4" nao pode abrir "Forza 5"
            bool onlyNumbers = true;
            foreach (string w in a)
            {
                if (!char.IsDigit(w[0])) onlyNumbers = false;
                else if (!b.Contains(w)) return 0;
            }
            if (onlyNumbers) return 0;
            return hit / said * (0.8 + 0.19 * used / b.Count);
        }

        static bool Alike(string a, string b)
        {
            if (a == b) return true;
            if (char.IsDigit(a[0]) || char.IsDigit(b[0]) || Math.Min(a.Length, b.Length) < 4) return false;
            // a Alexa escreve nomes em ingles do jeito que ouviu: aceita poucas letras trocadas
            var row = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) row[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int corner = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int up = row[j];
                    row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1));
                    corner = up;
                }
            }
            return row[b.Length] <= Math.Max(a.Length, b.Length) / (Math.Min(a.Length, b.Length) < 6 ? 4 : 3);
        }

        // ================= servidor =================

        static string Call(string function, Dictionary<string, object> args)
        {
            byte[] body = Encoding.UTF8.GetBytes(Json.Stringify(args));
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(Feedback.Server + "/rest/v1/rpc/" + function);
            req.Method = "POST";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            req.UserAgent = "NoahPlay";
            req.ContentType = "application/json";
            req.ServicePoint.Expect100Continue = false;
            req.Headers["apikey"] = Feedback.PublicKey;
            req.ContentLength = body.Length;
            using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            using (var res = req.GetResponse())
            using (var r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                return r.ReadToEnd();
        }
    }
}
