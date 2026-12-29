// ============================================================
//  NOAH PLAY - qualidade da imagem na TV
//  O Sunshine conta ao programa que ele abre qual resolucao o
//  Moonlight pediu. O Moonlight vem em 720p: a imagem do PC e
//  encolhida e a TV estica de volta, e os textos ficam borrados.
//  Aqui isso vai para o log e vira um aviso, uma vez por mudanca.
// ============================================================
using System;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace NoahPlay
{
    public static class TvImage
    {
        const string New = " novo"; // resolucao que ainda nao foi avaliada pela janela
        static string FilePath { get { return Path.Combine(Tv.Folder, "tv-imagem.txt"); } }

        // chamado pelo Noah que o Sunshine abre (--tv), antes de a janela aparecer
        public static void Save()
        {
            int w = Number("SUNSHINE_CLIENT_WIDTH"), h = Number("SUNSHINE_CLIENT_HEIGHT");
            if (w <= 0 || h <= 0) return;
            string size = w + "x" + h;
            Log.WriteLine("[TV] o Moonlight pediu a imagem em " + size + " a " + Number("SUNSHINE_CLIENT_FPS") + " fps");
            try
            {
                string before = File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : "";
                if (before != size) File.WriteAllText(FilePath, size + New);
            }
            catch (Exception ex) { Log.Error("resolucao da TV", ex); }
        }

        // Aviso para mostrar na tela, ou null se a imagem chega inteira ou se ele ja foi dado.
        public static string Warning(Size screen)
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                string text = File.ReadAllText(FilePath).Trim();
                if (!text.EndsWith(New, StringComparison.Ordinal)) return null;
                string size = text.Substring(0, text.Length - New.Length);
                File.WriteAllText(FilePath, size);
                string[] part = size.Split('x');
                return part.Length == 2 ? Text(Parse(part[0]), Parse(part[1]), screen) : null;
            }
            catch (Exception ex) { Log.Error("aviso da imagem na TV", ex); return null; }
        }

        // So pede ate 1080p: acima disso o Fire Stick e a rede podem nao acompanhar.
        internal static string Text(int w, int h, Size screen)
        {
            if (w <= 0 || h <= 0 || h >= Math.Min(1080, screen.Height)) return null;
            return "A TV está recebendo a imagem em " + w + " × " + h + ". Para textos nítidos, escolha 1080p nas configurações do Moonlight.";
        }

        // Tamanho para a tela so da TV: o que o Moonlight pediu, entre os que a tela virtual oferece.
        internal static string ScreenSize()
        {
            try
            {
                string size = File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : "";
                if (size.EndsWith(New, StringComparison.Ordinal)) size = size.Substring(0, size.Length - New.Length);
                if (size == "2560x1440" || size == "3840x2160") return size;
            }
            catch (Exception ex) { Log.Error("tamanho da tela da TV", ex); }
            return "1920x1080";
        }

        static int Number(string name) { return Parse(Environment.GetEnvironmentVariable(name)); }

        static int Parse(string text)
        {
            int n;
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0;
        }
    }
}
