// ============================================================
//  NOAH PLAY - aviso no Fire TV
//  Ao abrir o Noah, a TV mostra um aviso: OK no controle remoto vai
//  direto para o Moonlight. O Noah tambem fica na tela inicial da TV: abrir
//  por la comeca a transmissao e acorda o PC suspenso, sem ninguem ir ate ele.
//
//  O PC fala com o aparelho pela Depuracao ADB, que a pessoa liga nas
//  opcoes do desenvolvedor e autoriza uma vez na TV (F7). Os dois
//  aplicativos da TV (fonte em ferramentas/tv) vao dentro do Noah: o F7
//  instala, e depois cada abertura do Noah troca os que estiverem velhos.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NoahPlay
{
    public static class FireTv
    {
        public const int Ready = 0, NotFound = 1, Denied = 2, NoMoonlight = 3, Failed = 4;

        const int Port = 5555, ScanWaitMs = 1500;
        const int ApkVersion = 3; // o versionCode dos dois AndroidManifest.xml
        const string Package = "com.noahplay.tv", PadPackage = "com.noahplay.tv.controle", RemoteApk = "/data/local/tmp/noah-tv.apk";
        static readonly object sync = new object();

        static string AddressFile { get { return Path.Combine(Tv.Folder, "tv-endereco.txt"); } }
        static string KeyFile { get { return Path.Combine(Tv.Folder, "tv-chave.xml"); } }

        // ================= F7: ligar este PC a TV =================

        // Moonlight oficial (github.com/moonlight-stream), em versao fixa e conferida
        const string MoonlightUrl = "https://github.com/moonlight-stream/moonlight-android/releases/download/v12.2/app-nonRoot-release.apk",
            MoonlightSha256 = "a871f6190365386ef3ac5722a016d4da015ee1555631ec257f6e5dc3f4a45fe0";

        // asking = chamado quando a TV esta mostrando a pergunta de autorizacao; step = o que esta sendo feito
        public static int Setup(string pcId, string appId, bool padStart, Action asking, Action<string> step)
        {
            bool denied = false, noMoonlight = false;
            var bare = new List<string>(); // TVs autorizadas ainda sem o Moonlight
            List<string> found = Candidates();
            foreach (string ip in found)
            {
                try
                {
                    using (Adb tv = Adb.Connect(ip, Port, LoadKey(true), asking))
                    {
                        if (tv == null) { denied = true; continue; }
                        if (!HasMoonlight(tv))
                        {
                            // so TV: um celular com a depuracao ligada nao recebe nada
                            if (tv.Shell("pm list features").IndexOf("android.software.leanback", StringComparison.Ordinal) >= 0) bare.Add(ip);
                            continue;
                        }
                        return Finish(tv, ip, pcId, appId, padStart, step);
                    }
                }
                catch (Exception ex) { Log.Error("ligar a TV", ex); }
            }
            foreach (string ip in bare)
            {
                try
                {
                    using (Adb tv = Adb.Connect(ip, Port, LoadKey(true), null))
                    {
                        if (tv == null) continue;
                        noMoonlight = true;
                        if (!InstallMoonlight(tv, step)) continue;
                        return Finish(tv, ip, pcId, appId, padStart, step);
                    }
                }
                catch (Exception ex) { Log.Error("instalar o Moonlight na TV", ex); noMoonlight = true; }
            }
            return noMoonlight ? NoMoonlight : denied ? Denied : NotFound;
        }

        static bool HasMoonlight(Adb tv) { return tv.Shell("pm path com.limelight").IndexOf("package:", StringComparison.Ordinal) >= 0; }

        static int Finish(Adb tv, string ip, string pcId, string appId, bool padStart, Action<string> step)
        {
            step("Instalando o atalho do Noah na TV...");
            if (!Prepare(tv, pcId, appId, padStart)) return Failed;
            File.WriteAllText(AddressFile, ip);
            return Ready;
        }

        static bool InstallMoonlight(Adb tv, Action<string> step)
        {
            string file = Path.Combine(Tv.Folder, "moonlight.apk");
            try
            {
                step("Baixando o Moonlight...");
                Directory.CreateDirectory(Tv.Folder);
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                using (var web = new WebClient())
                {
                    web.Headers[HttpRequestHeader.UserAgent] = "NoahPlay";
                    web.DownloadFile(MoonlightUrl, file);
                }
                byte[] apk = File.ReadAllBytes(file);
                using (var sha = SHA256.Create())
                    if (BitConverter.ToString(sha.ComputeHash(apk)).Replace("-", "").ToLowerInvariant() != MoonlightSha256)
                    {
                        Log.WriteLine("[TV] o Moonlight baixado nao e o esperado; nao foi instalado");
                        return false;
                    }
                step("Instalando o Moonlight na TV. Leva um minuto ou dois...");
                return InstallApk(tv, "com.limelight", apk);
            }
            finally { try { File.Delete(file); } catch { } }
        }

        // abre o Moonlight na TV, para a pessoa so escolher o PC
        public static void OpenMoonlight()
        {
            try { lock (sync) Reach(delegate(string ip, RSACryptoServiceProvider key)
            {
                if (!IsOpen(ip)) return false;
                using (Adb tv = Adb.Connect(ip, Port, key, null))
                {
                    if (tv == null) return false;
                    tv.Shell("am start -n com.limelight/.PcView");
                    return true;
                }
            }); }
            catch (Exception ex) { Log.Error("abrir o Moonlight na TV", ex); }
        }

        // Deixa a TV em dia: aplicativos na versao certa e o endereco deste PC guardado neles.
        // false = o aplicativo principal nao entrou; sem o do controle, o resto funciona.
        static bool Prepare(Adb tv, string pcId, string appId, bool padStart)
        {
            if (!UpToDate(tv, Package) && !Install(tv, Package, "noah_tv.apk")) return false;
            string saved = tv.Shell(SaveCommand(pcId, appId, tv.LocalAddress, Mac(tv.LocalAddress)));
            if (saved.IndexOf("guardado", StringComparison.Ordinal) < 0) Log.WriteLine("[TV] o endereco do PC nao foi guardado: " + saved.Trim());

            if (!padStart)
            {
                if (tv.Shell("pm path " + PadPackage).IndexOf("package:", StringComparison.Ordinal) >= 0) tv.Shell("pm uninstall " + PadPackage);
                return true;
            }
            if (!UpToDate(tv, PadPackage) && !Install(tv, PadPackage, "noah_controle.apk")) return true;
            // aparecer com a TV em outra tela, e saber se ja ha um jogo sendo transmitido
            tv.Shell("appops set " + PadPackage + " SYSTEM_ALERT_WINDOW allow");
            tv.Shell("appops set " + PadPackage + " GET_USAGE_STATS allow");
            string ready = tv.Shell("am broadcast -f 32 -n " + PadPackage + "/.Acordar"); // 32: tambem se nunca foi aberto
            if (ready.IndexOf("pronto", StringComparison.Ordinal) < 0) Log.WriteLine("[TV] abrir ao ligar o controle nao ficou pronto: " + ready.Trim());
            return true;
        }

        static bool UpToDate(Adb tv, string package)
        {
            Match m = Regex.Match(tv.Shell("dumpsys package " + package + " | grep versionCode="), @"versionCode=(\d+)");
            return m.Success && int.Parse(m.Groups[1].Value) >= ApkVersion;
        }

        internal static string SaveCommand(string pcId, string appId, string ip, string mac)
        {
            string command = "am broadcast -f 32 -n " + Package + "/.Guardar" + Target(pcId, appId) + " --es ip " + ip;
            // o nome aparece na TV quando ha mais de um PC em casa
            command += " --es nome '" + Regex.Replace(Environment.MachineName, @"[^\w .-]", "") + "'";
            return mac == "" ? command : command + " --es mac " + mac;
        }

        // endereco fisico da placa que fala com a TV, para ela poder acordar o PC
        static string Mac(string ip)
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                foreach (UnicastIPAddressInformation a in nic.GetIPProperties().UnicastAddresses)
                    if (a.Address.ToString() == ip)
                    {
                        byte[] b = nic.GetPhysicalAddress().GetAddressBytes();
                        return b.Length == 6 ? BitConverter.ToString(b).Replace('-', ':') : "";
                    }
            return "";
        }

        static bool Install(Adb tv, string package, string resource)
        {
            byte[] apk;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using (var m = new MemoryStream()) { s.CopyTo(m); apk = m.ToArray(); }
            return InstallApk(tv, package, apk);
        }

        static bool InstallApk(Adb tv, string package, byte[] apk)
        {
            tv.Patient(); // o Fire TV demora a instalar um arquivo grande
            tv.Push(apk, RemoteApk);
            string result = tv.Shell("pm install -r " + RemoteApk);
            if (result.IndexOf("INSTALL_FAILED_UPDATE_INCOMPATIBLE", StringComparison.Ordinal) >= 0)
            {
                // assinado com outra chave: troca o antigo pelo novo
                tv.Shell("pm uninstall " + package);
                result = tv.Shell("pm install -r " + RemoteApk);
            }
            tv.Shell("rm " + RemoteApk);
            bool ok = result.IndexOf("Success", StringComparison.Ordinal) >= 0;
            if (!ok) Log.WriteLine("[TV] " + package + " nao foi instalado: " + result.Trim());
            return ok;
        }

        // ================= aviso ao abrir =================

        // So faz algo depois do F7, e nunca faz a TV perguntar nada.
        // show = false: so deixa a TV em dia (o Noah ja esta sendo visto nela, ou so mudou um ajuste).
        public static void Notify(string pcId, string appId, bool padStart, bool show)
        {
            lock (sync) Reach(delegate(string ip, RSACryptoServiceProvider key) { return TryNotify(ip, key, pcId, appId, padStart, show); });
        }

        static void Reach(Func<string, RSACryptoServiceProvider, bool> visit)
        {
            if (!File.Exists(AddressFile)) return;
            RSACryptoServiceProvider key = LoadKey(false);
            if (key == null) return;
            string saved = File.ReadAllText(AddressFile).Trim();
            if (visit(saved, key)) return;
            if (!SameNetwork(saved)) return; // fora de casa: nao sai procurando aparelhos na rede dos outros
            foreach (string ip in Scan()) // o roteador pode ter trocado o endereco
            {
                if (ip == saved || !visit(ip, key)) continue;
                File.WriteAllText(AddressFile, ip);
                return;
            }
        }

        // true = achou a TV autorizada (mesmo que ela esteja dormindo)
        static bool TryNotify(string ip, RSACryptoServiceProvider key, string pcId, string appId, bool padStart, bool show)
        {
            if (!IsOpen(ip)) return false;
            try
            {
                using (Adb tv = Adb.Connect(ip, Port, key, null))
                {
                    if (tv == null) return false;
                    bool installed = Prepare(tv, pcId, appId, padStart);
                    if (!show || !installed) return true;
                    string power = tv.Shell("dumpsys power | grep mWakefulness=");
                    if (power.IndexOf("Asleep", StringComparison.Ordinal) >= 0) return true; // nao liga a TV sozinho
                    string front = tv.Shell("dumpsys activity activities | grep ResumedActivity");
                    if (front.IndexOf("com.limelight/.Game", StringComparison.Ordinal) >= 0) return true; // ja esta jogando
                    if (power.IndexOf("Dreaming", StringComparison.Ordinal) >= 0) tv.Shell("input keyevent 224"); // sai do protetor de tela
                    string command = OpenCommand(pcId, appId);
                    string result = tv.Shell(command);
                    if (result.IndexOf("Error", StringComparison.Ordinal) >= 0) Log.WriteLine("[TV] o aviso nao abriu: " + result.Trim());
                    return true;
                }
            }
            catch (Exception ex) { Log.Error("aviso na TV", ex); return false; }
        }

        internal static string OpenCommand(string pcId, string appId)
        {
            return "am start -n " + Package + "/.Aviso" + Target(pcId, appId);
        }

        static string Target(string pcId, string appId)
        {
            Guid pc; int app;
            if (!Guid.TryParseExact(pcId, "D", out pc) || !int.TryParse(appId, out app)) return "";
            return " --es pc " + pcId + " --es jogo " + app; // o Moonlight diferencia maiusculas
        }

        // ================= achar a TV na rede =================

        static List<string> Candidates()
        {
            var list = new List<string>();
            try { if (File.Exists(AddressFile)) list.Add(File.ReadAllText(AddressFile).Trim()); } catch { }
            if (list.Count > 0 && !IsOpen(list[0])) list.Clear();
            foreach (string ip in Scan()) if (!list.Contains(ip)) list.Add(ip);
            return list;
        }

        static bool IsOpen(string ip) { return OpenHosts(new List<string> { ip }).Count > 0; }

        static bool SameNetwork(string ip)
        {
            int dot = ip.LastIndexOf('.');
            return dot > 0 && Prefixes(null).Contains(ip.Substring(0, dot + 1));
        }

        // aparelhos com a Depuracao ADB ligada na mesma rede do PC
        static List<string> Scan()
        {
            var hosts = new List<string>();
            Prefixes(hosts);
            return OpenHosts(hosts);
        }

        // comeco dos enderecos das redes deste PC (ex.: "192.168.0."); hosts recebe os vizinhos
        static List<string> Prefixes(List<string> hosts)
        {
            var list = new List<string>();
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPInterfaceProperties p = nic.GetIPProperties();
                if (p.GatewayAddresses.Count == 0) continue; // redes de maquina virtual
                foreach (UnicastIPAddressInformation a in p.UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = a.Address.GetAddressBytes();
                    string prefix = b[0] + "." + b[1] + "." + b[2] + ".";
                    if (!list.Contains(prefix)) list.Add(prefix);
                    for (int i = 1; hosts != null && i < 255; i++)
                        if (i != b[3] && !hosts.Contains(prefix + i)) hosts.Add(prefix + i);
                }
            }
            return list;
        }

        static List<string> OpenHosts(List<string> hosts)
        {
            var sockets = new List<Socket>();
            var waits = new List<IAsyncResult>();
            var open = new List<string>();
            try
            {
                foreach (string ip in hosts)
                {
                    IPAddress address;
                    Socket s = null;
                    IAsyncResult wait = null;
                    if (IPAddress.TryParse(ip, out address))
                    {
                        s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                        try { wait = s.BeginConnect(address, Port, null, null); } catch (SocketException) { }
                    }
                    sockets.Add(s);
                    waits.Add(wait);
                }
                DateTime end = DateTime.UtcNow.AddMilliseconds(ScanWaitMs);
                while (DateTime.UtcNow < end && waits.Exists(delegate(IAsyncResult w) { return w != null && !w.IsCompleted; })) Thread.Sleep(30);
                for (int i = 0; i < hosts.Count; i++)
                    if (waits[i] != null && waits[i].IsCompleted && sockets[i].Connected) open.Add(hosts[i]);
            }
            finally { foreach (Socket s in sockets) if (s != null) s.Close(); }
            return open;
        }

        // ================= chave deste PC =================

        static RSACryptoServiceProvider LoadKey(bool create)
        {
            if (!File.Exists(KeyFile) && !create) return null;
            var rsa = new RSACryptoServiceProvider(2048);
            rsa.PersistKeyInCsp = false;
            if (File.Exists(KeyFile)) rsa.FromXmlString(File.ReadAllText(KeyFile));
            else
            {
                Directory.CreateDirectory(Tv.Folder);
                File.WriteAllText(KeyFile, rsa.ToXmlString(true));
            }
            return rsa;
        }
    }

    // O minimo do protocolo ADB: autorizar, rodar um comando e enviar um arquivo.
    internal sealed class Adb : IDisposable
    {
        const uint CNXN = 0x4e584e43, AUTH = 0x48545541, OPEN = 0x4e45504f, OKAY = 0x59414b4f, CLSE = 0x45534c43, WRTE = 0x45545257;
        const int MaxData = 4096, ReplyMs = 20000, PersonMs = 60000;

        readonly TcpClient tcp;
        readonly NetworkStream net;
        uint lastId;

        // campos da ultima mensagem recebida
        uint command, arg0;
        byte[] data;

        Adb(TcpClient client)
        {
            tcp = client;
            net = client.GetStream();
            net.ReadTimeout = ReplyMs;
            net.WriteTimeout = ReplyMs;
        }

        public void Dispose() { tcp.Close(); }

        public void Patient() { net.ReadTimeout = 180000; }

        // endereco deste PC na rede da TV
        public string LocalAddress { get { return ((IPEndPoint)tcp.Client.LocalEndPoint).Address.MapToIPv4().ToString(); } }

        // null = a TV nao autorizou este PC. Sem asking, a TV nunca mostra a pergunta.
        public static Adb Connect(string ip, int port, RSACryptoServiceProvider key, Action asking)
        {
            var adb = new Adb(new TcpClient(ip, port));
            try
            {
                if (adb.Login(key, asking)) return adb;
            }
            catch { adb.Dispose(); throw; }
            adb.Dispose();
            return null;
        }

        bool Login(RSACryptoServiceProvider key, Action asking)
        {
            Send(CNXN, 0x01000000, MaxData, Encoding.ASCII.GetBytes("host::noahplay\0"));
            bool signed = false, asked = false;
            while (true)
            {
                try { Receive(); }
                catch (IOException) { if (asked) return false; throw; } // ninguem respondeu na TV
                if (command == CNXN) { net.ReadTimeout = ReplyMs; return true; }
                if (command != AUTH || arg0 != 1) throw new InvalidDataException("resposta inesperada da TV");
                if (!signed)
                {
                    signed = true;
                    Send(AUTH, 2, 0, key.SignHash(data, CryptoConfig.MapNameToOID("SHA1")));
                }
                else
                {
                    if (asking == null || asked) return false;
                    asked = true;
                    asking();
                    net.ReadTimeout = PersonMs;
                    Send(AUTH, 3, 0, Encoding.ASCII.GetBytes(PublicKey(key.ExportParameters(false)) + " NoahPlay@PC\0"));
                }
            }
        }

        // chave publica no formato do Android: tamanho, n0inv, modulo, R^2 e expoente
        internal static string PublicKey(RSAParameters p)
        {
            const int Bytes = 256;
            var little = new byte[Bytes + 1]; // o zero no fim mantem o numero positivo
            for (int i = 0; i < Bytes; i++) little[i] = p.Modulus[Bytes - 1 - i];
            var n = new BigInteger(little);
            BigInteger word = BigInteger.One << 32;
            BigInteger inverse = BigInteger.ModPow(n % word, (BigInteger.One << 31) - 1, word); // n^-1 mod 2^32
            byte[] rr = BigInteger.ModPow(2, Bytes * 16, n).ToByteArray();
            uint e = 0;
            foreach (byte b in p.Exponent) e = (e << 8) | b;

            var key = new byte[4 + 4 + Bytes + Bytes + 4];
            BitConverter.GetBytes((uint)(Bytes / 4)).CopyTo(key, 0);
            BitConverter.GetBytes((uint)(word - inverse)).CopyTo(key, 4);
            Array.Copy(little, 0, key, 8, Bytes);
            Array.Copy(rr, 0, key, 8 + Bytes, Math.Min(rr.Length, Bytes));
            BitConverter.GetBytes(e).CopyTo(key, 8 + Bytes * 2);
            return Convert.ToBase64String(key);
        }

        public string Shell(string line)
        {
            uint remote = Open("shell:" + line);
            using (var output = new MemoryStream())
            {
                while (true)
                {
                    Receive();
                    if (command == WRTE)
                    {
                        output.Write(data, 0, data.Length);
                        Send(OKAY, lastId, remote, null);
                    }
                    else if (command == CLSE) break;
                }
                Send(CLSE, lastId, remote, null);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        public void Push(byte[] file, string path)
        {
            uint remote = Open("sync:");
            byte[] target = Encoding.ASCII.GetBytes(path + ",33188"); // 0100644
            Write(remote, "SEND", target.Length, target, 0, target.Length);
            for (int at = 0; at < file.Length; )
            {
                int size = Math.Min(MaxData - 8, file.Length - at);
                Write(remote, "DATA", size, file, at, size);
                at += size;
            }
            int now = (int)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            Write(remote, "DONE", now, null, 0, 0);
            while (syncReply.Length < 4) ReadSync(remote);
            string reply = Encoding.ASCII.GetString(syncReply, 0, 4);
            syncReply = new byte[0];
            Send(CLSE, lastId, remote, null);
            if (reply != "OKAY") throw new IOException("a TV recusou o arquivo");
        }

        byte[] syncReply = new byte[0];

        void ReadSync(uint remote)
        {
            Receive();
            if (command == CLSE) throw new IOException("a TV encerrou o envio");
            if (command != WRTE) return;
            int before = syncReply.Length;
            Array.Resize(ref syncReply, before + data.Length);
            data.CopyTo(syncReply, before);
            Send(OKAY, lastId, remote, null);
        }

        // cada envio espera o OKAY do anterior; uma recusa da TV pode chegar no meio
        void Write(uint remote, string id, int number, byte[] body, int offset, int size)
        {
            var packet = new byte[8 + size];
            Encoding.ASCII.GetBytes(id).CopyTo(packet, 0);
            BitConverter.GetBytes(number).CopyTo(packet, 4);
            if (size > 0) Array.Copy(body, offset, packet, 8, size);
            Send(WRTE, lastId, remote, packet);
            do ReadSync(remote); while (command != OKAY);
        }

        uint Open(string service)
        {
            lastId++;
            Send(OPEN, lastId, 0, Encoding.UTF8.GetBytes(service + "\0"));
            Receive();
            if (command != OKAY) throw new IOException("a TV recusou o comando");
            return arg0;
        }

        void Send(uint cmd, uint a, uint b, byte[] body)
        {
            if (body == null) body = new byte[0];
            uint sum = 0;
            foreach (byte x in body) sum += x;
            var packet = new byte[24 + body.Length];
            uint[] head = { cmd, a, b, (uint)body.Length, sum, cmd ^ 0xffffffff };
            Buffer.BlockCopy(head, 0, packet, 0, 24);
            body.CopyTo(packet, 24);
            net.Write(packet, 0, packet.Length);
        }

        // Ignora sobras de um canal ja encerrado.
        void Receive()
        {
            while (true)
            {
                byte[] head = ReadExact(24);
                command = BitConverter.ToUInt32(head, 0);
                arg0 = BitConverter.ToUInt32(head, 4);
                uint local = BitConverter.ToUInt32(head, 8);
                uint size = BitConverter.ToUInt32(head, 12);
                if ((command ^ 0xffffffff) != BitConverter.ToUInt32(head, 20) || size > 1024 * 1024) throw new InvalidDataException("resposta invalida da TV");
                data = ReadExact((int)size);
                bool channel = command == OKAY || command == WRTE || command == CLSE;
                if (!channel || local == lastId) return;
            }
        }

        byte[] ReadExact(int size)
        {
            var b = new byte[size];
            for (int at = 0; at < size; )
            {
                int n = net.Read(b, at, size - at);
                if (n <= 0) throw new IOException("a TV fechou a conexao");
                at += n;
            }
            return b;
        }
    }
}
