// ============================================================
//  NOAH PLAY - modelo de jogo e configuracao salva
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace NoahPlay
{
    public class Game
    {
        public string Id = "", Title = "", Source = "PC", Badge = "";
        public string Exe = "", Dir = "", Args = "", Url = "", Product = "", Patchline = "";
        public string BannerPath = "", LogoPath = "", IconExe = "", IconPng = "";
        public string Watch = "";       // nomes de processo separados por ;
        public string Note = "", DriveLabel = "", Desc = "";
        public int LaunchMode = 0;      // 0 exe direto | 1 shell/url | 2 riot | 3 explorer shell:AppsFolder
        // o exe existe, mas quem abre e a loja em que o jogo foi instalado (EA app, Ubisoft Connect)
        public bool ByStore { get { return LaunchMode == 0 && !string.IsNullOrEmpty(Url); } }
        public int Tint = -1;           // matiz (0-359) para o cartao quando nao ha banner; -1 = automatico

        // runtime (nao vai para o cache)
        public Bitmap Icon, Banner, Logo;
        public string ArtSource = "", ArtStamp = ""; // arquivo de onde a capa foi lida (tamanho e data)
        public bool Favorite;
        public int PlayCount;
        public long LastPlayed;

        public Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object>();
            d["id"] = Id; d["title"] = Title; d["source"] = Source; d["badge"] = Badge;
            d["exe"] = Exe; d["dir"] = Dir; d["args"] = Args; d["url"] = Url;
            d["product"] = Product; d["patchline"] = Patchline;
            d["banner"] = BannerPath; d["logo"] = LogoPath; d["iconexe"] = IconExe; d["iconpng"] = IconPng;
            d["watch"] = Watch; d["note"] = Note; d["drive"] = DriveLabel; d["desc"] = Desc;
            d["mode"] = LaunchMode; d["tint"] = Tint;
            return d;
        }

        public static Game FromDict(Dictionary<string, object> d)
        {
            var g = new Game();
            if (d == null) return g;
            g.Id = Json.S(d, "id", "");
            g.Title = Json.S(d, "title", "");
            g.Source = Json.S(d, "source", "PC");
            g.Badge = Json.S(d, "badge", "");
            g.Exe = Json.S(d, "exe", "");
            g.Dir = Json.S(d, "dir", "");
            g.Args = Json.S(d, "args", "");
            g.Url = Json.S(d, "url", "");
            g.Product = Json.S(d, "product", "");
            g.Patchline = Json.S(d, "patchline", "");
            g.BannerPath = Json.S(d, "banner", "");
            g.LogoPath = Json.S(d, "logo", "");
            g.IconExe = Json.S(d, "iconexe", "");
            g.IconPng = Json.S(d, "iconpng", "");
            g.Watch = Json.S(d, "watch", "");
            g.Note = Json.S(d, "note", "");
            g.DriveLabel = Json.S(d, "drive", "");
            g.Desc = Json.S(d, "desc", "");
            g.LaunchMode = Json.I(d, "mode", 0);
            g.Tint = Json.I(d, "tint", -1);
            return g;
        }
    }

    public class AppConfig
    {
        public string Dir = "";
        public Dictionary<string, bool> Favorites = new Dictionary<string, bool>();
        public Dictionary<string, int> Plays = new Dictionary<string, int>();
        public Dictionary<string, long> LastPlayed = new Dictionary<string, long>();
        public string LastSelected = "";
        public string LastCategory = "Todos";
        // Tempo de cada etapa da ultima abertura (segundos): pedido -> iniciador,
        // iniciador -> processo do jogo, processo -> janela respondendo, janela -> primeiro plano.
        public Dictionary<string, double[]> LaunchTimes = new Dictionary<string, double[]>();
        // Clicar automaticamente em JOGAR na janela do iniciador (ex.: launcher do Fallout 4).
        public bool SkipLauncher = true;
        public bool SoundOn = true;
        public int SoundVolume = 70;
        // Perfil do jogador e menu inicial: ficam so neste PC.
        public string Nick = "";
        public string Avatar = "";      // nome do arquivo em catalogo\perfil
        public bool HomeMenu = true;    // abrir no menu inicial em vez de ir direto para a biblioteca
        public bool TvPadStart = true;  // ligar um controle no Fire TV abre o Noah na TV
        public bool ManualSeen;         // o manual da primeira abertura ja foi fechado
        // Jogos so de mouse e teclado: a escolha feita a mao manda; o resto e o que a loja respondeu.
        public Dictionary<string, bool> MouseChoice = new Dictionary<string, bool>();
        public Dictionary<string, bool> MouseStore = new Dictionary<string, bool>();

        public string ConfigPath { get { return Path.Combine(Dir, "config.json"); } }
        public string CachePath { get { return Path.Combine(Dir, "cache.json"); } }
        public string CustomDir { get { return Path.Combine(Dir, "Jogos"); } }

        static readonly object FileSync = new object();

        // Grava ao lado e troca de uma vez: se a luz cair no meio, o arquivo antigo continua inteiro.
        // A versao anterior fica em .bak.
        static void WriteSafe(string path, string text)
        {
            lock (FileSync)
            {
                string tmp = path + ".novo";
                File.WriteAllText(tmp, text, Encoding.UTF8);
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true);
                    else File.Move(tmp, path);
                }
                catch (IOException)
                {
                    // outro programa (ex.: antivirus) segurando o arquivo: grava do jeito simples
                    File.WriteAllText(path, text, Encoding.UTF8);
                    File.Delete(tmp);
                }
            }
        }

        // null = arquivo cortado ou estragado
        static Dictionary<string, object> ReadSafe(string path)
        {
            if (!File.Exists(path)) return null;
            string text = File.ReadAllText(path, Encoding.UTF8).Trim();
            return text.StartsWith("{") && text.EndsWith("}") ? Json.Obj(text) : null;
        }

        public static AppConfig Load()
        {
            var c = new AppConfig();
            // Perfil isolado para a copia editavel: favoritos, cache e artes
            // nao sobrescrevem os dados da instalacao original.
            c.Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay");
            try
            {
                if (File.Exists(c.ConfigPath) || File.Exists(c.ConfigPath + ".bak"))
                {
                    var d = ReadSafe(c.ConfigPath);
                    if (d == null)
                    {
                        d = ReadSafe(c.ConfigPath + ".bak");
                        Log.WriteLine("config.json estragado; " + (d != null ? "usando a copia anterior" : "comecando do zero"));
                    }
                    if (d != null)
                    {
                        var favs = Json.GetList(d, "favorites");
                        if (favs != null) foreach (var o in favs) { string id = o as string; if (id != null) c.Favorites[id] = true; }
                        var plays = Json.GetDict(d, "plays");
                        if (plays != null) foreach (var kv in plays) { try { c.Plays[kv.Key] = (int)Math.Round(Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture)); } catch { } }
                        var last = Json.GetDict(d, "lastPlayed");
                        if (last != null) foreach (var kv in last) { try { c.LastPlayed[kv.Key] = (long)Math.Round(Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture)); } catch { } }
                        c.LastSelected = Json.S(d, "lastSelected", "");
                        c.LastCategory = Json.S(d, "lastCategory", "Todos");
                        LoadFlags(d, "mouseChoice", c.MouseChoice);
                        LoadFlags(d, "mouseStore", c.MouseStore);
                        object snd;
                        if (d.TryGetValue("soundOn", out snd) && snd is bool) c.SoundOn = (bool)snd;
                        if (d.TryGetValue("soundVolume", out snd) && snd != null)
                        { try { c.SoundVolume = Math.Max(0, Math.Min(100, (int)Math.Round(Convert.ToDouble(snd, CultureInfo.InvariantCulture)))); } catch { } }
                        c.Nick = Json.S(d, "nick", "");
                        c.Avatar = Json.S(d, "avatar", "");
                        if (d.TryGetValue("homeMenu", out snd) && snd is bool) c.HomeMenu = (bool)snd;
                        if (d.TryGetValue("tvPadStart", out snd) && snd is bool) c.TvPadStart = (bool)snd;
                        if (d.TryGetValue("manualSeen", out snd) && snd is bool) c.ManualSeen = (bool)snd;
                        object sl;
                        if (d.TryGetValue("skipLauncher", out sl) && sl != null)
                        {
                            if (sl is bool) c.SkipLauncher = (bool)sl;
                            else
                            {
                                bool sb;
                                if (bool.TryParse(Convert.ToString(sl, CultureInfo.InvariantCulture), out sb)) c.SkipLauncher = sb;
                            }
                        }
                        var times = Json.GetDict(d, "launchTimes");
                        if (times != null)
                        {
                            foreach (var kv in times)
                            {
                                var arr = kv.Value as List<object>;
                                if (arr == null || arr.Count == 0) continue;
                                var vals = new double[4];
                                for (int i = 0; i < 4; i++)
                                {
                                    double v = 0;
                                    if (i < arr.Count && arr[i] != null)
                                    {
                                        try { v = Convert.ToDouble(arr[i], CultureInfo.InvariantCulture); } catch { }
                                    }
                                    vals[i] = v;
                                }
                                c.LaunchTimes[kv.Key] = vals;
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Error("carregar configuracao", ex); }
            return c;
        }

        static void LoadFlags(Dictionary<string, object> d, string name, Dictionary<string, bool> into)
        {
            var flags = Json.GetDict(d, name);
            if (flags != null) foreach (var kv in flags) if (kv.Value is bool) into[kv.Key] = (bool)kv.Value;
        }

        static Dictionary<string, object> SaveFlags(Dictionary<string, bool> flags)
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in flags) d[kv.Key] = kv.Value;
            return d;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var favs = new List<object>();
                foreach (var kv in Favorites) if (kv.Value) favs.Add(kv.Key);
                var plays = new Dictionary<string, object>();
                foreach (var kv in Plays) plays[kv.Key] = kv.Value;
                var last = new Dictionary<string, object>();
                foreach (var kv in LastPlayed) last[kv.Key] = kv.Value;
                var root = new Dictionary<string, object>();
                root["favorites"] = favs;
                root["plays"] = plays;
                root["lastPlayed"] = last;
                root["lastSelected"] = LastSelected ?? "";
                root["lastCategory"] = LastCategory ?? "Todos";
                root["skipLauncher"] = SkipLauncher;
                root["soundOn"] = SoundOn;
                root["soundVolume"] = SoundVolume;
                root["nick"] = Nick ?? "";
                root["avatar"] = Avatar ?? "";
                root["homeMenu"] = HomeMenu;
                root["tvPadStart"] = TvPadStart;
                root["manualSeen"] = ManualSeen;
                root["mouseChoice"] = SaveFlags(MouseChoice);
                root["mouseStore"] = SaveFlags(MouseStore);
                var times = new Dictionary<string, object>();
                foreach (var kv in LaunchTimes)
                {
                    if (kv.Value == null) continue;
                    var arr = new List<object>();
                    for (int i = 0; i < kv.Value.Length; i++)
                    {
                        double v = kv.Value[i];
                        if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) v = 0;
                        arr.Add(Math.Round(v, 2));
                    }
                    times[kv.Key] = arr;
                }
                root["launchTimes"] = times;
                WriteSafe(ConfigPath, Json.Stringify(root));
            }
            catch (Exception ex) { Log.Error("salvar configuracao", ex); }
        }

        public void SaveCache(List<Game> games)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var arr = new List<object>();
                foreach (var g in games) arr.Add(g.ToDict());
                var root = new Dictionary<string, object>();
                root["games"] = arr;
                WriteSafe(CachePath, Json.Stringify(root));
            }
            catch (Exception ex) { Log.Error("salvar cache de jogos", ex); }
        }

        public List<Game> LoadCache()
        {
            var list = new List<Game>();
            try
            {
                if (!File.Exists(CachePath)) return list;
                var d = Json.Obj(File.ReadAllText(CachePath, Encoding.UTF8));
                var arr = Json.GetList(d, "games");
                if (arr == null) return list;
                foreach (var o in arr)
                {
                    var gd = o as Dictionary<string, object>;
                    if (gd != null) { var g = Game.FromDict(gd); if (!string.IsNullOrEmpty(g.Id)) list.Add(g); }
                }
            }
            catch (Exception ex) { Log.Error("carregar cache de jogos", ex); }
            return list;
        }
    }
}
