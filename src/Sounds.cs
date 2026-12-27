using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace NoahPlay
{
    // Efeitos sintetizados e pre-carregados em memoria durante a abertura.
    public static class Sounds
    {
        private const int SampleRate = 22050;
        private static readonly object Sync = new object();
        private static readonly string[] Names = { "mover", "confirmar", "voltar", "categoria", "favoritar", "abrir", "aviso", "erro", "selecionar", "jogar", "inicio", "aba", "encerrar" };
        private static readonly int[] Durations = { 38, 95, 85, 78, 125, 170, 160, 185, 42, 135, 520, 115, 340 };
        private static readonly double[] Frequencies = { 720, 740, 440, 570, 880, 520, 690, 310, 980, 610, 185, 560, 480 };
        private static readonly Dictionary<string, SoundPlayer> Players = new Dictionary<string, SoundPlayer>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<MemoryStream> Streams = new List<MemoryStream>();
        private static readonly Dictionary<string, int> LastPlayed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static int volume = 35;
        private static bool enabled = true;
        private static bool initialized;

        public static int Volume
        {
            get { lock (Sync) return volume; }
            set
            {
                lock (Sync)
                {
                    int next = Math.Max(0, Math.Min(100, value));
                    if (volume == next) return;
                    volume = next;
                    Rebuild();
                }
            }
        }

        public static bool Enabled
        {
            get { lock (Sync) return enabled; }
            set { lock (Sync) enabled = value; }
        }

        public static void Initialize()
        {
            lock (Sync)
            {
                if (initialized) return;
                Build();
                initialized = true;
            }
        }

        private static void Rebuild()
        {
            foreach (SoundPlayer player in Players.Values)
            {
                try { player.Stop(); player.Dispose(); } catch { }
            }
            Players.Clear();
            foreach (MemoryStream stream in Streams) try { stream.Dispose(); } catch { }
            Streams.Clear();
            Build();
        }

        private static void Build()
        {
            for (int i = 0; i < Names.Length; i++)
            {
                try
                {
                    MemoryStream stream = CreateWave(i, volume);
                    SoundPlayer player = new SoundPlayer(stream);
                    player.Load();
                    Streams.Add(stream);
                    Players[Names[i]] = player;
                }
                catch { }
            }
        }

        // Reproduz de forma assincrona; nenhum arquivo ou WAV e criado no momento do clique.
        public static void Play(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                lock (Sync)
                {
                    if (!enabled || volume == 0) return;
                    SoundPlayer player;
                    if (!Players.TryGetValue(name, out player)) return;
                    // Sem cooldown: a navegacao responde a cada toque, mesmo em trocas rapidas.
                    LastPlayed[name] = Environment.TickCount;
                    player.Play();
                }
            }
            catch { }
        }

        private static MemoryStream CreateWave(int index, int level)
        {
            int count = SampleRate * Durations[index] / 1000;
            int dataBytes = count * 2;
            MemoryStream stream = new MemoryStream(44 + dataBytes);
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(new char[] { 'R', 'I', 'F', 'F' });
            writer.Write(36 + dataBytes);
            writer.Write(new char[] { 'W', 'A', 'V', 'E' });
            writer.Write(new char[] { 'f', 'm', 't', ' ' });
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(new char[] { 'd', 'a', 't', 'a' });
            writer.Write(dataBytes);

            double duration = (double)count / SampleRate;
            double gain = (index == 10 || index == 12 ? 0.23 : 0.18) * level / 100.0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SampleRate;
                double progress = t / duration;
                double attack = Math.Min(1.0, t / 0.004);
                double release = (index == 10 || index == 12) ? Math.Pow(Math.Max(0.0, 1.0 - progress), 1.45) * Math.Min(1.0, progress * 9.0) : Math.Pow(Math.Max(0.0, 1.0 - progress), 2.0);
                double frequency = Frequencies[index];
                double wave;
                if (index == 0) wave = Math.Sin(2.0 * Math.PI * (frequency * t - 85.0 * t * t));
                else if (index == 1 || index == 4)
                {
                    double note = progress < 0.48 ? frequency : frequency * 1.25;
                    wave = Math.Sin(2.0 * Math.PI * note * t);
                }
                else if (index == 2 || index == 7)
                    wave = Math.Sin(2.0 * Math.PI * (frequency * t - (index == 7 ? 230.0 : 110.0) * t * t));
                else if (index == 3) wave = Math.Sin(2.0 * Math.PI * (frequency * t + 160.0 * t * t));
                else if (index == 8) wave = Math.Sin(2.0 * Math.PI * frequency * t);
                else if (index == 9)
                {
                    double note = progress < 0.42 ? frequency : frequency * 1.34;
                    wave = Math.Sin(2.0 * Math.PI * note * t);
                }
                else if (index == 11)
                {
                    double note = frequency * (1.0 - 0.22 * progress);
                    wave = Math.Sin(2.0 * Math.PI * note * t) * 0.72 +
                        Math.Sin(2.0 * Math.PI * note * 1.5 * t) * 0.28;
                }
                else if (index == 12)
                {
                    double sweep = frequency - 260.0 * progress;
                    double low = Math.Sin(2.0 * Math.PI * (frequency * t - 130.0 * t * t));
                    double chime = Math.Sin(2.0 * Math.PI * (sweep * 1.5) * t);
                    wave = low * 0.68 + chime * 0.32;
                }
                else if (index == 10)
                {
                    // Assinatura original: grave ascendente e brilho de interface se abrindo.
                    double sweep = 185.0 + 620.0 * progress * progress;
                    double low = Math.Sin(2.0 * Math.PI * (185.0 * t + 210.0 * t * t));
                    double high = Math.Sin(2.0 * Math.PI * sweep * t);
                    double shimmer = Math.Sin(2.0 * Math.PI * (sweep * 1.51) * t);
                    wave = low * 0.52 + high * 0.38 + shimmer * 0.10;
                }
                else if (index == 5)
                {
                    double note = progress < 0.52 ? frequency : frequency * 1.5;
                    wave = Math.Sin(2.0 * Math.PI * note * t);
                }
                else wave = Math.Sin(2.0 * Math.PI * frequency * t) * (progress < 0.4 || progress > 0.58 ? 1.0 : 0.15);

                double overtone = (index == 10 || index == 12) ? 0.12 * Math.Sin(2.0 * Math.PI * (frequency + 760.0 * progress) * 2.0 * t) : 0.14 * Math.Sin(2.0 * Math.PI * frequency * 2.0 * t);
                double sample = (wave + overtone) * attack * release * gain;
                sample = Math.Max(-1.0, Math.Min(1.0, sample));
                writer.Write((short)(sample * 32767.0));
            }
            writer.Flush();
            stream.Position = 0;
            return stream;
        }
    }
}