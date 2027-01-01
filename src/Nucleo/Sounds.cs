using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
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
    //
    // Na TV (transmissao do Sunshine aberta) os mesmos sons saem com um ajuste proprio: menos grave,
    // que a caixa da TV distorce, volume mais alto e uma fila maior, que aguenta o PC ocupado com o
    // video. No computador nada disso se aplica.
    public static class Sounds
    {
        private const int SampleRate = 44100;
        private const int BlockSamples = 441;       // 10 ms por bloco
        private const int PcBlocks = 4;             // 40 ms na fila
        private const int TvBlocks = 8;             // 80 ms na fila durante a transmissao
        private const double TvLowCut = 200;        // Hz: abaixo disso o som vai sumindo na TV
        private const float TvGain = 4f;            // +12 dB: o som mais forte, no volume 100, ainda fica 3 dB abaixo do limite
        private const int SunshineAudioPort = 48000, SunshineVideoPort = 47998; // so abertas durante a transmissao
        private const int TvCheckMs = 2000;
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
        private static Timer tvTimer;
        private static bool tvSeen, tvLogged;
        private static volatile bool tvOn, front;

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
                    StartEngine();
                }
                Wake.Set();
            }
            catch { /* Som opcional: falhas de audio nao afetam a interface. */ }
        }

        // Noah na frente: durante a transmissao a saida fica aberta (em silencio), porque abrir o audio
        // no meio do caminho ate a TV corta ou estala o comeco do som. Com um jogo na frente, fecha.
        public static bool Front
        {
            set
            {
                front = value;
                if (value && tvOn) Wake.Set();
            }
        }

        // Passa a acompanhar se ha uma transmissao para a TV.
        public static void WatchTv()
        {
            lock (Sync)
            {
                if (tvTimer != null) return;
                tvTimer = new Timer(delegate { CheckTv(); }, null, Timeout.Infinite, Timeout.Infinite);
                tvTimer.Change(0, Timeout.Infinite);
            }
        }

        private static void CheckTv()
        {
            try
            {
                bool now = StreamingToTv();
                // vale depois de duas leituras iguais: o Sunshine ainda troca a saida de audio ao conectar
                if (now == tvSeen && now != tvOn)
                {
                    lock (Sync) { tvOn = now; StartEngine(); }
                }
                tvSeen = now;
                if (tvOn && front) Wake.Set(); // tambem tenta de novo se a saida falhou
            }
            catch (Exception ex)
            {
                if (!tvLogged) { tvLogged = true; Log.Error("som na TV", ex); }
            }
            finally { tvTimer.Change(TvCheckMs, Timeout.Infinite); }
        }

        public static bool StreamingToTv()
        {
            bool audio = false, video = false;
            foreach (IPEndPoint e in IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners())
            {
                if (e.Port == SunshineAudioPort) audio = true;
                else if (e.Port == SunshineVideoPort) video = true;
            }
            return audio && video;
        }

        private static bool KeepOpen { get { return tvOn && front; } }

        // chamar com Sync travado
        private static void StartEngine()
        {
            if (engine != null) return;
            engine = new Thread(EngineLoop);
            engine.IsBackground = true;
            engine.Priority = ThreadPriority.Highest;
            engine.Start();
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
        private static bool Fill(float[] mix, short[] block, LowCut tv)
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
            if (tv != null) tv.Apply(mix, TvGain);
            for (int i = 0; i < mix.Length; i++)
                block[i] = (short)Math.Max(-32768f, Math.Min(32767f, mix[i]));
            return any;
        }

        // Corta os graves (passa-altas de 2a ordem, Butterworth) e aplica o ganho.
        private class LowCut
        {
            private readonly double b0, b1, a1, a2;
            private double x1, x2, y1, y2;

            public LowCut(double hz)
            {
                double w = 2 * Math.PI * hz / SampleRate, cos = Math.Cos(w), alpha = Math.Sin(w) / Math.Sqrt(2), a0 = 1 + alpha;
                b0 = (1 + cos) / 2 / a0;
                b1 = -(1 + cos) / a0;
                a1 = -2 * cos / a0;
                a2 = (1 - alpha) / a0;
            }

            public void Apply(float[] mix, float gain)
            {
                for (int i = 0; i < mix.Length; i++)
                {
                    double x = mix[i], y = b0 * (x + x2) + b1 * x1 - a1 * y1 - a2 * y2;
                    if (Math.Abs(y) < 1e-6) y = 0; // silencio de verdade depois do som
                    x2 = x1; x1 = x;
                    y2 = y1; y1 = y;
                    mix[i] = (float)(y * gain);
                }
            }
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
                lock (Sync) { if (Voices.Count == 0 && !KeepOpen) continue; }
                try { RunDevice(); } catch { }
                // so sobra som aqui se a saida falhou: descarta para nao tocar atrasado depois
                lock (Sync) { if (deviceFailed) Voices.Clear(); }
            }
        }

        private static bool deviceFailed;
        private static volatile int outputChange;

        // A saida do programa mudou (TV ou monitor): o som ja aberto so muda reabrindo.
        public static void Reopen() { outputChange++; Wake.Set(); }

        private static void RunDevice()
        {
            deviceFailed = true;
            bool tv = tvOn;
            int change = outputChange;
            int blockCount = tv ? TvBlocks : PcBlocks, gaps = 0;
            LowCut cut = tv ? new LowCut(TvLowCut) : null;
            WaveFormat format = new WaveFormat();
            format.Tag = 1; format.Channels = 1; format.SamplesPerSec = SampleRate;
            format.AvgBytesPerSec = SampleRate * 2; format.BlockAlign = 2; format.BitsPerSample = 16;
            int headerSize = Marshal.SizeOf(typeof(WaveHeader));
            int flagsAt = (int)Marshal.OffsetOf(typeof(WaveHeader), "Flags");
            IntPtr device;
            using (AutoResetEvent done = new AutoResetEvent(false))
            {
                if (waveOutOpen(out device, WAVE_MAPPER, ref format, done.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT) != 0) return;
                IntPtr[] headers = new IntPtr[blockCount];
                IntPtr[] buffers = new IntPtr[blockCount];
                bool[] prepared = new bool[blockCount];
                try
                {
                    for (int i = 0; i < blockCount; i++)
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
                        // comecou ou terminou uma transmissao: reabre com o ajuste certo
                        if (tv != tvOn || change != outputChange) { deviceFailed = false; Wake.Set(); return; }
                        if (tv && queued == blockCount && AllDone(headers, flagsAt)) gaps++;
                        // os blocos terminam na mesma ordem em que foram enviados
                        while (queued < blockCount || (Marshal.ReadInt32(headers[next], flagsAt) & WHDR_DONE) != 0)
                        {
                            quiet = Fill(mix, block, cut) || KeepOpen ? 0 : quiet + 1;
                            if (quiet > IdleBlocks) { deviceFailed = false; return; }
                            Marshal.Copy(block, 0, buffers[next], BlockSamples);
                            if (waveOutWrite(device, headers[next], headerSize) != 0) return;
                            if (queued < blockCount) queued++;
                            next = (next + 1) % blockCount;
                            stalled = 0;
                        }
                        // sem resposta por 1 s (ex.: TV ou fone desligado): fecha e reabre no proximo som
                        if (!done.WaitOne(100) && ++stalled >= 10) return;
                    }
                }
                finally
                {
                    waveOutReset(device);
                    for (int i = 0; i < blockCount; i++)
                    {
                        if (prepared[i]) waveOutUnprepareHeader(device, headers[i], headerSize);
                        if (headers[i] != IntPtr.Zero) Marshal.FreeHGlobal(headers[i]);
                        if (buffers[i] != IntPtr.Zero) Marshal.FreeHGlobal(buffers[i]);
                    }
                    waveOutClose(device);
                    if (gaps > 0) Log.WriteLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] som na TV: a fila esvaziou " + gaps + " vez(es)");
                }
            }
        }

        // a fila inteira ja tocou: o PC atrasou e o som falhou neste ponto
        private static bool AllDone(IntPtr[] headers, int flagsAt)
        {
            foreach (IntPtr h in headers) if ((Marshal.ReadInt32(h, flagsAt) & WHDR_DONE) == 0) return false;
            return true;
        }
    }
}
