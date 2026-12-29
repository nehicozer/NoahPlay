// ============================================================
//  NOAH PLAY - melhor imagem no Moonlight da TV
//  O Moonlight vem em 720p e nao tem como receber ajustes de outro
//  programa. O Noah faz o que a pessoa faria: abre as configuracoes
//  dele na TV e escolhe a resolucao e a taxa de bits que o aparelho,
//  o PC e a rede aguentam. Uma vez por aparelho (o F7 repete), e so
//  para cima: uma escolha melhor da pessoa nunca e baixada.
//
//  A tela e lida pelo Android (uiautomator), pela ordem dos itens e
//  pelo que aparece neles, entao vale em qualquer idioma. Se algo nao
//  estiver como esperado, sai sem mudar nada e o aviso de TvImage
//  explica o passo quando a imagem chegar baixa.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace NoahPlay
{
    internal sealed class Moonlight
    {
        const string App = "com.limelight", Dump = "/data/local/tmp/noah-tela.xml";
        const int SeekMax = 150; // Mbps no fim da barra do Moonlight
        const int ResolutionRow = 1, BitrateRow = 3; // titulos da tela: categoria, resolucao, quadros, taxa

        sealed class Node { public string Id, Text, Kind; public bool Checked; public Rectangle Area; }

        readonly Func<string, string> shell;
        internal static int StepMs = 700; // tempo para a tela da TV assentar

        Moonlight(Func<string, string> shell) { this.shell = shell; }

        static string DoneFile { get { return Path.Combine(Tv.Folder, "tv-moonlight.txt"); } }

        // again = o F7 pede de novo mesmo que ja tenha sido feito neste aparelho
        public static void Tune(Func<string, string> shell, Size pc, bool again)
        {
            try
            {
                string device = shell("settings get secure android_id").Trim();
                if (!again && Done(device)) return;
                if (!Free(shell)) return; // fica para a proxima vez
                int height = BestHeight(MaxHeight(shell("dumpsys display")), pc.Height, LinkSpeed(shell("dumpsys wifi")));
                int rate = BestRate(height, LinkSpeed(shell("dumpsys wifi")));
                string result = height < 1080 ? "a TV nao passa de " + height + "p" : new Moonlight(shell).Apply(height, rate);
                Log.WriteLine("[TV] ajuste do Moonlight: " + result);
                File.WriteAllText(DoneFile, device);
            }
            catch (Exception ex) { Log.Error("ajuste do Moonlight", ex); }
        }

        static bool Done(string device)
        {
            return File.Exists(DoneFile) && File.ReadAllText(DoneFile).Trim() == device;
        }

        // acordada e na tela inicial, nos ajustes da TV (onde a pessoa liga o ADB), no Moonlight parado ou no nosso aplicativo: nunca por cima de um filme ou jogo
        static bool Free(Func<string, string> shell)
        {
            if (shell("dumpsys power | grep mWakefulness=").IndexOf("Awake", StringComparison.Ordinal) < 0) return false;
            string front = shell("dumpsys activity activities | grep ResumedActivity");
            if (front.IndexOf(App + "/.Game", StringComparison.Ordinal) >= 0) return false;
            return Regex.IsMatch(front, "launcher|com\\.amazon\\.tv\\.settings|com\\.limelight|com\\.noahplay", RegexOptions.IgnoreCase);
        }

        // ================= o que o aparelho aguenta =================

        internal static int MaxHeight(string display)
        {
            int best = 0;
            foreach (Match m in Regex.Matches(display, @"width=(\d+), height=(\d+)|\b(\d{3,4}) ?x ?(\d{3,4})\b"))
            {
                bool named = m.Groups[1].Success;
                int a = int.Parse(m.Groups[named ? 1 : 3].Value), b = int.Parse(m.Groups[named ? 2 : 4].Value);
                best = Math.Max(best, Math.Min(a, b));
            }
            return best;
        }

        // Mbps da ligacao Wi-Fi; 0 = no cabo ou nao informado
        internal static int LinkSpeed(string wifi)
        {
            Match m = Regex.Match(wifi, @"Link speed: (\d+) ?Mbps", RegexOptions.IgnoreCase);
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        // 4K so quando a TV, a tela do PC e a rede acompanham: ampliar 1080p para 4K so gasta rede
        internal static int BestHeight(int tv, int pc, int link)
        {
            if (tv >= 2160 && pc >= 2160 && link >= 200) return 2160;
            return tv <= 0 ? 1080 : Math.Min(1080, tv);
        }

        // 0 = a taxa que o proprio Moonlight escolhe (20 em 1080p, 80 em 4K)
        internal static int BestRate(int height, int link)
        {
            if (height != 1080) return 0;
            return link == 0 || link >= 150 ? 50 : link >= 65 ? 30 : 0;
        }

        // ================= a tela de configuracoes =================

        string Apply(int height, int rate)
        {
            try
            {
                shell("am start -f 0x10008000 -n " + App + "/.PcView");
                Node gear = Wait(delegate(List<Node> s) { return s.Find(delegate(Node n) { return n.Id == App + ":id/settingsButton"; }); });
                if (gear == null) return "a tela inicial do Moonlight nao apareceu";
                Tap(gear);
                string resolution = SetResolution(height);
                if (resolution == null) return "a lista de resolucao nao foi reconhecida; nada mudou";
                if (rate == 0) return resolution;
                return resolution + ", " + (SetRate(rate) ?? "taxa de bits nao reconhecida");
            }
            finally { shell("input keyevent 3"); } // volta para a tela inicial da TV
        }

        string SetResolution(int height)
        {
            Node row = Wait(delegate(List<Node> s) { return Row(s, ResolutionRow); });
            if (row == null) return null;
            Tap(row);
            List<Node> list = null;
            Node full = Wait(delegate(List<Node> s) { list = Choices(s); return Named(list, "1080"); });
            if (full == null) { Back(); return null; }
            Node target = height >= 2160 ? Named(list, "4K") ?? full : full;
            int now = list.FindIndex(delegate(Node n) { return n.Checked; });
            if (now < 0) { Back(); return null; }
            if (now >= list.IndexOf(target)) { Back(); return "resolucao mantida em " + list[now].Text; }
            Tap(target); // escolher ja fecha a lista
            return "resolucao de " + list[now].Text + " para " + target.Text;
        }

        // A barra vai de 0 a 150 Mbps: toca no ponto certo e corrige pelo numero que aparece.
        string SetRate(int rate)
        {
            Node row = Wait(delegate(List<Node> s) { return Row(s, BitrateRow); });
            if (row == null) return null;
            Tap(row);
            double before = -1, value = -1;
            float x = -1;
            for (int i = 0; i < 5; i++)
            {
                List<Node> screen = null;
                Node bar = Wait(delegate(List<Node> s) { screen = s; return s.Find(delegate(Node n) { return n.Kind.EndsWith("SeekBar", StringComparison.Ordinal); }); });
                if (bar == null || !Rate(screen, out value)) { Back(); return null; }
                if (before < 0) before = value;
                if (before >= rate * 0.9) { Back(); return "taxa mantida em " + Number(before) + " Mbps"; }
                if (Math.Abs(value - rate) <= rate * 0.1)
                {
                    Node ok = screen.Find(delegate(Node n) { return n.Id == "android:id/button1"; });
                    if (ok == null) break;
                    Tap(ok);
                    return "taxa de " + Number(before) + " para " + Number(value) + " Mbps";
                }
                x = x < 0 ? bar.Area.Left + bar.Area.Width * (float)rate / SeekMax : x + bar.Area.Width * (float)(rate - value) / SeekMax;
                if (x <= bar.Area.Left || x >= bar.Area.Right) break;
                Tap((int)x, bar.Area.Top + bar.Area.Height / 2);
            }
            Back(); // sem confirmar, nada muda
            return null;
        }

        static Node Row(List<Node> screen, int index)
        {
            var titles = screen.FindAll(delegate(Node n) { return n.Id == "android:id/title"; });
            return titles.Count > BitrateRow ? titles[index] : null;
        }

        static List<Node> Choices(List<Node> screen)
        {
            return screen.FindAll(delegate(Node n) { return n.Kind.EndsWith("CheckedTextView", StringComparison.Ordinal); });
        }

        static Node Named(List<Node> list, string start)
        {
            return list.Find(delegate(Node n) { return n.Text.StartsWith(start, StringComparison.OrdinalIgnoreCase); });
        }

        static bool Rate(List<Node> screen, out double value)
        {
            foreach (Node n in screen)
            {
                Match m = Regex.Match(n.Text, @"^(\d+\.\d) \D+$"); // "20.0 Mbps"
                if (m.Success) { value = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); return true; }
            }
            value = 0;
            return false;
        }

        static string Number(double n) { return n.ToString("0.#", CultureInfo.InvariantCulture); }

        // ================= ver e tocar =================

        Node Wait(Func<List<Node>, Node> find)
        {
            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(StepMs);
                Node n = find(Read());
                if (n != null) return n;
            }
            return null;
        }

        List<Node> Read()
        {
            string xml = shell("uiautomator dump " + Dump + " >/dev/null 2>&1; cat " + Dump + "; rm " + Dump);
            return Parse(xml);
        }

        static List<Node> Parse(string xml)
        {
            var list = new List<Node>();
            int start = xml.IndexOf("<?xml", StringComparison.Ordinal), end = xml.LastIndexOf('>');
            if (start < 0 || end < start) return list; // tela ainda mudando
            var doc = new XmlDocument();
            doc.XmlResolver = null;
            try { doc.LoadXml(xml.Substring(start, end - start + 1)); } catch (XmlException) { return list; }
            foreach (XmlElement e in doc.GetElementsByTagName("node"))
            {
                if (e.GetAttribute("package") != App) continue;
                Match m = Regex.Match(e.GetAttribute("bounds"), @"^\[(\d+),(\d+)\]\[(\d+),(\d+)\]$");
                if (!m.Success) continue;
                var n = new Node();
                n.Id = e.GetAttribute("resource-id");
                n.Text = e.GetAttribute("text");
                n.Kind = e.GetAttribute("class");
                n.Checked = e.GetAttribute("checked") == "true";
                n.Area = Rectangle.FromLTRB(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value));
                list.Add(n);
            }
            return list;
        }

        void Tap(Node n) { Tap(n.Area.Left + n.Area.Width / 2, n.Area.Top + n.Area.Height / 2); }
        void Tap(int x, int y) { shell("input tap " + x + " " + y); }
        void Back() { shell("input keyevent 4"); }
    }
}
