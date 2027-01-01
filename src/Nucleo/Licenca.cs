// ============================================================
//  NOAH PLAY - Noah Plus: chave do assinante e teste de 7 dias
//  O servidor confere a chave e devolve um comprovante assinado,
//  que vale neste computador ate a data escrita nele. Assim o
//  Plus funciona alguns dias sem internet, e mexer no arquivo
//  nao adianta. Uma chave vale em um computador por vez.
//  Servidor: servidor/002_licencas.sql e servidor/funcoes.
// ============================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NoahPlay
{
    public static class Licenca
    {
        const string Server = "https://garlvwwrwldncczipamu.supabase.co/functions/v1/licenca";
        // pagina de compra na Kiwify; vazia = a opcao de assinar nao aparece
        public const string PaginaDeCompra = "";
        // parte publica da chave que assina os comprovantes: pode ficar no codigo
        const string Modulo = "sRFKw1M-vG1Qz909UX6_QX-49_4W-l8-UZLKiGxcMLqJd9d2GbZff_EBDllKjJQlglCCzzDIGx5V41Dsq0A4zUTH0IUQmiojx-ens_e5j86gCM4rgSYjjiDErfdfjR9vtc9oF6okdc9b8ZKbyFgQ9Km88IVwxYHMbKPFxnEaoKp0xoKYByf8noR4Quw79BchUAX2afA1A50fn1Dtbg83_BFhSsdL-FeVpwFcwPJztCFanT76sBgiHYw5Hg9HbIxgRMcKTGzbL0_h6ls-fnUxhGAsCq_Y4wyzqk4LQb8MWYenmj2VU1Wa6A7cG2VQ-ViyO2PWbA_6Hi3PLEmZXCWhyw";
        const string Expoente = "AQAB";

        static readonly object Sync = new object();
        static string chave = "", token = "", tipo = "";
        static long ate, visto;

        public static string Chave { get { return chave; } }
        public static bool Plus { get { return tipo.Length > 0 && Agora() < ate && Agora() > visto - 86400; } } // relogio voltado nao estende
        public static bool EmTeste { get { return Plus && tipo == "teste"; } }
        public static int DiasDeTeste { get { return Math.Max(1, (int)Math.Ceiling((ate - Agora()) / 86400.0)); } }

        static string Arquivo
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "licenca.json"); }
        }

        static long Agora() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }

        public static void Carregar()
        {
            try
            {
                if (!File.Exists(Arquivo)) return;
                var d = Json.Obj(File.ReadAllText(Arquivo, Encoding.UTF8));
                chave = Json.S(d, "chave", "");
                long.TryParse(Json.S(d, "visto", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out visto);
                Aceitar(Json.S(d, "token", ""));
            }
            catch (Exception ex) { Log.Error("ler a licenca", ex); }
        }

        static void Guardar()
        {
            try
            {
                visto = Math.Max(visto, Agora());
                var d = new Dictionary<string, object>();
                d["chave"] = chave;
                d["token"] = token;
                d["visto"] = visto.ToString(CultureInfo.InvariantCulture);
                Directory.CreateDirectory(Path.GetDirectoryName(Arquivo));
                File.WriteAllText(Arquivo, Json.Stringify(d), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Error("guardar a licenca", ex); }
        }

        // so vale se a assinatura confere e o comprovante e deste computador
        static bool Aceitar(string novo)
        {
            string[] p = (novo ?? "").Split('|');
            long fim;
            if (p.Length != 5 || p[0] != "v1" || p[1] != Computador() || !long.TryParse(p[3], out fim)) return false;
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                using (var sha = new SHA256CryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    var key = new RSAParameters();
                    key.Modulus = Base64(Modulo);
                    key.Exponent = Base64(Expoente);
                    rsa.ImportParameters(key);
                    byte[] texto = Encoding.UTF8.GetBytes(p[0] + "|" + p[1] + "|" + p[2] + "|" + p[3]);
                    if (!rsa.VerifyData(texto, sha, Convert.FromBase64String(p[4]))) return false;
                }
            }
            catch (Exception ex) { Log.Error("conferir o comprovante", ex); return false; }
            token = novo; tipo = p[2]; ate = fim;
            return true;
        }

        static byte[] Base64(string s)
        {
            s = s.Replace('-', '+').Replace('_', '/');
            return Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '='));
        }

        // identifica o computador sem dizer qual e: muda se o Windows for reinstalado
        static string computador;
        static string Computador()
        {
            if (computador != null) return computador;
            string base_ = "";
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    if (k != null) base_ = Convert.ToString(k.GetValue("MachineGuid"));
            }
            catch (Exception ex) { Log.Error("identificar o computador", ex); }
            if (string.IsNullOrEmpty(base_)) base_ = Environment.MachineName;
            using (var sha = new SHA256CryptoServiceProvider())
            {
                var sb = new StringBuilder();
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes("NoahPlay|" + base_));
                for (int i = 0; i < 16; i++) sb.Append(h[i].ToString("x2"));
                return computador = sb.ToString();
            }
        }

        // ================= conversa com o servidor =================
        // Todas rodam fora da thread da tela. done recebe: "ok", um codigo de erro
        // do servidor ou "sem_internet"; dias so vem em "troca_cedo".

        public static void Ativar(string nova, Action<string, int> done) { Pedir("ativar", Limpar(nova), done); }
        public static void Trocar(string nova, Action<string, int> done) { Pedir("trocar", Limpar(nova), done); }
        public static void AtivarPorEmail(string email, Action<string, int> done) { Pedir("email", email.Trim(), done); }
        public static void Testar(Action<string, int> done) { Pedir("teste", "", done); }
        public static void Soltar(Action<string, int> done) { Pedir("soltar", chave, done); }

        public static string Limpar(string texto)
        {
            var sb = new StringBuilder();
            foreach (char c in (texto ?? "").ToUpperInvariant())
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-') sb.Append(c);
            return sb.ToString();
        }

        // ao abrir e de tempos em tempos: renova o comprovante ou tira o Plus que acabou
        public static void ConferirSempre(Action mudou)
        {
            var t = new Thread(delegate()
            {
                Thread.Sleep(8000);
                while (true)
                {
                    try
                    {
                        if (chave.Length > 0)
                        {
                            bool antes = Plus;
                            Falar("conferir", chave);
                            if (Plus != antes) mudou();
                        }
                        lock (Sync) if (chave.Length > 0 || token.Length > 0) Guardar(); // anota a hora vista
                    }
                    catch (Exception ex) { Log.Error("conferir a assinatura", ex); }
                    Thread.Sleep(TimeSpan.FromHours(3));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        static void Pedir(string acao, string qual, Action<string, int> done)
        {
            var t = new Thread(delegate()
            {
                int dias = 0;
                string r = "sem_internet";
                try { r = Falar(acao, qual, out dias); }
                catch (Exception ex) { Log.Error("Noah Plus: " + acao, ex); }
                done(r, dias);
            });
            t.IsBackground = true;
            t.Start();
        }

        static void Falar(string acao, string qual) { int dias; Falar(acao, qual, out dias); }

        static string Falar(string acao, string qual, out int dias)
        {
            dias = 0;
            var pedido = new Dictionary<string, object>();
            pedido["acao"] = acao;
            pedido["pc"] = Computador();
            if (qual.Length > 0) pedido[acao == "email" ? "email" : "chave"] = qual;
            byte[] corpo = Encoding.UTF8.GetBytes(Json.Stringify(pedido));
            Dictionary<string, object> r;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                var req = (HttpWebRequest)WebRequest.Create(Server);
                req.Method = "POST";
                req.Timeout = req.ReadWriteTimeout = 15000;
                req.UserAgent = "NoahPlay";
                req.ContentType = "application/json";
                req.ServicePoint.Expect100Continue = false;
                req.ContentLength = corpo.Length;
                using (Stream s = req.GetRequestStream()) s.Write(corpo, 0, corpo.Length);
                using (var res = req.GetResponse())
                using (var texto = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) r = Json.Obj(texto.ReadToEnd());
            }
            catch (WebException ex)
            {
                Log.Error("Noah Plus sem resposta", ex);
                return "sem_internet"; // o comprovante guardado continua valendo
            }
            lock (Sync)
            {
                string erro = Json.S(r, "erro", "");
                if (erro.Length > 0)
                {
                    dias = Json.I(r, "dias", 0);
                    // o servidor disse que esta chave ja nao vale aqui
                    if (qual == chave && chave.Length > 0 && (erro == "vencida" || erro == "outro_pc" || erro == "chave_errada"))
                    {
                        if (tipo == "plus") { token = tipo = ""; ate = 0; }
                        if (erro == "chave_errada") chave = "";
                        Guardar();
                    }
                    return erro;
                }
                if (acao == "soltar") { chave = token = tipo = ""; ate = 0; Guardar(); return "ok"; }
                if (!Aceitar(Json.S(r, "token", ""))) return "servidor";
                if (acao == "email") chave = Json.S(r, "chave", "");
                else if (qual.Length > 0) chave = qual;
                Guardar();
                return "ok";
            }
        }
    }
}
