// ============================================================
//  NOAH PLAY - carga do controle 8BitDo pelo adaptador 2.4G
//  O XInput so diz "com fio / cheia" para ele. A porcentagem
//  vem da mesma consulta (so leitura) do programa da 8BitDo,
//  feita na interface propria do adaptador, fora do XInput.
// ============================================================
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NoahPlay
{
    public static class Battery
    {
        // -1 = sem leitura (outro controle, desligado ou no cabo)
        public static volatile int Percent = -1;
        // so pergunta enquanto ha controle ligado
        public static volatile bool Wanted;

        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Thread worker;

        public static void Watch(bool connected)
        {
            Wanted = connected;
            if (!connected) Percent = -1;
            if (worker == null && connected)
            {
                worker = new Thread(Loop);
                worker.IsBackground = true;
                worker.Start();
            }
            wake.Set();
        }

        static void Loop()
        {
            int misses = 0;
            while (true)
            {
                int wait = Timeout.Infinite;
                if (Wanted)
                {
                    int now = -1;
                    try { now = Read(); }
                    catch (Exception ex) { if (misses == 0) Log.Error("bateria do controle", ex); }
                    if (now >= 0) { misses = 0; Percent = now; }
                    else if (++misses >= 3) Percent = -1;
                    if (!Wanted) Percent = -1;
                    // acabou de ligar: tenta logo; sem resposta nenhuma, so de vez em quando
                    wait = now >= 0 ? 60000 : misses < 4 ? 3000 : 60000;
                }
                if (wake.WaitOne(wait)) misses = 0;
            }
        }

        // consulta e inicio da resposta esperada; a carga vem no byte 18
        static readonly byte[] Query = { 0x81, 4, 0x21, 1, 0, 0, 6 };
        static readonly byte[] Answer = { 2, 4, 4, 0, 0x21, 1 };

        public static int Parse(byte[] data, int length)
        {
            if (length <= 23) return -1;
            for (int i = 0; i < Answer.Length; i++) if (data[i] != Answer[i]) return -1;
            return data[18] >= 1 && data[18] <= 100 ? data[18] : -1;
        }

        static int Read()
        {
            Guid hid;
            HidD_GetHidGuid(out hid);
            IntPtr set = SetupDiGetClassDevs(ref hid, IntPtr.Zero, IntPtr.Zero, 0x12); // presentes + interface
            if (set == new IntPtr(-1)) return -1;
            try
            {
                var item = new InterfaceData();
                item.Size = Marshal.SizeOf(typeof(InterfaceData));
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hid, i, ref item); i++)
                {
                    string path = PathOf(set, ref item);
                    if (path == null) continue;
                    string low = path.ToLowerInvariant();
                    // nunca abrir a parte "&ig_": e a do XInput, e ler ali derruba o controle
                    if (low.IndexOf("vid_2dc8&pid_310b", StringComparison.Ordinal) < 0 || low.Contains("&ig_")) continue;
                    int percent = Ask(path);
                    if (percent >= 0) return percent;
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return -1;
        }

        static string PathOf(IntPtr set, ref InterfaceData item)
        {
            int need;
            SetupDiGetDeviceInterfaceDetail(set, ref item, IntPtr.Zero, 0, out need, IntPtr.Zero);
            if (need <= 0) return null;
            IntPtr buffer = Marshal.AllocHGlobal(need);
            try
            {
                Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 4 + Marshal.SystemDefaultCharSize);
                if (!SetupDiGetDeviceInterfaceDetail(set, ref item, buffer, need, out need, IntPtr.Zero)) return null;
                return Marshal.PtrToStringAuto(new IntPtr(buffer.ToInt64() + 4));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        // so a interface do fabricante (FF7A:0001)
        static bool IsVendor(SafeFileHandle handle)
        {
            IntPtr parsed;
            if (!HidD_GetPreparsedData(handle, out parsed)) return false;
            try
            {
                var caps = new short[32]; // HIDP_CAPS: Usage, UsagePage, ...
                return HidP_GetCaps(parsed, caps) == 0x00110000 && caps[0] == 1 && (ushort)caps[1] == 0xFF7A;
            }
            finally { HidD_FreePreparsedData(parsed); }
        }

        static int Ask(string path)
        {
            // leitura e escrita, compartilhada, assincrona (para poder desistir)
            SafeFileHandle handle = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (handle.IsInvalid) return -1;
            using (handle)
            {
                if (!IsVendor(handle)) return -1;
                // fechar o arquivo cancela a leitura que ficar pendente
                using (var file = new FileStream(handle, FileAccess.ReadWrite, 64, true))
                {
                    var send = new byte[64];
                    Array.Copy(Query, send, Query.Length);
                    IAsyncResult writing = file.BeginWrite(send, 0, send.Length, null, null);
                    if (!writing.AsyncWaitHandle.WaitOne(500)) return -1;
                    file.EndWrite(writing);
                    DateTime until = DateTime.UtcNow.AddMilliseconds(500);
                    for (int frame = 0; frame < 8; frame++)
                    {
                        var got = new byte[64];
                        IAsyncResult reading = file.BeginRead(got, 0, got.Length, null, null);
                        int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                        if (left <= 0 || !reading.AsyncWaitHandle.WaitOne(left)) return -1;
                        int percent = Parse(got, file.EndRead(reading));
                        if (percent >= 0) return percent;
                    }
                }
            }
            return -1;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }

        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")]
        static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr parsed);
        [DllImport("hid.dll")]
        static extern bool HidD_FreePreparsedData(IntPtr parsed);
        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr parsed, [Out] short[] caps);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, ref Guid guid, uint index, ref InterfaceData data);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, int size, out int need, IntPtr info);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    }
}
