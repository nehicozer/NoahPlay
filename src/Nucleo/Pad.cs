// ============================================================
//  NOAH PLAY - leitura do controle Xbox (XInput)
//  Carrega a DLL do XInput que existir no Windows; se nao houver
//  controle, o teclado continua funcionando normalmente.
// ============================================================
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NoahPlay
{
    public class Pad
    {
        public enum Btn { None, Up, Down, Left, Right, A, B, X, Y, LB, RB, Start, Back, Assistant }

        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        delegate uint XInputGetStateDel(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibrary(string lpFileName);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

        XInputGetStateDel getState;
        uint lastPacket = uint.MaxValue;
        ushort prevButtons = 0;
        bool prevUp, prevDown, prevLeft, prevRight;
        DateTime nextUp, nextDown, nextLeft, nextRight;
        bool pendingStart;
        uint slot = 0;
        DateTime nextScan, heldSince;
        readonly DateTime[] emptyUntil = new DateTime[4];
        public bool Connected = false;
        public bool Available { get { return getState != null; } }

        // Quais posicoes tem controle ligado (um bit por posicao). Nao mexe no estado da leitura.
        public int Plugged()
        {
            if (getState == null) return 0;
            int mask = 0;
            XINPUT_STATE st;
            for (uint i = 0; i < 4; i++) if (getState(i, out st) == 0) mask |= 1 << (int)i;
            return mask;
        }

        public Pad()
        {
            foreach (var name in new string[] { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" })
            {
                try
                {
                    IntPtr h = LoadLibrary(name);
                    if (h == IntPtr.Zero) continue;
                    IntPtr p = GetProcAddress(h, "XInputGetState");
                    if (p == IntPtr.Zero) continue;
                    getState = (XInputGetStateDel)Marshal.GetDelegateForFunctionPointer(p, typeof(XInputGetStateDel));
                    break;
                }
                catch { }
            }
        }

        static void Check(ushort pressed, ushort mask, Btn btn, List<Btn> edges)
        {
            if ((pressed & mask) != 0) edges.Add(btn);
        }

        void Repeat(ref bool prev, bool now, DateTime t, Btn btn, List<Btn> edges, ref DateTime next)
        {
            if (now && !prev) { edges.Add(btn); next = t.AddMilliseconds(170); }
            else if (now && prev && t >= next) { edges.Add(btn); next = t.AddMilliseconds((t - heldSince).TotalMilliseconds > 900 ? 32 : 55); }
            prev = now;
        }

        static bool InUse(ref XINPUT_STATE s)
        {
            return s.Gamepad.wButtons != 0 || Math.Abs((int)s.Gamepad.sThumbLX) > 13500 || Math.Abs((int)s.Gamepad.sThumbLY) > 13500;
        }

        public void Poll(List<Btn> edges)
        {
            edges.Clear();
            if (getState == null) { Connected = false; return; }
            XINPUT_STATE st = new XINPUT_STATE();
            uint r = 1;
            try
            {
                if (Connected) r = getState(slot, out st);
                // Procura nas 4 posicoes: outro controle, parado ou virtual, pode estar na frente.
                // Vale o que a pessoa esta mexendo; o que ela solta so perde a vez quando outro e usado.
                bool resting = r != 0 || !InUse(ref st);
                // o mesmo controle pode aparecer em duas posicoes: a outra tem tempo de soltar tambem
                if (!resting) nextScan = DateTime.UtcNow.AddMilliseconds(250);
                else if (DateTime.UtcNow >= nextScan)
                {
                    nextScan = DateTime.UtcNow.AddMilliseconds(r != 0 ? 1000 : 250);
                    for (uint i = 0; i < 4; i++)
                    {
                        // perguntar por uma posicao vazia e lento no Windows: com um controle ligado, so de vez em quando
                        if (r == 0 && (i == slot || DateTime.UtcNow < emptyUntil[i])) continue;
                        XINPUT_STATE other;
                        if (getState(i, out other) != 0) { emptyUntil[i] = DateTime.UtcNow.AddSeconds(3); continue; }
                        bool used = InUse(ref other);
                        if (r == 0 && !used) continue;
                        st = other; slot = i; r = 0;
                        lastPacket = uint.MaxValue;
                        prevButtons = 0; prevUp = prevDown = prevLeft = prevRight = false; pendingStart = false;
                        if (used) break;
                    }
                }
            }
            catch { getState = null; Connected = false; return; }
            if (r != 0)
            {
                Connected = false;
                prevButtons = 0; prevUp = prevDown = prevLeft = prevRight = false; pendingStart = false;
                return;
            }
            Connected = true;
            if (st.dwPacketNumber != lastPacket)
            {
                lastPacket = st.dwPacketNumber;
                ushort b = st.Gamepad.wButtons;
                ushort pressed = (ushort)(b & ~prevButtons);
                ushort released = (ushort)(prevButtons & ~b);
                prevButtons = b;
                Check(pressed, 0x1000, Btn.A, edges);
                Check(pressed, 0x2000, Btn.B, edges);
                Check(pressed, 0x4000, Btn.X, edges);
                // Start age ao soltar, para nao abrir a ajuda ao fazer Start + Y
                if ((pressed & 0x0010) != 0) pendingStart = true;
                Check(pressed, 0x0100, Btn.LB, edges);
                Check(pressed, 0x0200, Btn.RB, edges);
                Check(pressed, 0x0020, Btn.Back, edges);
                // Start + Y (em qualquer ordem) abre o menu rapido; Start sozinho age ao soltar
                if ((b & 0x8010) == 0x8010 && (pressed & 0x8010) != 0) { edges.Add(Btn.Assistant); pendingStart = false; }
                else Check(pressed, 0x8000, Btn.Y, edges);
                if (pendingStart && (released & 0x0010) != 0) { edges.Add(Btn.Start); pendingStart = false; }
            }
            DateTime now = DateTime.UtcNow;
            short lx = st.Gamepad.sThumbLX, ly = st.Gamepad.sThumbLY;
            ushort wb = st.Gamepad.wButtons;
            bool up = (wb & 0x0001) != 0 || ly > 13500;
            bool down = (wb & 0x0002) != 0 || ly < -13500;
            bool left = (wb & 0x0004) != 0 || lx < -13500;
            bool right = (wb & 0x0008) != 0 || lx > 13500;
            if (!(up || down || left || right)) heldSince = now;
            Repeat(ref prevUp, up, now, Btn.Up, edges, ref nextUp);
            Repeat(ref prevDown, down, now, Btn.Down, edges, ref nextDown);
            Repeat(ref prevLeft, left, now, Btn.Left, edges, ref nextLeft);
            Repeat(ref prevRight, right, now, Btn.Right, edges, ref nextRight);
        }
    }
}
