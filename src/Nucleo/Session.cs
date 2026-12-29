// ============================================================
//  NOAH PLAY - diario de abertura e fechamento (log.txt)
//  Toda vez que o Noah abre ou fecha, o log diz quando e por que.
//  Se ele cair ou for encerrado a forca, a abertura seguinte avisa:
//  o arquivo aberto.txt so e apagado quando ele fecha direito.
// ============================================================
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public static class Session
    {
        const int MaxCrashes = 20;   // um erro que se repete a cada quadro nao pode encher o log
        static int crashes;
        static bool closed;
        static string reason = "";

        static string MarkFile { get { return Path.Combine(Tv.Folder, "aberto.txt"); } }
        static string Stamp { get { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); } }

        static int Pid { get { using (Process me = Process.GetCurrentProcess()) return me.Id; } }

        public static void Write(string text) { Log.WriteLine("[" + Stamp + "] [Noah] " + text); }

        // ================= erros que escaparam =================

        // Antes de criar qualquer janela. Um erro na tela vai para o log e o Noah continua;
        // o aviso padrao do Windows ficaria escondido atras da tela cheia, com o app parecendo travado.
        public static void WatchErrors()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                Crash("erro na tela", e.Exception);
                Updater.GiveUpIfNew(); // versao recem-instalada com defeito: a anterior volta
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Crash("fechou por erro", e.ExceptionObject as Exception);
            };
        }

        static void Crash(string what, Exception ex)
        {
            if (Interlocked.Increment(ref crashes) > MaxCrashes) return;
            string text = ex == null ? "erro desconhecido" : ex.ToString();
            Write(what + ": " + (text.Length > 3000 ? text.Substring(0, 3000) + "..." : text));
        }

        // ================= abrir e fechar =================

        public static void Opened()
        {
            Write("abriu: " + Updater.VersionText + (Tv.OpenedFromTv ? ", pela TV" : "") + (Updater.Restarted ? ", depois de atualizar" : ""));
            try
            {
                if (File.Exists(MarkFile))
                {
                    string[] old = File.ReadAllText(MarkFile).Split('|');
                    int pid;
                    if (old.Length == 2 && int.TryParse(old[0], out pid) && !IsNoah(pid))
                        Write("da vez anterior (aberto em " + old[1] + ") ele nao fechou normalmente: queda, encerrado a forca ou PC desligado");
                }
            }
            catch (Exception ex) { Log.Error("ler a marca de abertura", ex); }
            Mark();
        }

        // tambem depois de uma atualizacao que nao abriu: a versao nova tinha trocado a marca pela dela
        public static void Mark()
        {
            try
            {
                Directory.CreateDirectory(Tv.Folder);
                File.WriteAllText(MarkFile, Pid + "|" + Stamp);
            }
            catch (Exception ex) { Log.Error("marcar abertura", ex); }
        }

        // durante uma atualizacao, as duas versoes ficam abertas por um instante
        static bool IsNoah(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                using (Process me = Process.GetCurrentProcess())
                    return pid != me.Id && p.ProcessName == me.ProcessName;
            }
            catch { return false; }
        }

        // o proprio Noah vai fechar: quem pediu
        public static void Because(string why) { reason = why; }

        public static void Closed(string fallback)
        {
            if (closed) return;
            closed = true;
            Write("fechou: " + (reason.Length > 0 ? reason : fallback));
            try
            {
                if (File.Exists(MarkFile) && File.ReadAllText(MarkFile).StartsWith(Pid + "|")) File.Delete(MarkFile);
            }
            catch (Exception ex) { Log.Error("marcar fechamento", ex); }
        }
    }
}
