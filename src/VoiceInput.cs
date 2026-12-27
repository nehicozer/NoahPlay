// ============================================================
//  NOAH PLAY - fala para texto (voz em portugues do Brasil)
//  Usa o reconhecimento de voz que ja vem no Windows 10/11.
//  A escuta roda em segundo plano e devolve o texto ouvido.
// ============================================================
using System;
using System.Diagnostics;
using System.Threading;

namespace NoahPlay
{
    public class VoiceException : Exception
    {
        public VoiceException(string message) : base(message) { }
    }

    public static class VoiceInput
    {
        // escuta uma frase e devolve o texto reconhecido
        public static string Listen()
        {
            Windows.Media.SpeechRecognition.SpeechRecognizer recognizer = null;
            try
            {
                Windows.Globalization.Language language = null;
                try { language = new Windows.Globalization.Language("pt-BR"); } catch { language = null; }
                try
                {
                    if (language != null) recognizer = new Windows.Media.SpeechRecognition.SpeechRecognizer(language);
                    else recognizer = new Windows.Media.SpeechRecognition.SpeechRecognizer();
                }
                catch
                {
                    // se o idioma salvo nao existir, tenta o reconhecedor padrao do Windows
                    try { recognizer = new Windows.Media.SpeechRecognition.SpeechRecognizer(); } catch { recognizer = null; }
                    if (recognizer == null) throw new VoiceException("O reconhecimento de voz em português não está disponível neste Windows.");
                }

                try
                {
                    recognizer.Timeouts.InitialSilenceTimeout = TimeSpan.FromSeconds(7);
                    recognizer.Timeouts.EndSilenceTimeout = TimeSpan.FromSeconds(1.2);
                    recognizer.Timeouts.BabbleTimeout = TimeSpan.FromSeconds(20);
                }
                catch { }

                var compile = recognizer.CompileConstraintsAsync();
                if (!WaitCompile(compile, 9000)) throw new VoiceException("Não consegui preparar o microfone agora. Tente de novo.");
                if (compile.Status != Windows.Foundation.AsyncStatus.Completed)
                    throw new VoiceException("Não consegui preparar o microfone agora. Tente de novo.");
                var compiled = compile.GetResults();
                if (compiled == null || compiled.Status.ToString() != "Success")
                    throw new VoiceException("O reconhecimento de voz em português não está disponível neste PC.");

                var op = recognizer.RecognizeAsync();
                bool finished = WaitRecognize(op, 30000);
                if (!finished)
                {
                    try { recognizer.Dispose(); } catch { }
                    throw new VoiceException("Não ouvi nada. Clique no microfone e fale de novo.");
                }
                var result = op.GetResults();
                if (result == null) throw new VoiceException("Não entendi o que você falou. Clique no microfone e fale de novo.");
                string state = result.Status.ToString();
                if (state == "Success")
                {
                    string text = (result.Text ?? "").Trim();
                    if (text.Length == 0) throw new VoiceException("Não entendi o que você falou. Clique no microfone e fale de novo.");
                    return text;
                }
                if (state == "NoMatch" || state == "InitialSilenceTimeout" || state == "BabbleTimeout" || state == "EndSilenceTimeout")
                    throw new VoiceException("Não entendi o que você falou. Clique no microfone e fale de novo.");
                throw new VoiceException("Não consegui ouvir agora. Confira o microfone e tente de novo.");
            }
            catch (VoiceException) { throw; }
            catch (Exception ex) { throw new VoiceException(Friendly(ex)); }
            finally
            {
                if (recognizer != null) { try { recognizer.Dispose(); } catch { } }
            }
        }

        static bool WaitCompile(Windows.Foundation.IAsyncOperation<Windows.Media.SpeechRecognition.SpeechRecognitionCompilationResult> op, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (op.Status == Windows.Foundation.AsyncStatus.Started && sw.ElapsedMilliseconds < timeoutMs) Thread.Sleep(25);
            return op.Status == Windows.Foundation.AsyncStatus.Completed;
        }

        static bool WaitRecognize(Windows.Foundation.IAsyncOperation<Windows.Media.SpeechRecognition.SpeechRecognitionResult> op, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (op.Status == Windows.Foundation.AsyncStatus.Started && sw.ElapsedMilliseconds < timeoutMs) Thread.Sleep(25);
            return op.Status == Windows.Foundation.AsyncStatus.Completed;
        }

        static string Friendly(Exception ex)
        {
            string m = ((ex.Message ?? "") + " " + ex.GetType().Name).ToLowerInvariant();
            if (m.Contains("privacy") || m.Contains("permission") || m.Contains("denied") || m.Contains("acesso") ||
                m.Contains("negad") || m.Contains("0x80070005") || m.Contains("unauthorized"))
                return "Não consegui usar o microfone. Libere o acesso em Configurações do Windows > Privacidade > Microfone.";
            if (m.Contains("no microphone") || m.Contains("not found") || m.Contains("microfone") || m.Contains("0x80070490") || m.Contains("device"))
                return "Não encontrei um microfone conectado neste PC.";
            if (m.Contains("language") || m.Contains("idioma") || m.Contains("recognizer"))
                return "O reconhecimento de voz em português não está disponível neste Windows.";
            return "Não consegui ouvir agora. Confira o microfone e tente de novo.";
        }
    }
}
