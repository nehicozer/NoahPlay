// ============================================================
//  NOAH PLAY - tela so da TV
//  Com uma tela virtual instalada no Windows (Virtual Display Driver),
//  o Sunshine transmite so ela: o Noah e os jogos vao para a TV e o
//  monitor do PC fica livre. O Sunshine liga essa tela ao comecar a
//  transmissao e desliga ao terminar.
//  Teclado, mouse, som e foco continuam sendo um so no Windows.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    // Insistencia para o jogo ir para a TV. Carregando, ele pode ignorar ou desfazer a mudanca
    // (Red Dead 2). Depois que fica la, ou passado o limite, o Noah nao briga com quem o trouxer
    // de volta para o monitor.
    class TvMove
    {
        public const int Seconds = 120;     // ate quando insiste, contado do primeiro pedido
        public const int StaySeconds = 10;  // este tempo seguido na TV = ficou
        public int Tries;
        public bool Settled;
        DateTime first, next, since;

        public bool MayMove(DateTime now)
        {
            if (Settled || now < next) return false;
            return Tries == 0 || (now - first).TotalSeconds <= Seconds;
        }

        // Uma volta do acompanhamento: onTv = todas as janelas do jogo estao na TV; moved = acabou de pedir.
        public void Seen(DateTime now, bool onTv, bool moved)
        {
            if (moved)
            {
                if (Tries == 0) first = now;
                Tries++;
                next = now.AddSeconds(Math.Min(2 * Tries, 10)); // cada vez espera mais
            }
            if (!onTv) { since = DateTime.MinValue; return; }
            if (since == DateTime.MinValue) since = now;
            else if ((now - since).TotalSeconds >= StaySeconds) Settled = true;
        }
    }

    public static class TvScreen
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, int index, ref DisplayDevice info, int flags);

        const string Adapter = "Virtual Display Driver", MonitorName = "VDD by MTT";
        const string BackupSuffix = ".antes-da-tela";

        // o que muda no sunshine.conf; output_name entra junto, com o numero da tela
        static readonly string[] Keys = { "output_name", "dd_configuration_option", "dd_resolution_option", "dd_manual_resolution", "dd_refresh_rate_option", "dd_manual_refresh_rate", "audio_sink", "external_audio" };

        static string OnFile { get { return Path.Combine(Tv.Folder, "tela-da-tv.txt"); } }

        // A pessoa ligou "Tela so da TV"?
        public static bool Enabled { get { try { return File.Exists(OnFile); } catch { return false; } } }

        public static void Remember(bool on)
        {
            try { if (on) File.WriteAllText(OnFile, "ligada"); else File.Delete(OnFile); }
            catch (Exception ex) { Log.Error("guardar a tela da TV", ex); }
        }

        // nome da tela virtual ("\\.\DISPLAY5"), ou null. Desligada, ela so conta para "Installed".
        static string Device(bool attached)
        {
            var d = new DisplayDevice();
            d.Size = Marshal.SizeOf(typeof(DisplayDevice));
            for (int i = 0; EnumDisplayDevicesW(null, i, ref d, 0); i++)
                if (IsVirtual(d.Text) && (!attached || (d.Flags & 1) != 0)) return d.Name;
            return null;
        }

        internal static bool IsVirtual(string adapter)
        {
            return adapter != null && adapter.IndexOf(Adapter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool Installed { get { try { return Device(false) != null; } catch { return false; } } }

        // a tela da TV, se estiver ligada agora
        public static Screen Find()
        {
            try
            {
                string name = Device(true);
                if (name != null)
                    foreach (Screen s in Screen.AllScreens) if (s.DeviceName == name) return s;
            }
            catch (Exception ex) { Log.Error("procurar a tela da TV", ex); }
            return null;
        }

        // O Sunshine liga a tela logo antes de abrir o Noah; ela pode demorar um instante.
        public static void WaitReady()
        {
            if (!Enabled) return;
            for (int i = 0; i < 25; i++)
            {
                if (Find() != null) return;
                Thread.Sleep(200);
            }
            Log.WriteLine("[TV] a tela da TV nao ligou; o Noah abre no monitor");
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string device, IntPtr mode, IntPtr window, int flags, IntPtr param);

        // Recem-instalada, a tela virtual entra na area de trabalho. Desliga: tamanho zero no DEVMODE.
        public static void Detach()
        {
            string name = Device(true);
            if (name == null) return;
            IntPtr mode = Marshal.AllocHGlobal(220); // DEVMODEW
            try
            {
                for (int i = 0; i < 220; i += 4) Marshal.WriteInt32(mode, i, 0);
                Marshal.WriteInt16(mode, 68, 220);                          // dmSize
                Marshal.WriteInt32(mode, 72, 0x20 | 0x80000 | 0x100000);    // posicao, largura, altura
                int first = ChangeDisplaySettingsExW(name, mode, IntPtr.Zero, 0x10000001 /* guardar, aplicar depois */, IntPtr.Zero);
                int apply = ChangeDisplaySettingsExW(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                Log.WriteLine("[TV] desligar a tela virtual: " + first + "/" + apply);
            }
            finally { Marshal.FreeHGlobal(mode); }
        }

        // ================= sunshine.conf (com permissao de administrador) =================

        public const int NoScreen = 5;

        // restart: reinicia o Sunshine e devolve se deu certo
        public static int Configure(bool on, string root, Func<bool> restart)
        {
            string config = Path.Combine(root, "config"), file = Path.Combine(config, "sunshine.conf"), log = Path.Combine(config, "sunshine.log");
            string text = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : "";
            string backup = file + BackupSuffix;
            if (on)
            {
                string id = FindDeviceId(ReadShared(log));
                if (id == null)
                {
                    // instalada depois de o Sunshine ligar: ele so lista as telas ao comecar
                    if (!restart()) return Tv.Failed;
                    for (int i = 0; i < 30 && id == null; i++) { Thread.Sleep(500); id = FindDeviceId(ReadShared(log)); }
                }
                if (id == null) { Log.WriteLine("[TV] o Sunshine nao listou a tela virtual"); return NoScreen; }
                if (!File.Exists(backup)) File.WriteAllText(backup, text, new UTF8Encoding(false));
                var values = new Dictionary<string, string>();
                values["output_name"] = id;
                values["dd_configuration_option"] = "ensure_active"; // liga a tela sem mexer na principal
                values["dd_resolution_option"] = "manual";           // "auto" so vale com um ajuste do Moonlight ligado
                values["dd_manual_resolution"] = "1920x1080";
                values["dd_refresh_rate_option"] = "manual";
                values["dd_manual_refresh_rate"] = "60";
                // som separado: a TV recebe so o jogo. O que a pessoa ja tinha escolhido continua.
                Dictionary<string, string> current = GetValues(text);
                foreach (string key in new string[] { "audio_sink", "external_audio" })
                    if (current.ContainsKey(key)) values[key] = current[key];
                if (!values.ContainsKey("audio_sink"))
                {
                    // o Sunshine instala esta saida quando ha Steam no PC; sem ela o som fica como antes
                    string speakers = AppAudio.FindDevice("Steam Streaming Speakers");
                    if (speakers != null) { values["audio_sink"] = speakers; values["external_audio"] = "enabled"; }
                }
                File.WriteAllText(file, SetValues(text, values), new UTF8Encoding(false));
            }
            else
            {
                if (!File.Exists(backup)) return Tv.Ok; // nunca foi ligada
                Dictionary<string, string> before = GetValues(File.ReadAllText(backup, Encoding.UTF8));
                File.WriteAllText(file, SetValues(text, before), new UTF8Encoding(false));
                File.Delete(backup);
            }
            return restart() ? Tv.Ok : Tv.Failed;
        }

        static string ReadShared(string file)
        {
            try
            {
                using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
            catch (IOException) { return ""; }
        }

        // O Sunshine escreve no log as telas do PC, inclusive as desligadas. Vale a ultima lista.
        internal static string FindDeviceId(string log)
        {
            int at = log.LastIndexOf("Currently available display devices", StringComparison.Ordinal);
            if (at < 0) return null;
            int start = log.IndexOf('[', at), end = start < 0 ? -1 : log.IndexOf("\n]", start, StringComparison.Ordinal);
            if (end < 0) return null;
            foreach (Match m in Regex.Matches(log.Substring(start, end - start),
                "\"device_id\"\\s*:\\s*\"(\\{[0-9a-fA-F-]+\\})\"\\s*,\\s*\"display_name\"\\s*:\\s*\"[^\"]*\"\\s*,(?:(?!\"device_id\").)*?\"friendly_name\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Singleline))
                if (m.Groups[2].Value.IndexOf(MonitorName, StringComparison.OrdinalIgnoreCase) >= 0) return m.Groups[1].Value;
            return null;
        }

        static Match KeyOf(string line, string key) { return Regex.Match(line, "^\\s*" + Regex.Escape(key) + "\\s*=\\s*(.*?)\\s*$"); }

        static Dictionary<string, string> GetValues(string text)
        {
            var found = new Dictionary<string, string>();
            foreach (string line in text.TrimStart('\uFEFF').Replace("\r", "").Split('\n'))
                foreach (string key in Keys)
                {
                    Match m = KeyOf(line, key);
                    if (m.Success) found[key] = m.Groups[1].Value;
                }
            return found;
        }

        // Troca so as nossas chaves; as que nao vierem em "values" saem. O resto do arquivo fica como estava.
        internal static string SetValues(string text, Dictionary<string, string> values)
        {
            var lines = new List<string>();
            foreach (string line in text.TrimStart('\uFEFF').Replace("\r", "").Split('\n'))
            {
                bool ours = false;
                foreach (string key in Keys) if (KeyOf(line, key).Success) ours = true;
                if (!ours) lines.Add(line);
            }
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            foreach (string key in Keys)
            {
                string value;
                if (values.TryGetValue(key, out value)) lines.Add(key + " = " + value);
            }
            return lines.Count == 0 ? "" : string.Join("\n", lines.ToArray()) + "\n";
        }
    }
}
