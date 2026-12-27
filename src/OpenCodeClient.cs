// ============================================================
//  NOAH PLAY - conversa com o OpenCode que ja roda neste PC
//  Usa o servico local do OpenCode (mesma porta e senha que o
//  aplicativo dele usa). A conversa fica em uma sessao propria
//  do Noah Play, sem permissao para mexer em arquivos.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NoahPlay
{
    public class ChatReply
    {
        public bool Ok;
        public string Text = "";
        public string Error = "";
    }

    public class OpenCodeChat
    {
        const string ChatTitle = "Noah Play - Assistente";
        static readonly object Sync = new object();
        readonly object gate = new object();

        static string baseUrl = "";
        static string authHeader = "";
        static DateTime discoveredAt = DateTime.MinValue;

        string sessionId = "";

        public string SessionId
        {
            get { lock (gate) return sessionId ?? ""; }
            set { lock (gate) sessionId = value ?? ""; }
        }

        class HttpResult
        {
            public int Status;
            public string Body = "";
            public string NetError = "";
        }

        // ---------------- descoberta do servico local ----------------

        static string ServiceJsonPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "opencode", "service.json");
        }

        static string ReadPassword()
        {
            try
            {
                if (!File.Exists(ServiceJsonPath())) return "";
                Dictionary<string, object> d = Json.Obj(File.ReadAllText(ServiceJsonPath(), Encoding.UTF8));
                return Json.S(d, "password", "");
            }
            catch { return ""; }
        }

        static string FindCli()
        {
            try
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ai.opencode.desktop", "cli");
                if (!Directory.Exists(root)) return null;
                string[] dirs = Directory.GetDirectories(root);
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                for (int i = dirs.Length - 1; i >= 0; i--)
                {
                    string direct = Path.Combine(dirs[i], "opencode-cli.exe");
                    if (File.Exists(direct)) return direct;
                    try
                    {
                        string[] found = Directory.GetFiles(dirs[i], "opencode-cli.exe", SearchOption.AllDirectories);
                        if (found.Length > 0) return found[0];
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        static string AppDir()
        {
            try
            {
                string d = Path.GetDirectoryName(typeof(OpenCodeChat).Assembly.Location);
                if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) return d;
            }
            catch { }
            return Environment.CurrentDirectory;
        }

        static bool Discover()
        {
            try
            {
                string password = ReadPassword();
                if (password.Length == 0) return false;
                string url = "";
                string cli = FindCli();
                if (cli != null)
                {
                    try
                    {
                        var psi = new ProcessStartInfo(cli, "service status");
                        psi.UseShellExecute = false;
                        psi.RedirectStandardOutput = true;
                        psi.RedirectStandardError = true;
                        psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi))
                        {
                            string output = p.StandardOutput.ReadToEnd();
                            if (!p.WaitForExit(5000)) { try { p.Kill(); } catch { } }
                            Match m = Regex.Match(output ?? "", @"https?://[^\s""']+");
                            if (m.Success) url = m.Value;
                        }
                    }
                    catch { }
                }
                if (url.Length == 0) url = "http://127.0.0.1:4096";
                baseUrl = url.TrimEnd('/');
                authHeader = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("opencode:" + password));
                discoveredAt = DateTime.UtcNow;
                return true;
            }
            catch { return false; }
        }

        static void EnsureConnection(bool force)
        {
            lock (Sync)
            {
                if (!force && baseUrl.Length > 0 && authHeader.Length > 0 && (DateTime.UtcNow - discoveredAt).TotalSeconds < 120) return;
                if (force) discoveredAt = DateTime.MinValue;
                Discover();
            }
        }

        // ---------------- HTTP ----------------

        static HttpResult HttpOnce(string method, string path, string body, int timeoutMs)
        {
            var r = new HttpResult();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(baseUrl + path);
                req.Method = method;
                req.Proxy = null;
                req.KeepAlive = true;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.Accept = "application/json";
                req.Headers["Authorization"] = authHeader;
                if (body != null)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    req.ContentType = "application/json; charset=utf-8";
                    req.ContentLength = bytes.Length;
                    using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    r.Status = (int)resp.StatusCode;
                    r.Body = sr.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                try
                {
                    var resp = ex.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        r.Status = (int)resp.StatusCode;
                        using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) r.Body = sr.ReadToEnd();
                        resp.Close();
                    }
                    else r.NetError = ex.Status.ToString();
                }
                catch { r.NetError = "erro de rede"; }
            }
            catch (Exception ex) { r.NetError = ex.GetType().Name; }
            return r;
        }

        static HttpResult Http(string method, string path, string body, int timeoutMs)
        {
            EnsureConnection(false);
            if (baseUrl.Length == 0 || authHeader.Length == 0) return new HttpResult { NetError = "semServico" };
            HttpResult r = HttpOnce(method, path, body, timeoutMs);
            if (r.NetError.Length > 0)
            {
                // o aplicativo do OpenCode pode ter reaberto em outra porta: procura de novo e tenta uma vez
                EnsureConnection(true);
                if (baseUrl.Length > 0 && authHeader.Length > 0) r = HttpOnce(method, path, body, timeoutMs);
            }
            return r;
        }

        static long UnixMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        static string OfflineMessage()
        {
            return "Não consegui falar com o OpenCode. Confira se o aplicativo do OpenCode está aberto neste PC e tente de novo.";
        }

        static ChatReply Fail(string message)
        {
            return new ChatReply { Ok = false, Error = message ?? "Não consegui responder agora." };
        }

        static string WaitText(long retryAfterMs)
        {
            if (retryAfterMs <= 0) return "";
            long minutes = (long)Math.Ceiling(retryAfterMs / 60000.0);
            if (minutes < 1) minutes = 1;
            if (minutes >= 60) return (minutes / 60) + " h " + (minutes % 60) + " min";
            return minutes + " min";
        }

        static string FriendlyError(Dictionary<string, object> er)
        {
            if (er == null) return "O assistente não conseguiu responder agora. Tente de novo em instantes.";
            string type = Json.S(er, "type", "");
            string msg = Json.S(er, "message", "");
            int status = Json.I(er, "status", 0);
            long retry = Json.L(er, "retryAfterMs", 0);
            string low = (type + " " + msg).ToLowerInvariant();

            if (low.Contains("free-limit") || low.Contains("free usage limit") || low.Contains("freeusagelimit"))
            {
                string wait = WaitText(retry);
                return "O limite gratuito do modelo acabou por agora." +
                    (wait.Length > 0 ? " Ele deve liberar em cerca de " + wait + "." : "") +
                    " Para não esperar, conecte outra chave ou modelo no OpenCode.";
            }
            if (retry > 0 || status == 429)
            {
                string wait = WaitText(retry);
                return "O provedor de IA pediu uma pausa" + (wait.Length > 0 ? " de cerca de " + wait : "") + ". Tente de novo em instantes.";
            }
            if (low.Contains("auth") || low.Contains("api key") || low.Contains("apikey") || low.Contains("credential") ||
                low.Contains("unauthorized") || low.Contains("forbidden") || status == 401 || status == 403)
            {
                return "A chave do provedor de IA não foi aceita. Confira a chave no OpenCode e tente de novo.";
            }
            if (low.Contains("billing") || low.Contains("quota") || low.Contains("credit") || low.Contains("insufficient") || status == 402)
            {
                return "O provedor de IA pediu créditos ou cota. Confira sua conta do provedor no OpenCode.";
            }
            if (msg.Length > 0)
            {
                string clean = msg.Length > 180 ? msg.Substring(0, 177) + "..." : msg;
                return "O assistente não conseguiu responder: " + clean;
            }
            return "O assistente não conseguiu responder agora. Tente de novo em instantes.";
        }

        static string FriendlyHttp(HttpResult r)
        {
            if (r == null || r.Status == 0) return OfflineMessage();
            if (r.Status == 401) return "O OpenCode recusou a conexão. Feche e abra o aplicativo do OpenCode e tente de novo.";
            Dictionary<string, object> root = Json.Obj(r.Body ?? "");
            if (root != null)
            {
                Dictionary<string, object> er = Json.GetDict(root, "error");
                if (er != null && (er.ContainsKey("message") || er.ContainsKey("type"))) return FriendlyError(er);
                Dictionary<string, object> data = Json.GetDict(root, "data");
                er = Json.GetDict(data, "error");
                if (er != null) return FriendlyError(er);
                string msg = Json.S(root, "message", "");
                if (msg.Length > 0)
                {
                    string clean = msg.Length > 180 ? msg.Substring(0, 177) + "..." : msg;
                    return "O OpenCode respondeu com erro: " + clean;
                }
            }
            return "O OpenCode respondeu com erro (" + r.Status + "). Tente de novo em instantes.";
        }

        static string AssistantText(Dictionary<string, object> m)
        {
            if (m == null) return "";
            List<object> parts = Json.GetList(m, "content");
            if (parts == null) return Json.S(m, "text", "").Trim();
            var sb = new StringBuilder();
            foreach (object p in parts)
            {
                var d = p as Dictionary<string, object>;
                if (d == null) continue;
                if (Json.S(d, "type", "") == "text") sb.Append(Json.S(d, "text", ""));
            }
            return sb.ToString().Trim();
        }

        static long MessageCreated(Dictionary<string, object> m)
        {
            return Json.L(Json.GetDict(m, "time"), "created", 0);
        }

        // ---------------- sessao e envio ----------------

        static Dictionary<string, object> DenyAll()
        {
            var rule = new Dictionary<string, object>();
            rule["action"] = "*";
            rule["resource"] = "*";
            rule["effect"] = "deny";
            return rule;
        }

        // garante uma sessao propria do Noah Play; devolve null quando esta pronta
        public string EnsureSession()
        {
            lock (gate)
            {
                string sid = sessionId ?? "";
                if (sid.Length > 0)
                {
                    HttpResult check = Http("GET", "/api/session/" + Uri.EscapeDataString(sid), null, 8000);
                    if (check.Status == 200) return null;
                    if (check.Status == 404) sessionId = "";
                    else if (check.Status == 0) return OfflineMessage();
                }

                // usa o mesmo agente/modelo que o OpenCode esta usando agora
                string agent = "";
                Dictionary<string, object> model = null;
                HttpResult lr = Http("GET", "/api/session?limit=10", null, 8000);
                if (lr.NetError.Length > 0) return OfflineMessage();
                if (lr.Status == 200)
                {
                    var arr = Json.GetList(Json.Obj(lr.Body), "data");
                    if (arr != null)
                    {
                        foreach (object o in arr)
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            string a = Json.S(d, "agent", "");
                            Dictionary<string, object> md = Json.GetDict(d, "model");
                            string mid = Json.S(md, "id", "");
                            string prov = Json.S(md, "providerID", "");
                            if (a.Length == 0 || mid.Length == 0 || prov.Length == 0) continue;
                            agent = a;
                            model = new Dictionary<string, object>();
                            model["id"] = mid;
                            model["providerID"] = prov;
                            string variant = Json.S(md, "variant", "");
                            if (variant.Length > 0) model["variant"] = variant;
                            break;
                        }
                    }
                }

                var body = new Dictionary<string, object>();
                body["title"] = ChatTitle;
                var loc = new Dictionary<string, object>();
                loc["directory"] = AppDir();
                body["location"] = loc;
                var perms = new List<object>();
                perms.Add(DenyAll());
                body["permissions"] = perms;
                if (agent.Length > 0) body["agent"] = agent;
                if (model != null) body["model"] = model;

                HttpResult cr = Http("POST", "/api/session", Json.Stringify(body), 12000);
                if (cr.NetError.Length > 0) return OfflineMessage();
                if (cr.Status != 200 && cr.Status != 201) return FriendlyHttp(cr);
                Dictionary<string, object> data = Json.GetDict(Json.Obj(cr.Body), "data");
                string id = Json.S(data, "id", "");
                if (id.Length == 0) return "Não consegui abrir uma conversa nova com o OpenCode.";
                sessionId = id;
                return null;
            }
        }

        static string PromptBody(string text)
        {
            var d = new Dictionary<string, object>();
            d["text"] = text ?? "";
            return Json.Stringify(d);
        }

        // envia a pergunta e acompanha a resposta ate terminar
        // onPartial recebe o texto enquanto chega; onSession recebe o id da sessao usada
        public ChatReply Send(string prompt, Action<string> onPartial, Action<string> onSession)
        {
            string err = EnsureSession();
            if (err != null) return Fail(err);
            string sid = SessionId;
            if (onSession != null) onSession(sid);

            HttpResult pr = Http("POST", "/api/session/" + Uri.EscapeDataString(sid) + "/prompt", PromptBody(prompt), 20000);
            if (pr.Status == 404)
            {
                // a sessao pode ter sido apagada: cria outra e tenta uma vez
                SessionId = "";
                err = EnsureSession();
                if (err != null) return Fail(err);
                sid = SessionId;
                if (onSession != null) onSession(sid);
                pr = Http("POST", "/api/session/" + Uri.EscapeDataString(sid) + "/prompt", PromptBody(prompt), 20000);
            }
            if (pr.NetError.Length > 0) return Fail(OfflineMessage());
            if (pr.Status != 200 && pr.Status != 201 && pr.Status != 202) return Fail(FriendlyHttp(pr));

            long userCreated = 0;
            Dictionary<string, object> pdata = Json.GetDict(Json.Obj(pr.Body), "data");
            if (pdata != null) userCreated = Json.L(Json.GetDict(pdata, "time"), "created", 0);
            if (userCreated <= 0) userCreated = UnixMs() - 500;

            string last = "";
            Stopwatch sw = Stopwatch.StartNew();
            int glitches = 0;
            while (sw.ElapsedMilliseconds < 150000)
            {
                Thread.Sleep(220);
                HttpResult mr = Http("GET", "/api/session/" + Uri.EscapeDataString(sid) + "/message?limit=30", null, 12000);
                if (mr.NetError.Length > 0)
                {
                    if (++glitches >= 6) return Fail(OfflineMessage());
                    continue;
                }
                if (mr.Status != 200)
                {
                    if (++glitches >= 6) return Fail(FriendlyHttp(mr));
                    continue;
                }
                glitches = 0;

                List<object> msgs = Json.GetList(Json.Obj(mr.Body), "data");
                if (msgs == null) continue;
                Dictionary<string, object> assistant = null;
                long aTime = 0;
                Dictionary<string, object> idle = null;
                long iTime = 0;
                foreach (object o in msgs)
                {
                    var m = o as Dictionary<string, object>;
                    if (m == null) continue;
                    string type = Json.S(m, "type", "");
                    long created = MessageCreated(m);
                    if (type == "assistant" && created >= userCreated)
                    {
                        if (assistant == null || created > aTime) { assistant = m; aTime = created; }
                    }
                    else if (type == "idle" && created > userCreated)
                    {
                        if (idle == null || created > iTime) { idle = m; iTime = created; }
                    }
                }

                if (assistant != null)
                {
                    string text = AssistantText(assistant);
                    string finish = Json.S(assistant, "finish", "");
                    if (text.Length > 0 && text != last)
                    {
                        last = text;
                        if (onPartial != null) onPartial(text);
                    }
                    if (finish == "error")
                    {
                        if (last.Length > 0) return new ChatReply { Ok = true, Text = last };
                        return Fail(FriendlyError(Json.GetDict(assistant, "error")));
                    }
                    if (finish.Length > 0 && finish != "tool-calls")
                    {
                        if (text.Length > 0) return new ChatReply { Ok = true, Text = text };
                        // terminou sem texto: espera o aviso de idle para explicar
                    }
                }

                if (idle != null)
                {
                    string outcome = Json.S(idle, "outcome", "");
                    Dictionary<string, object> ie = Json.GetDict(idle, "error");
                    if (ie != null || outcome == "failed" || outcome == "error") return Fail(FriendlyError(ie));
                    if (last.Length > 0) return new ChatReply { Ok = true, Text = last };
                    if (assistant != null)
                    {
                        string text = AssistantText(assistant);
                        if (text.Length > 0) return new ChatReply { Ok = true, Text = text };
                    }
                    return Fail("O assistente terminou sem responder. Tente de novo.");
                }
            }
            return Fail("A resposta demorou demais e não veio. Tente de novo em instantes.");
        }
    }
}
