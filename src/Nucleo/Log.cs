// ============================================================
//  NOAH PLAY - log simples de erros (%APPDATA%\NoahPlay\log.txt)
//  Guarda so data, contexto e mensagem tecnica da excecao.
//  Nunca registre senhas, dados do usuario.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NoahPlay
{
    public static class Log
    {
        // limite do arquivo; ao passar disso, a metade mais antiga e descartada
        public const long MaxBytes = 256 * 1024;
        static readonly object Sync = new object();
        static readonly Dictionary<string, DateTime> Recent = new Dictionary<string, DateTime>();

        public static string FilePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "log.txt");
            }
        }

        // registra uma falha que foi tratada sem interromper o app
        public static void Error(string context, Exception ex)
        {
            if (ex == null) return;
            string msg = (ex.Message ?? "").Replace("\r", " ").Replace("\n", " ");
            if (msg.Length > 500) msg = msg.Substring(0, 500) + "...";
            // sem internet, por exemplo, cada capa repetiria a mesma linha
            string same = context + "|" + msg;
            DateTime now = DateTime.UtcNow, last;
            lock (Recent)
            {
                if (Recent.TryGetValue(same, out last) && (now - last).TotalMinutes < 10) return;
                if (Recent.Count > 200) Recent.Clear();
                Recent[same] = now;
            }
            WriteLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + context + ": " + ex.GetType().Name + ": " + msg);
        }

        public static void WriteLine(string line)
        {
            try
            {
                string text = (line ?? "") + Environment.NewLine;
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                lock (Sync)
                {
                    string path = FilePath;
                    string dir = Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    if (File.Exists(path) && new FileInfo(path).Length + bytes.Length > MaxBytes)
                    {
                        byte[] all = File.ReadAllBytes(path);
                        int keep = (int)Math.Min(all.Length, Math.Max(0, MaxBytes / 2 - bytes.Length));
                        int start = all.Length - keep;
                        // comeca numa linha inteira e fora do meio de um caractere UTF-8
                        while (start < all.Length && all[start] != (byte)'\n') start++;
                        if (start < all.Length) start++;
                        while (start < all.Length && (all[start] & 0xC0) == 0x80) start++;
                        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            fs.Write(all, start, all.Length - start);
                            fs.Write(bytes, 0, bytes.Length);
                        }
                        return;
                    }
                    File.AppendAllText(path, text, Encoding.UTF8);
                }
            }
            catch { } // o log nunca pode derrubar o app
        }
    }
}
