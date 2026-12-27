using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace NoahPlay
{
    // Sons de interface sintetizados em PCM/WAV, sem arquivos no disco.
    // Uso: Sounds.Play("mover"); Sounds.Volume = 40; Sounds.Enabled = false;
    public static class Sounds
    {
        private const int SampleRate = 22050;
        private static readonly object Sync = new object();
        private static readonly string[] Names = {
            "mover", "confirmar", "voltar", "categoria", "favoritar", "abrir", "aviso", "erro"
        };
        private static readonly int[] Durations = { 42, 95, 85, 78, 125, 170, 160, 185 };
        private static readonly double[] Frequencies = { 660, 740, 440, 570, 880, 520, 690, 310 };
        private static readonly Dictionary<string, SoundPlayer> Players = new Dictionary<string, SoundPlayer>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<MemoryStream> Streams = new List<MemoryStream>();
        private static readonly Dictionary<string, long> LastPlayed = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private static int volume = 35;
        private static bool enabled = true;

        public static int Volume
        {
            get { lock (Sync) { return volume; } }
            set
            {
                lock (Sync)
                {
                    int next = Math.Max(0, Math.Min(100, value));
                    if (volume == next) return;
                    volume = next;
                    // Os streams antigos continuam vivos para reproducoes assincronas em andamento.
                    Players.Clear();
                }
            }
        }

        public static bool Enabled
        {
            get { lock (Sync) { return enabled; } }
            set { lock (Sync) { enabled = value; } }
        }

        // Nomes: mover, confirmar, voltar, categoria, favoritar, abrir, aviso, erro.
        // SoundPlayer.Play e assincrono. Eventos repetidos sao descartados, nunca enfileirados.
        public static void Play(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                lock (Sync)
                {
                    if (!enabled || volume == 0) return;
                    int index = Array.FindIndex(Names, delegate(string item) {
                        return string.Equals(item, name, StringComparison.OrdinalIgnoreCase);
                    });
                    if (index < 0) return;
                    long now = Environment.TickCount;
                    long previous;
                    int cooldown = index == 0 ? 85 : 45;
                    if (LastPlayed.TryGetValue(Names[index], out previous) &&
                        unchecked((uint)(now - previous)) < (uint)cooldown) return;
                    LastPlayed[Names[index]] = now;
                    SoundPlayer player;
                    if (!Players.TryGetValue(Names[index], out player))
                    {
                        MemoryStream stream = CreateWave(index, volume);
                        Streams.Add(stream);
                        player = new SoundPlayer(stream);
                        Players[Names[index]] = player;
                    }
                    player.Play();
                }
            }
            catch { /* Som opcional: falhas de audio nao afetam a interface. */ }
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
            double gain = 0.15 * level / 100.0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SampleRate;
                double progress = t / duration;
                double attack = Math.Min(1.0, t / 0.004);
                double release = Math.Pow(Math.Max(0.0, 1.0 - progress), 2.0);
                double frequency = Frequencies[index];
                double wave;
                if (index == 0) // mover: toque macio, 42 ms
                    wave = Math.Sin(2.0 * Math.PI * (frequency * t - 85.0 * t * t));
                else if (index == 1 || index == 4) // confirmar/favoritar: duas notas ascendentes
                {
                    double note = progress < 0.48 ? frequency : frequency * 1.25;
                    wave = Math.Sin(2.0 * Math.PI * note * t);
                }
                else if (index == 2 || index == 7) // voltar/erro: contorno descendente
                    wave = Math.Sin(2.0 * Math.PI * (frequency * t - (index == 7 ? 230.0 : 110.0) * t * t));
                else if (index == 3) // categoria: pequeno deslizamento ascendente
                    wave = Math.Sin(2.0 * Math.PI * (frequency * t + 160.0 * t * t));
                else if (index == 5) // abrir: intervalo ascendente e discreto
                    wave = Math.Sin(2.0 * Math.PI * (progress < 0.52 ? frequency : frequency * 1.5) * t);
                else // aviso: pulsacao dupla
                    wave = Math.Sin(2.0 * Math.PI * frequency * t) * (progress < 0.4 || progress > 0.58 ? 1.0 : 0.15);
                double overtone = 0.14 * Math.Sin(2.0 * Math.PI * frequency * 2.0 * t);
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
