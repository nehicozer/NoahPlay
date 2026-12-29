// ============================================================
//  NOAH PLAY - aviso no Fire TV
//  Ao abrir o Noah, a TV mostra um aviso: OK no controle remoto vai
//  direto para o Moonlight.
//
//  O PC fala com o aparelho pela Depuracao ADB, que a pessoa liga nas
//  opcoes do desenvolvedor e autoriza uma vez na TV (F7). O aviso e um
//  aplicativo minimo que o F7 instala (fonte em ferramentas/tv).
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
using System.Threading;

namespace NoahPlay
{
    public static class FireTv
    {
        public const int Ready = 0, NotFound = 1, Denied = 2, NoMoonlight = 3, Failed = 4;

        const int Port = 5555, ScanWaitMs = 1500;
        const string Package = "com.noahplay.tv", RemoteApk = "/data/local/tmp/noah-tv.apk";

        static string AddressFile { get { return Path.Combine(Tv.Folder, "tv-endereco.txt"); } }
        static string KeyFile { get { return Path.Combine(Tv.Folder, "tv-chave.xml"); } }

        // ================= F7: ligar este PC a TV =================

        // asking = chamado quando a TV esta mostrando a pergunta de autorizacao
        public static int Setup(Action asking)
        {
            bool denied = false, noMoonlight = false;
            foreach (string ip in Candidates())
            {
                try
                {
                    using (Adb tv = Adb.Connect(ip, Port, LoadKey(true), asking))
                    {
                        if (tv == null) { denied = true; continue; }
                        if (tv.Shell("pm path com.limelight").IndexOf("package:", StringComparison.Ordinal) < 0) { noMoonlight = true; continue; }
                        if (!Install(tv)) return Failed;
                        File.WriteAllText(AddressFile, ip);
                        return Ready;
                    }
                }
                catch (Exception ex) { Log.Error("ligar a TV", ex); }
            }
            return noMoonlight ? NoMoonlight : denied ? Denied : NotFound;
        }

        static bool Install(Adb tv)
        {
            byte[] apk;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("noah_tv.apk"))
            using (var m = new MemoryStream()) { s.CopyTo(m); apk = m.ToArray(); }
            tv.Push(apk, RemoteApk);
            string result = tv.Shell("pm install -r " + RemoteApk);
            if (result.IndexOf("Success", StringComparison.Ordinal) < 0)
            {
                // assinado com outra chave: troca o antigo pelo novo
                tv.Shell("pm uninstall " + Package);
                result = tv.Shell("pm install -r " + RemoteApk);
            }
            tv.Shell("rm " + RemoteApk);
            bool ok = result.IndexOf("Success", StringComparison.Ordinal) >= 0;
            if (!ok) Log.WriteLine("[TV] o aviso nao foi instalado: " + result.Trim());
            return ok;
        }

        // ================= aviso ao abrir =================

        // So faz algo depois do F7, e nunca faz a TV perguntar nada.
        public static void Notify(string pcId, string appId)
        {
            if (!File.Exists(AddressFile)) return;
            RSACryptoServiceProvider key = LoadKey(false);
            if (key == null) return;
            string saved = File.ReadAllText(AddressFile).Trim();
            if (TryNotify(saved, key, pcId, appId)) return;
            if (!SameNetwork(saved)) return; // fora de casa: nao sai procurando aparelhos na rede dos outros
            foreach (string ip in Scan()) // o roteador pode ter trocado o endereco
            {
                if (ip == saved || !TryNotify(ip, key, pcId, appId)) continue;
                File.WriteAllText(AddressFile, ip);
                return;
            }
        }

        // true = achou a TV autorizada (mesmo que ela esteja dormindo)
        static bool TryNotify(string ip, RSACryptoServiceProvider key, string pcId, string appId)
        {
            if (!IsOpen(ip)) return false;
            try
            {
                using (Adb tv = Adb.Connect(ip, Port, key, null))
                {
                    if (tv == null) return false;
                    string power = tv.Shell("dumpsys power | grep mWakefulness=");
                    if (power.IndexOf("Asleep", StringComparison.Ordinal) >= 0) return true; // nao liga a TV sozinho
                    string front = tv.Shell("dumpsys activity activities | grep ResumedActivity");
                    if (front.IndexOf("com.limelight/.Game", StringComparison.Ordinal) >= 0) return true; // ja esta jogando
                    if (power.IndexOf("Dreaming", StringComparison.Ordinal) >= 0) tv.Shell("input keyevent 224"); // sai do protetor de tela
                    string command = OpenCommand(pcId, appId);
                    string result = tv.Shell(command);
                    if (result.IndexOf("Error", StringComparison.Ordinal) >= 0 && Install(tv)) result = tv.Shell(command);
                    if (result.IndexOf("Error", StringComparison.Ordinal) >= 0) Log.WriteLine("[TV] o aviso nao abriu: " + result.Trim());
                    return true;
                }
            }
            catch (Exception ex) { Log.Error("aviso na TV", ex); return false; }
        }

        internal static string OpenCommand(string pcId, string appId)
        {
            string command = "am start -n " + Package + "/.Aviso";
            Guid pc; int app;
            if (Guid.TryParseExact(pcId, "D", out pc) && int.TryParse(appId, out app))
                command += " --es pc " + pcId + " --es jogo " + app; // o Moonlight diferencia maiusculas
            return command;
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
