// ============================================================
//  NOAH PLAY - pareamento da TV sem abrir a pagina do Sunshine
//  O Moonlight mostra um PIN; o Sunshine deste PC espera esse PIN.
//  O Noah entrega o numero pela API local do Sunshine (so 127.0.0.1),
//  com um usuario que ele mesmo cria. A senha fica cifrada para o
//  usuario do Windows (DPAPI).
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace NoahPlay
{
    static class SunshineApi
    {
        public enum State { Ok, Locked, Old, Offline, Refused }

        static string Base = "https://127.0.0.1:47990";
        static string LoginFile { get { return Path.Combine(Tv.Folder, "sunshine-acesso.dat"); } }
        public const string User = "noah";

        public static bool HasLogin { get { return LoadPassword() != null; } }

        public static string NewPassword()
        {
            var bytes = new byte[18];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).Replace('+', 'a').Replace('/', 'b'); // vai em linha de comando
        }

        public static void SaveLogin(string password)
        {
            try
            {
                Directory.CreateDirectory(Tv.Folder);
                File.WriteAllBytes(LoginFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) { Log.Error("guardar o acesso do Sunshine", ex); }
        }

        static string LoadPassword()
        {
            try
            {
                if (!File.Exists(LoginFile)) return null;
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(LoginFile), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) { Log.Error("ler o acesso do Sunshine", ex); return null; }
        }

        // Garante que o Noah consegue falar com o Sunshine. Sem senha nenhuma ainda, cria a dele.
        // Locked = o Sunshine ja tem uma senha que o Noah nao conhece.
        public static State Connect()
        {
            string saved = LoadPassword(), body;
            if (saved != null)
            {
                int code = Call("GET", "/api/pin", null, saved, out body);
                if (code == 200) return State.Ok;
                if (code == 404 || code == 405) return State.Old;
                if (code == 0) return State.Offline;
            }
            string password = saved ?? NewPassword();
            var d = new Dictionary<string, object>();
            d["newUsername"] = User;
            d["newPassword"] = password;
            d["confirmNewPassword"] = password;
            int set = Call("POST", "/api/password", Json.Stringify(d), null, out body);
            if (set == 0) return State.Offline;
            if (set != 200 || !Succeeded(body)) return State.Locked;
            SaveLogin(password);
            int check = Call("GET", "/api/pin", null, password, out body);
            return check == 404 || check == 405 ? State.Old : check == 200 ? State.Ok : State.Refused;
        }

        // pedidos de pareamento esperando o PIN (identificadores); vazio se nao ha
        public static List<string> Pending()
        {
            var ids = new List<string>();
            string saved = LoadPassword(), body;
            if (saved == null || Call("GET", "/api/pin", null, saved, out body) != 200) return ids;
            try
            {
                List<object> list = Json.GetList(Json.Obj(body), "pairings");
                if (list != null)
                    foreach (object o in list)
                    {
                        var p = o as Dictionary<string, object>;
                        string id = p == null ? "" : Json.S(p, "id", "");
                        if (id.Length > 0) ids.Add(id);
                    }
            }
            catch (Exception ex) { Log.Error("pedidos de pareamento", ex); }
            return ids;
        }

        public static State SendPin(string pin)
        {
            State state = Connect();
            if (state != State.Ok && state != State.Old) return state;
            var d = new Dictionary<string, object>();
            d["pin"] = pin;
            d["name"] = "TV";
            if (state == State.Ok)
            {
                List<string> ids = Pending();
                if (ids.Count == 0) return State.Refused;
                d["pairing_id"] = ids[ids.Count - 1]; // o pedido mais novo
            }
            string body;
            int code = Call("POST", "/api/pin", Json.Stringify(d), LoadPassword(), out body);
            if (code == 0) return State.Offline;
            if (code == 401) return State.Locked;
            return code == 200 && Succeeded(body) ? State.Ok : State.Refused;
        }

        // versoes antigas respondem "true" entre aspas
        static bool Succeeded(string body)
        {
            string b = body.Replace(" ", "").Replace("\n", "").Replace("\r", "");
            return b.Contains("\"status\":true") || b.Contains("\"status\":\"true\"");
        }

        // 0 = nao respondeu
        static int Call(string method, string path, string json, string password, out string body)
        {
            body = "";
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                var request = (HttpWebRequest)WebRequest.Create(Base + path);
                request.Method = method;
                request.Proxy = null;
                request.AllowAutoRedirect = false; // sem senha criada o Sunshine manda para /welcome
                request.Timeout = path == "/api/pin" && method == "POST" ? 20000 : 5000; // o PIN so responde quando a TV termina de parear
                // o certificado do Sunshine e feito por ele mesmo; so vale para este pedido, a este PC
                request.ServerCertificateValidationCallback = delegate { return true; };
                if (password != null)
                    request.Headers[HttpRequestHeader.Authorization] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(User + ":" + password));
                if (json != null)
                {
                    request.ContentType = "application/json";
                    byte[] data = Encoding.UTF8.GetBytes(json);
                    using (var s = request.GetRequestStream()) s.Write(data, 0, data.Length);
                }
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    body = reader.ReadToEnd();
                    return (int)response.StatusCode;
                }
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                return response == null ? 0 : (int)response.StatusCode;
            }
            catch (Exception ex) { Log.Error("falar com o Sunshine", ex); return 0; }
        }
    }
}
