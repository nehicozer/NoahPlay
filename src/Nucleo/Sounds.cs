using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace NoahPlay
{
    // Sons de interface. Os .wav ficam em assets\sons (criados por ferramentas\sons\gerar_sons.py)
    // e vao embutidos no executavel. Uso: Sounds.Play("mover"); Sounds.Volume = 40;
    //
    // A saida de audio fica aberta enquanto o app esta em uso, entao o som sai sem o atraso de
    // abrir o dispositivo a cada toque. So um som toca por vez: o novo apaga o anterior com uma
    // descida curtinha, sem sobrepor e sem estalo.
    public static class Sounds
    {
        private const int SampleRate = 44100;
        private const int BlockSamples = 441;       // 10 ms por bloco
        private const int BlockCount = 4;           // 40 ms na fila
        private const int IdleBlocks = 3000;        // 30 s sem som: fecha a saida de audio
        private const int VolumeReference = 70;     // neste volume o som sai como nas previas
        private const int RapidGapMs = 150;         // trocas mais juntas que isso = rolagem rapida
        private const int RapidEveryMs = 75;        // intervalo minimo entre dois "toc" na rolagem rapida
        private const int RepeatGuardMs = 45;       // o mesmo som repetido antes disso e descartado

        private class Voice
        {
            public short[] Data;
            public int Position;
            public float Gain;
            public int FadeTotal;                   // 0 = tocando normalmente
            public int FadeLeft;
        }

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, short[]> Cache = new Dictionary<string, short[]>();
        private static readonly Dictionary<string, long> LastPlayed = new Dictionary<string, long>();
        private static readonly List<Voice> Voices = new List<Voice>();
        private static readonly AutoResetEvent Wake = new AutoResetEvent(false);
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static Thread engine;
        private static int volume = 70;
        private static bool enabled = true;
        private static bool secondStep;
        private static long lastMoveAsked = -100000, lastMovePlayed = -100000;

        public static int Volume
        {
            get { lock (Sync) { return volume; } }
            set { lock (Sync) { volume = Math.Max(0, Math.Min(100, value)); } }
        }

        public static bool Enabled
        {
            get { lock (Sync) { return enabled; } }
            set
            {
                lock (Sync) { enabled = value; }
                if (!value) FadeOut(60);
            }
        }

        // Nomes: mover, categoria, abertura, abrir, fechar, confirmar, voltar, favoritar, aviso, erro.
        // A rolagem rapida e percebida aqui: basta pedir "mover" a cada troca de jogo.
        public static void Play(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                lock (Sync)
                {
                    if (!enabled || volume == 0) return;
                    long now = Clock.ElapsedMilliseconds;
                    string file = name;
                    if (name == "mover")
                    {
                        bool rapid = now - lastMoveAsked < RapidGapMs;
                        lastMoveAsked = now;
                        if (rapid && now - lastMovePlayed < RapidEveryMs) return;
                        lastMovePlayed = now;
                        if (rapid) file = "rapido";
                        else { file = secondStep ? "mover_2" : "mover_1"; secondStep = !secondStep; }
                    }
                    else
                    {
                        long previous;
                        if (LastPlayed.TryGetValue(name, out previous) && now - previous < RepeatGuardMs) return;
                        LastPlayed[name] = now;
                    }
                    short[] data = Load(file);
                    if (data == null) return;
                    foreach (Voice old in Voices) StartFade(old, old.Data.Length > SampleRate ? 80 : 5);
                    Voice voice = new Voice();
                    voice.Data = data;
                    voice.Gain = (float)volume / VolumeReference;
                    Voices.Add(voice);
                    if (engine == null)
                    {
                        engine = new Thread(EngineLoop);
                        engine.IsBackground = true;
                        engine.Priority = ThreadPriority.Highest;
                        engine.Start();
                    }
                }
                Wake.Set();
            }
            catch { /* Som opcional: falhas de audio nao afetam a interface. */ }
        }

        // Apaga aos poucos o que estiver tocando (ex.: abertura pulada, jogo assumindo a tela).
        public static void FadeOut(int milliseconds)
        {
            lock (Sync) { foreach (Voice v in Voices) StartFade(v, milliseconds); }
        }

        // Deixa todos os sons na memoria para o primeiro toque nao esperar.
        public static void Preload()
        {
            try
            {
                lock (Sync)
                {
                    foreach (string file in new string[] { "mover_1", "mover_2", "rapido", "categoria", "abertura",
                        "abrir", "fechar", "confirmar", "voltar", "favoritar", "aviso", "erro" }) Load(file);
                }
            }
            catch { }
        }

        private static void StartFade(Voice v, int milliseconds)
        {
            int samples = Math.Max(1, SampleRate * milliseconds / 1000);
            if (v.FadeTotal > 0 && v.FadeLeft <= samples) return; // ja esta sumindo mais rapido
            if (v.FadeTotal > 0) v.Gain *= (float)v.FadeLeft / v.FadeTotal;
            v.FadeTotal = samples;
            v.FadeLeft = samples;
        }

        private static short[] Load(string file)
        {
            short[] data;
            if (Cache.TryGetValue(file, out data)) return data;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("som_" + file + ".wav"))
            {
                if (s != null && s.Length > 44)
                {
                    byte[] raw = new byte[s.Length];
                    int read = 0, n;
                    while (read < raw.Length && (n = s.Read(raw, read, raw.Length - read)) > 0) read += n;
                    data = new short[(read - 44) / 2]; // cabecalho padrao de 44 bytes; mono, 16 bits, 44,1 kHz
                    Buffer.BlockCopy(raw, 44, data, 0, data.Length * 2);
                }
            }
            Cache[file] = data;
            return data;
        }

        // Mistura o proximo bloco. Devolve false quando nao ha nada tocando.
        private static bool Fill(float[] mix, short[] block)
        {
            Array.Clear(mix, 0, mix.Length);
            bool any;
            lock (Sync)
            {
                any = Voices.Count > 0;
                for (int k = Voices.Count - 1; k >= 0; k--)
                {
                    Voice v = Voices[k];
                    bool finished = false;
                    for (int i = 0; i < mix.Length; i++)
                    {
                        if (v.Position >= v.Data.Length) { finished = true; break; }
                        float gain = v.Gain;
                        if (v.FadeTotal > 0)
                        {
                            if (v.FadeLeft <= 0) { finished = true; break; }
                            gain *= (float)v.FadeLeft-- / v.FadeTotal;
                        }
                        mix[i] += v.Data[v.Position++] * gain;
                    }
                    if (finished) Voices.RemoveAt(k);
                }
            }
            for (int i = 0; i < mix.Length; i++)
                block[i] = (short)Math.Max(-32768f, Math.Min(32767f, mix[i]));
            return any;
        }

        // ================= saida de audio (winmm) =================

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WaveFormat
        {
            public short Tag, Channels;
            public int SamplesPerSec, AvgBytesPerSec;
            public short BlockAlign, BitsPerSample, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public int BufferLength, BytesRecorded;
            public IntPtr User;
            public int Flags, Loops;
            public IntPtr Next, Reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr device, IntPtr id, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr device);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr device);
        private const int CALLBACK_EVENT = 0x00050000, WHDR_DONE = 0x1;
        private static readonly IntPtr WAVE_MAPPER = new IntPtr(-1);

        private static void EngineLoop()
        {
            while (true)
            {
                Wake.WaitOne();
                lock (Sync) { if (Voices.Count == 0) continue; }
                try { RunDevice(); } catch { }
                // so sobra som aqui se a saida falhou: descarta para nao tocar atrasado depois
                lock (Sync) { if (deviceFailed) Voices.Clear(); }
            }
        }

        private static bool deviceFailed;

        private static void RunDevice()
        {
            deviceFailed = true;
            WaveFormat format = new WaveFormat();
            format.Tag = 1; format.Channels = 1; format.SamplesPerSec = SampleRate;
            format.AvgBytesPerSec = SampleRate * 2; format.BlockAlign = 2; format.BitsPerSample = 16;
            int headerSize = Marshal.SizeOf(typeof(WaveHeader));
            int flagsAt = (int)Marshal.OffsetOf(typeof(WaveHeader), "Flags");
            IntPtr device;
            using (AutoResetEvent done = new AutoResetEvent(false))
            {
                if (waveOutOpen(out device, WAVE_MAPPER, ref format, done.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT) != 0) return;
                IntPtr[] headers = new IntPtr[BlockCount];
                IntPtr[] buffers = new IntPtr[BlockCount];
                bool[] prepared = new bool[BlockCount];
                try
                {
                    for (int i = 0; i < BlockCount; i++)
                    {
                        buffers[i] = Marshal.AllocHGlobal(BlockSamples * 2);
                        headers[i] = Marshal.AllocHGlobal(headerSize);
                        WaveHeader h = new WaveHeader();
                        h.Data = buffers[i];
                        h.BufferLength = BlockSamples * 2;
                        Marshal.StructureToPtr(h, headers[i], false);
                        if (waveOutPrepareHeader(device, headers[i], headerSize) != 0) return;
                        prepared[i] = true;
                    }
                    float[] mix = new float[BlockSamples];
                    short[] block = new short[BlockSamples];
                    int queued = 0, next = 0, quiet = 0, stalled = 0;
                    while (true)
                    {
                        // os blocos terminam na mesma ordem em que foram enviados
                        while (queued < BlockCount || (Marshal.ReadInt32(headers[next], flagsAt) & WHDR_DONE) != 0)
                        {
                            quiet = Fill(mix, block) ? 0 : quiet + 1;
                            if (quiet > IdleBlocks) { deviceFailed = false; return; }
                            Marshal.Copy(block, 0, buffers[next], BlockSamples);
                            if (waveOutWrite(device, headers[next], headerSize) != 0) return;
                            if (queued < BlockCount) queued++;
                            next = (next + 1) % BlockCount;
                            stalled = 0;
                        }
                        // sem resposta por 1 s (ex.: TV ou fone desligado): fecha e reabre no proximo som
                        if (!done.WaitOne(100) && ++stalled >= 10) return;
                    }
                }
                finally
                {
                    waveOutReset(device);
                    for (int i = 0; i < BlockCount; i++)
                    {
                        if (prepared[i]) waveOutUnprepareHeader(device, headers[i], headerSize);
                        if (headers[i] != IntPtr.Zero) Marshal.FreeHGlobal(headers[i]);
                        if (buffers[i] != IntPtr.Zero) Marshal.FreeHGlobal(buffers[i]);
                    }
                    waveOutClose(device);
                }
            }
        }
    }
}
