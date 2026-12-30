// ============================================================
//  NOAH PLAY - som so do jogo na TV (saida de audio por programa)
//  Com "audio gerenciado externamente", o Sunshine manda para a TV so o que toca na saida dele,
//  e o padrao do Windows continua no PC. O Noah aponta o jogo para essa saida, como o Mixer de
//  volume faz. A interface do Windows nao e documentada: a ordem dela vem do EarTrumpet (MIT).
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NoahPlay
{
    static class AppAudio
    {
        const string Token = @"\\?\SWD#MMDEVAPI#", Render = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        const int SetSlot = 25, GetSlot = 26; // 6 de IInspectable + 19 metodos antes destes

        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr hstring);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr hstring);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out int length);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr className, ref Guid iid, out IntPtr factory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetFn(IntPtr self, uint pid, int flow, int role, IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetFn(IntPtr self, uint pid, int flow, int role, out IntPtr device);

        static IntPtr factory;
        static SetFn set;
        static GetFn get;
        static bool failed;

        // O Windows recusa a troca ate o programa abrir o som, e sempre em programas sem som
        // (ex.: PlayRDR2.exe): depois de 30 recusas tenta so a cada 5 s, e registra uma vez.
        static readonly Dictionary<int, int> refused = new Dictionary<int, int>();
        static readonly Dictionary<int, int> lastTry = new Dictionary<int, int>();

        static bool Ready()
        {
            if (set != null) return true;
            if (failed) return false;
            try
            {
                const string name = "Windows.Media.Internal.AudioPolicyConfig";
                IntPtr text;
                WindowsCreateString(name, name.Length, out text);
                Guid iid = new Guid("ab3d4648-e242-459f-b02f-541c70306324"); // Windows 10 21H2 em diante
                int hr = RoGetActivationFactory(text, ref iid, out factory);
                WindowsDeleteString(text);
                if (hr != 0) throw new COMException("saida de som por programa indisponivel", hr);
                IntPtr table = Marshal.ReadIntPtr(factory);
                get = (GetFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, GetSlot * IntPtr.Size), typeof(GetFn));
                set = (SetFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, SetSlot * IntPtr.Size), typeof(SetFn));
                return true;
            }
            catch (Exception ex) { failed = true; Log.Error("som da TV", ex); return false; }
        }

        // id da saida escolhida para este programa, ou "" (padrao do Windows)
        static string Get(uint pid)
        {
            IntPtr h;
            if (get(factory, pid, 0, 1, out h) != 0 || h == IntPtr.Zero) return "";
            int length;
            IntPtr raw = WindowsGetStringRawBuffer(h, out length);
            string id = Marshal.PtrToStringUni(raw, length);
            WindowsDeleteString(h);
            return id.Replace(Token, "").Replace(Render, "");
        }

        // toTv: manda o programa para a saida da TV. Senao, se ainda esta nela, volta ao padrao
        // (o Windows guarda a escolha, e sem a TV o jogo ficaria mudo). Outra escolha da pessoa fica.
        public static bool Route(int pid, string device, bool toTv) // true = trocou agora
        {
            if (device == null || pid <= 0 || !Ready()) return false;
            try
            {
                bool there = string.Equals(Get((uint)pid), device, StringComparison.OrdinalIgnoreCase);
                if (there == toTv) return false;
                int times;
                refused.TryGetValue(pid, out times);
                if (toTv && times >= 30 && unchecked(Environment.TickCount - lastTry[pid]) < 5000) return false;
                IntPtr h = IntPtr.Zero;
                if (toTv)
                {
                    string full = Token + device + Render;
                    WindowsCreateString(full, full.Length, out h);
                }
                int hr = set(factory, (uint)pid, 0, 0, h);
                int hr2 = set(factory, (uint)pid, 0, 1, h);
                if (h != IntPtr.Zero) WindowsDeleteString(h);
                bool ok = hr == 0 && hr2 == 0;
                if (ok || times == 0)
                    Log.WriteLine("[TV] som do processo " + pid + (toTv ? " para a saida da TV" : " de volta ao padrao") + ": " + hr + "/" + hr2);
                if (ok) refused.Remove(pid);
                else { refused[pid] = times + 1; lastTry[pid] = Environment.TickCount; }
                return ok;
            }
            catch (Exception ex) { Log.Error("som da TV", ex); return false; }
        }

        // Saida que o Sunshine captura, se ele esta com o audio gerenciado externamente; senao null.
        public static string StreamDevice(string sunshineRoot)
        {
            try
            {
                string text = File.ReadAllText(Path.Combine(Path.Combine(sunshineRoot, "config"), "sunshine.conf"));
                if (!Regex.IsMatch(text, @"(?m)^\s*external_audio\s*=\s*(enabled|true|on|1)\s*$")) return null;
                Match sink = Regex.Match(text, @"(?m)^\s*audio_sink\s*=\s*(.+?)\s*$");
                if (!sink.Success) return null;
                string wanted = sink.Groups[1].Value;
                return wanted.StartsWith("{0.0.0.") ? wanted : FindDevice(wanted);
            }
            catch (Exception ex) { Log.Error("saida de som da TV", ex); }
            return null;
        }

        // id da saida de som ativa com este nome (do adaptador ou o completo do Windows), ou null
        public static string FindDevice(string wanted)
        {
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var all = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
                    foreach (string guid in all.GetSubKeyNames())
                        using (var device = all.OpenSubKey(guid))
                        using (var p = device.OpenSubKey("Properties"))
                        {
                            if (p == null || Convert.ToInt32(device.GetValue("DeviceState", 0)) != 1) continue;
                            string desc = p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string;
                            string adapter = p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string;
                            if (wanted == adapter || wanted == desc + " (" + adapter + ")") return "{0.0.0.00000000}." + guid;
                        }
            }
            catch (Exception ex) { Log.Error("saida de som da TV", ex); }
            return null;
        }
    }
}
