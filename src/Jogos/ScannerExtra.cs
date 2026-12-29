// ============================================================
//  NOAH PLAY - varredura dos jogos instalados (parte 2)
//  Epic, GOG, Xbox/MS Store, pastas soltas e atalhos do usuario
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NoahPlay
{
    public static partial class Scanner
    {
        static readonly Regex BadExe = new Regex(@"(?i)(unins|crash|report|handler|setup|install|redist|vcredist|dxsetup|dxwebsetup|dotnet|prereq|easyanti|eac_|_eac|battleye|beclient|cefsharp|cef|helper|node|update|overlay|touch|qtwebengine|vc_redist|cleanup|repair|diagnostic|dump|conhost|obs64|benchmark|trial|showcase|autorun|activation|telemetry|gamelaunchhelper|subprocess|websocket|patcher|bugreport|wakeup|watchdog|elevation|injector|speech|touchup|crashpad|wget|toolbox|versionservice|updater|7z|winrar|ccleaner)");

        static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "redist","_commonredist","redistributable","redistributables","installer","installers","__installer",
            "directx","dxsetup","easyanticheat","battleye","dotnet","support","_support","docs","manual","manuals",
            "soundtrack","artbook","crashpad","crashreporter","www","tools","sdk","source","src","debug","symbols"
        };

        static readonly HashSet<string> RootSkip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Windows","Program Files","Program Files (x86)","ProgramData","Users","$RECYCLE.BIN","System Volume Information",
            "Recovery","PerfLogs","Config.Msi","Documents and Settings","MSOCache","XboxGames","Riot Games","SteamLibrary",
            "Steam","SteamGames","ModifiableWindowsApps","WindowsApps","OneDriveTemp","Temp","Games","Jogos","Game",
            "GamesSave","GameSave","EA Games","Origin Games","Ubisoft","Rockstar Games","GOG Games","Epic Games","Amazon Games","$WinREAgent","$Windows.~BT","$Windows.~WS","PerfLogs","inetpub","OneDrive","WpSystem","Ghost Toolbox"
        };

        // ---------------- nomes de exe ----------------

        static string Norm(string s)
        {
            if (s == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c in s.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        static int DepthOf(string root, string file)
        {
            try
            {
                string rel = file.Substring(root.Length).TrimStart('\\');
                int d = 0;
                foreach (char c in rel) if (c == '\\') d++;
                return Math.Max(0, d - 1);
            }
            catch { return 0; }
        }

        static void CollectExes(string dir, int depth, int maxDepth, List<FileInfo> outList)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*.exe"))
                {
                    try { outList.Add(new FileInfo(f)); } catch { }
                }
            }
            catch { }
            if (depth >= maxDepth) return;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { return; }
            foreach (var sd in subs)
            {
                string nm = Path.GetFileName(sd);
                if (SkipDirs.Contains(nm)) continue;
                if (nm.StartsWith("_")) continue;
                CollectExes(sd, depth + 1, maxDepth, outList);
            }
        }

        static FileInfo PickMainExe(string root, string title, int maxDepth)
        {
            try
            {
                if (!Directory.Exists(root)) return null;
                string normTitle = Norm(title);
                var cands = new List<FileInfo>();
                CollectExes(root, 0, maxDepth, cands);
                FileInfo best = null;
                double bestScore = -1e9;
                foreach (var f in cands)
                {
                    string name = f.Name.ToLowerInvariant();
                    if (BadExe.IsMatch(name)) continue;
                    if (f.Length < 80 * 1024) continue;
                    string nn = Norm(Path.GetFileNameWithoutExtension(f.Name));
                    double score = Math.Min(45.0, Math.Log10(f.Length / 1048576.0 + 1.0) * 16.0);
                    score -= DepthOf(root, f.FullName) * 7.0;
                    if (nn.Length >= 3 && normTitle.Length >= 3 && (nn.IndexOf(normTitle, StringComparison.Ordinal) >= 0 || normTitle.IndexOf(nn, StringComparison.Ordinal) >= 0)) score += 70.0;
                    if (name.IndexOf("plus", StringComparison.Ordinal) >= 0) score -= 35.0;
                    if (name.IndexOf("launcher", StringComparison.Ordinal) >= 0) score -= 8.0;
                    if (name.StartsWith("start_")) score -= 10.0;
                    // jogo em Unity: o exe e pequeno, mas tem a pasta <nome>_Data ao lado
                    if (Directory.Exists(Path.Combine(f.DirectoryName, Path.GetFileNameWithoutExtension(f.Name) + "_Data"))) score += 30.0;
                    if (score > bestScore) { bestScore = score; best = f; }
                }
                return best;
            }
            catch (Exception ex) { Log.Error("varredura: escolher executavel em " + root, ex); return null; }
        }

        // Na Unreal, o exe da raiz pode ser so um iniciador pequeno; o jogo de verdade e o
        // <Projeto>\Binaries\Win64\<nome>-Shipping.exe, que tem outro nome (ex.: Kingsroad
        // -> ProjectT-Win64-Shipping). Vigiar o iniciador faz o Noah nao reconhecer o jogo.
        static string WatchNameFor(string root, string exe)
        {
            string picked = Path.GetFileNameWithoutExtension(exe ?? "");
            try
            {
                var main = new FileInfo(exe);
                if (!main.Exists || main.Length > 5 * 1048576) return picked;
                FileInfo game = null;
                foreach (string sub in Directory.GetDirectories(root))
                {
                    string bin = Path.Combine(sub, @"Binaries\Win64");
                    if (!Directory.Exists(bin)) continue;
                    foreach (string f in Directory.GetFiles(bin, "*-Shipping.exe"))
                    {
                        var fi = new FileInfo(f);
                        if (BadExe.IsMatch(fi.Name) || fi.Length <= main.Length) continue;
                        if (game == null || fi.Length > game.Length) game = fi;
                    }
                }
                if (game != null) return Path.GetFileNameWithoutExtension(game.Name);
            }
            catch (Exception ex) { Log.Error("varredura: jogo da Unreal em " + root, ex); }
            return picked;
        }

        static string CleanTitle(string folderName)
        {
            string t = folderName.Replace('_', ' ').Trim();
            return t;
        }

        static string AliasTitle(string exeName, string folderName)
        {
            string n = (exeName ?? "").ToLowerInvariant();
            if (n == "afop.exe" || n == "afop_plus.exe") return "Avatar: Frontiers of Pandora";
            if (n == "acvalhalla.exe" || n == "acvalhalla_plus.exe") return "Assassin's Creed Valhalla";
            if (n == "bloonstd6.exe") return "Bloons TD 6";
            if (n == "fc26.exe") return "EA SPORTS FC 26";
            return CleanTitle(folderName);
        }

        // ---------------- Epic Games ----------------

        static void ScanEpic(List<Game> games)
        {
            string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(manifests)) return;
            foreach (var f in Directory.GetFiles(manifests, "*.item"))
            {
                try
                {
                    var d = Json.Obj(File.ReadAllText(f));
                    if (d == null) continue;
                    string name = Json.S(d, "DisplayName", "");
                    string loc = Json.S(d, "InstallLocation", "");
                    string exe = Json.S(d, "LaunchExecutable", "");
                    string ns = Json.S(d, "CatalogNamespace", "");
                    string ci = Json.S(d, "CatalogItemId", "");
                    string an = Json.S(d, "AppName", "");
                    if (name == "" || loc == "" || !Directory.Exists(loc)) continue;
                    string full = Path.Combine(loc, exe.Replace('/', '\\'));
                    var g = new Game();
                    g.Id = "Epic:" + (string.IsNullOrEmpty(an) ? name : an);
                    g.Title = name;
                    g.Source = "Epic";
                    g.Badge = "Epic";
                    g.Exe = full;
                    g.Dir = loc;
                    g.LaunchMode = 1;
                    g.Url = "com.epicgames.launcher://apps/" + ns + "%3A" + ci + "%3A" + an + "?action=launch&silent=true";
                    g.Watch = WatchNameFor(loc, full);
                    g.IconExe = full;
                    g.Note = "Epic Games";
                    g.DriveLabel = DriveLabelFor(loc);
                    games.Add(g);
                }
                catch (Exception ex) { Log.Error("varredura Epic: manifesto " + Path.GetFileName(f), ex); }
            }
        }

        // ---------------- GOG ----------------

        static void ScanGog(List<Game> games)
        {
            foreach (var hive in new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (var sub in new string[] { @"SOFTWARE\WOW6432Node\GOG.com\Games", @"SOFTWARE\GOG.com\Games" })
                {
                    try
                    {
                        using (var k = hive.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            foreach (var name in k.GetSubKeyNames())
                            {
                                try
                                {
                                    using (var s = k.OpenSubKey(name))
                                    {
                                        if (s == null) continue;
                                        string title = s.GetValue("gameName") as string;
                                        string path = s.GetValue("path") as string;
                                        string exe = s.GetValue("exe") as string;
                                        if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(exe)) continue;
                                        string full = Path.IsPathRooted(exe) ? exe : Path.Combine(path, exe.Replace('/', '\\'));
                                        if (!File.Exists(full)) continue;
                                        var g = new Game();
                                        g.Id = "GOG:" + name;
                                        g.Title = title;
                                        g.Source = "GOG";
                                        g.Badge = "GOG";
                                        g.Exe = full;
                                        g.Dir = Path.GetDirectoryName(full);
                                        g.LaunchMode = 0;
                                        g.Watch = Path.GetFileNameWithoutExtension(full);
                                        g.IconExe = full;
                                        g.DriveLabel = DriveLabelFor(path);
                                        games.Add(g);
                                    }
                                }
                                catch (Exception ex) { Log.Error("varredura GOG: entrada " + name, ex); }
                            }
                        }
                    }
                    catch (Exception ex) { Log.Error("varredura GOG: registro " + sub, ex); }
                }
            }
        }

        // ---------------- Xbox / Microsoft Store ----------------

        static string Attr(string tag, string attr, string text)
        {
            Match m = Regex.Match(text, "<" + tag + "\\b[^>]*?\\b" + attr + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        static Dictionary<string, string> ShellApps()
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                if (t == null) return res;
                object shell = Activator.CreateInstance(t);
                object folder = t.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, new object[] { "shell:AppsFolder" });
                if (folder == null) return res;
                object items = folder.GetType().InvokeMember("Items", BindingFlags.InvokeMethod, null, folder, null);
                if (items == null) return res;
                int count = Convert.ToInt32(items.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, items, null));
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        object item = items.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, items, new object[] { i });
                        if (item == null) continue;
                        string name = Convert.ToString(item.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, item, null));
                        string path = Convert.ToString(item.GetType().InvokeMember("Path", BindingFlags.GetProperty, null, item, null));
                        if (!string.IsNullOrEmpty(path) && path.IndexOf('!') >= 0) res[path] = name ?? "";
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log.Error("varredura Xbox: AppsFolder", ex); }
            return res;
        }

        static string PickFile(string dir, params string[] rels)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return "";
                foreach (var r in rels)
                {
                    string p = Path.Combine(dir, r);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return "";
        }

        // Pasta onde o pacote Xbox/Store esta registrado para o usuario atual.
        // O AUMID tem o formato "Nome_PublisherId!AppId"; o pacote registrado
        // (WindowsApps) e o que o Xbox abre de verdade, mesmo quando existe uma
        // copia antiga em X:\XboxGames.
        public static string RegisteredPackageRoot(string aumid)
        {
            try
            {
                if (string.IsNullOrEmpty(aumid)) return "";
                int bang = aumid.IndexOf('!');
                string family = bang > 0 ? aumid.Substring(0, bang) : aumid;
                int us = family.LastIndexOf('_');
                if (us <= 0 || us >= family.Length - 1) return "";
                string name = family.Substring(0, us);
                string pub = family.Substring(us + 1);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (key == null) return "";
                    foreach (string sub in key.GetSubKeyNames())
                    {
                        if (!sub.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!sub.EndsWith("_" + pub, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            using (RegistryKey pk = key.OpenSubKey(sub))
                            {
                                string root = pk != null ? pk.GetValue("PackageRootFolder") as string : null;
                                if (!string.IsNullOrEmpty(root) && Directory.Exists(root)) return root;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return "";
        }

        static string CompanionExeOk(string exeName)
        {
            string n = (exeName ?? "").ToLowerInvariant();
            if (n.Length == 0) return "";
            if (BadExe.IsMatch(n)) return "";
            string[] extra = { "launcher", "handler", "gamingservices", "xbox", "gamebar" };
            foreach (string b in extra) if (n.Contains(b)) return "";
            return n;
        }

        // Nomes confiaveis para reconhecer o jogo: o exe principal e os outros
        // executaveis grandes da mesma pasta (ex.: Fallout4Launcher -> Fallout4).
        static string BuildWatchList(string exe, string dir)
        {
            string main = Path.GetFileNameWithoutExtension(exe ?? "");
            var list = new List<string>();
            if (main.Length > 0) list.Add(main);
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    var files = new List<string>(Directory.GetFiles(dir, "*.exe"));
                    files.Sort(delegate(string a, string b)
                    {
                        long la = 0, lb = 0;
                        try { la = new FileInfo(a).Length; } catch { }
                        try { lb = new FileInfo(b).Length; } catch { }
                        return lb.CompareTo(la);
                    });
                    foreach (string f in files)
                    {
                        if (list.Count >= 5) break;
                        string n = Path.GetFileNameWithoutExtension(f);
                        if (string.Equals(n, main, StringComparison.OrdinalIgnoreCase)) continue;
                        if (CompanionExeOk(n).Length == 0) continue;
                        try { if (new FileInfo(f).Length < 200 * 1024) continue; } catch { continue; }
                        bool dup = false;
                        foreach (string e in list) if (string.Equals(e, n, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                        if (!dup) list.Add(n);
                    }
                }
            }
            catch { }
            return string.Join(";", list.ToArray());
        }

        static bool GoodBannerAspect(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs))
                {
                    double ar = (double)img.Width / Math.Max(1, img.Height);
                    return ar >= 1.2 && ar <= 2.7 && img.Width >= 400;
                }
            }
            catch { return false; }
        }

        // rejeita telas que sao so o logo da publisher (fundo quase todo preto)
        static bool BannerLooksLikeArt(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var bmp = new Bitmap(fs))
                {
                    int w = bmp.Width, h = bmp.Height;
                    int stepX = Math.Max(1, w / 60), stepY = Math.Max(1, h / 36);
                    int n = 0, bright = 0;
                    double sumV = 0;
                    for (int y = stepY / 2; y < h; y += stepY)
                        for (int x = stepX / 2; x < w; x += stepX)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.A < 96) continue;
                            int mx = Math.Max(c.R, Math.Max(c.G, c.B));
                            sumV += mx / 255.0;
                            n++;
                            if (mx > 45) bright++;
                        }
                    if (n < 50) return false;
                    return bright / (double)n >= 0.12 && sumV / n >= 0.04;
                }
            }
            catch { return false; }
        }

        // nota de "vida" da imagem (brilho + cor) para escolher a melhor foto do jogo
        static double ArtScore(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var bmp = new Bitmap(fs))
                {
                    int w = bmp.Width, h = bmp.Height;
                    int stepX = Math.Max(1, w / 48), stepY = Math.Max(1, h / 27);
                    int n = 0;
                    double sumV = 0, sumS = 0;
                    for (int y = stepY / 2; y < h; y += stepY)
                        for (int x = stepX / 2; x < w; x += stepX)
                        {
                            Color c = bmp.GetPixel(x, y);
                            int mx = Math.Max(c.R, Math.Max(c.G, c.B));
                            int mn = Math.Min(c.R, Math.Min(c.G, c.B));
                            if (mx > 0) sumS += (mx - mn) / (double)mx;
                            sumV += mx / 255.0;
                            n++;
                        }
                    if (n == 0) return 0;
                    return (sumV + sumS * 0.7) / n;
                }
            }
            catch { return 0; }
        }

        // arte larga (capa/tela de abertura) dentro da pasta do jogo, para jogos sem banner no Steam/Xbox
        static readonly string[] BannerRels = new string[] {
            @"Resources\SplashScreen.png", @"Resources\SplashScreen.jpg", @"Resources\SplashScreenImage.png",
            "SplashScreenImage.png", "SplashScreen.png", "SplashScreen.jpg", "splashscreen.png", "splashscreen.jpg",
            @"Content\SplashScreenImage.png", @"Content\Resources\SplashScreen.png", @"Media\Textures\SplashScreen.png",
            @"Installer_Resources\game_art.png"
        };

        static string FindBannerArt(string root)
        {
            try
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return "";
                foreach (var rel in BannerRels)
                {
                    string p = Path.Combine(root, rel);
                    if (!File.Exists(p)) continue;
                    if (!GoodBannerAspect(p)) continue;
                    if (!BannerLooksLikeArt(p)) continue;
                    return p;
                }
                // fotos salvas pelo proprio jogo (ex.: Aniimo guarda fotos em Pictures\AAAA-MM-DD\*.png)
                string pics = Path.Combine(root, "Pictures");
                if (Directory.Exists(pics))
                {
                    string best = "";
                    double bestScore = -1;
                    try
                    {
                        foreach (var sub in Directory.GetDirectories(pics))
                        {
                            foreach (var f in Directory.GetFiles(sub, "*.png"))
                            {
                                try
                                {
                                    var fi = new FileInfo(f);
                                    if (fi.Length < 350 * 1024) continue;
                                    if (!GoodBannerAspect(f)) continue;
                                    if (!BannerLooksLikeArt(f)) continue;
                                    double sc = ArtScore(f);
                                    if (sc > bestScore) { bestScore = sc; best = f; }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                    if (best != "") return best;
                }
            }
            catch { }
            return "";
        }

        static void ScanXbox(List<Game> games)
        {
            var roots = new List<string>();
            foreach (var d in Drives()) roots.Add(Path.Combine(d, "XboxGames"));
            Dictionary<string, string> apps = null;
            var already = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in games) if (!string.IsNullOrEmpty(g.Exe)) already.Add(g.Exe);

            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); } catch { continue; }
                foreach (var gd in dirs)
                {
                    try
                    {
                        string gname = Path.GetFileName(gd);
                        if (gname.Equals("GameSave", StringComparison.OrdinalIgnoreCase) || gname.Equals("GamesSave", StringComparison.OrdinalIgnoreCase)) continue;
                        string cfg = PickFile(gd, @"Content\MicrosoftGame.config", @"Content\MicrosoftGame.Config", "MicrosoftGame.config", "MicrosoftGame.Config");
                        if (cfg == "") continue;
                        string txt = File.ReadAllText(cfg);
                        string idName = Attr("Identity", "Name", txt);
                        string exeId = Attr("Executable", "Id", txt);
                        string display = Attr("ShellVisuals", "DefaultDisplayName", txt);
                        string exeRel = Attr("Executable", "Name", txt);
                        if (string.IsNullOrEmpty(display) || display.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) display = CleanTitle(gname);
                        string contentDir = Path.GetDirectoryName(cfg);
                        string scanContentDir = contentDir;

                        if (apps == null) apps = ShellApps();
                        string aumid = null;
                        if (!string.IsNullOrEmpty(idName) && apps != null)
                        {
                            foreach (var kv in apps)
                            {
                                if (kv.Key.StartsWith(idName + "_", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (!string.IsNullOrEmpty(exeId) && kv.Key.EndsWith("!" + exeId, StringComparison.OrdinalIgnoreCase)) { aumid = kv.Key; break; }
                                    if (aumid == null) aumid = kv.Key;
                                }
                            }
                        }
                        if (aumid == null && apps != null)
                        {
                            foreach (var kv in apps)
                                if (string.Equals(kv.Value, display, StringComparison.OrdinalIgnoreCase)) { aumid = kv.Key; break; }
                        }

                        // Se o pacote estiver registrado (WindowsApps), usa o exe e a pasta dele:
                        // e de la que o Xbox/Store abre o jogo. A copia em X:\XboxGames fica de reserva.
                        try
                        {
                            string regRoot = aumid != null ? RegisteredPackageRoot(aumid) : "";
                            if (regRoot.Length > 0)
                            {
                                string regCfg = PickFile(regRoot, "MicrosoftGame.config", "MicrosoftGame.Config");
                                string rtxt = "";
                                if (regCfg != "") { try { rtxt = File.ReadAllText(regCfg); } catch { } }
                                string rExeRel = rtxt.Length > 0 ? Attr("Executable", "Name", rtxt) : null;
                                if (string.IsNullOrEmpty(rExeRel)) rExeRel = exeRel;
                                string rDisplay = rtxt.Length > 0 ? Attr("ShellVisuals", "DefaultDisplayName", rtxt) : null;
                                if (!string.IsNullOrEmpty(rDisplay) && !rDisplay.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) display = rDisplay;
                                if (!string.IsNullOrEmpty(rExeRel))
                                {
                                    string rCand = Path.Combine(regRoot, rExeRel.Replace('/', '\\'));
                                    if (File.Exists(rCand)) { contentDir = regRoot; exeRel = rExeRel; }
                                }
                            }
                        }
                        catch { }

                        if (string.IsNullOrEmpty(display) || display.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) display = CleanTitle(gname);
                        string exeFull = "";
                        if (!string.IsNullOrEmpty(exeRel))
                        {
                            string cand = Path.Combine(contentDir, exeRel.Replace('/', '\\'));
                            if (File.Exists(cand)) exeFull = cand;
                        }
                        if (exeFull == "" || already.Contains(exeFull)) continue;

                        // Resources\SplashScreen.png e a arte de abertura de verdade; SplashScreen.png na raiz
                        // costuma ser so a tela da publisher (ex.: logo da Gameloft), entao fica de fora.
                        string banner = PickFile(contentDir, @"Resources\SplashScreen.png", "SplashScreenImage.png", @"Resources\SplashScreenImage.png", @"Resources\SplashScreen.jpg");
                        bool sameDir = string.Equals(contentDir, scanContentDir, StringComparison.OrdinalIgnoreCase);
                        if (banner == "" && !sameDir) banner = PickFile(scanContentDir, @"Resources\SplashScreen.png", "SplashScreenImage.png", @"Resources\SplashScreenImage.png", @"Resources\SplashScreen.jpg");
                        if (banner != "" && !GoodBannerAspect(banner)) banner = "";
                        string[] iconRels = { @"Resources\Square480x480Logo.png", "Square480x480Logo.png", @"Resources\Logo.png", "Logo.png", @"Resources\StoreLogo.png", "StoreLogo.png", "LogoFile480x480.png", @"Resources\Square150x150Logo.png", "Square150x150Logo.png", "Square150x150Logo.scale-200.png", "StoreLogoFile.png" };
                        string iconPng = PickFile(contentDir, iconRels);
                        if (iconPng == "" && !sameDir) iconPng = PickFile(scanContentDir, iconRels);

                        var g = new Game();
                        g.Id = "Xbox:" + (string.IsNullOrEmpty(idName) ? gname : idName);
                        g.Title = display;
                        g.Source = "Xbox";
                        g.Badge = "Xbox";
                        g.Exe = exeFull;
                        g.Dir = contentDir;
                        g.IconExe = exeFull;
                        g.IconPng = iconPng;
                        g.BannerPath = banner;
                        g.Watch = BuildWatchList(exeFull, contentDir);
                        g.Note = "Xbox";
                        g.Desc = "Jogo Xbox / Microsoft Store";
                        g.DriveLabel = DriveLabelFor(contentDir);
                        if (aumid != null) { g.LaunchMode = 3; g.Url = aumid; }
                        else { g.LaunchMode = 0; }
                        already.Add(exeFull);
                        games.Add(g);
                    }
                    catch (Exception ex) { Log.Error("varredura Xbox: jogo em " + gd, ex); }
                }
            }
        }

        // ---------------- pastas soltas nos discos ----------------

        // Jogo da EA ou da Ubisoft: endereco que faz a loja dele abrir o jogo, como o app do Xbox faz.
        // Vazio = a loja nao conhece esta pasta (ou nao esta instalada) e o exe abre direto.
        static string StoreUrl(string dir)
        {
            try
            {
                string data = Path.Combine(dir, @"__Installer\installerdata.xml");
                if (File.Exists(data) && HasProtocol("origin2"))
                {
                    // o arquivo cita varias edicoes; a instalada e a que tem registro no Windows
                    foreach (Match m in Regex.Matches(File.ReadAllText(data), @"<contentID>\s*(\d+)\s*</contentID>", RegexOptions.IgnoreCase))
                        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Origin Games\" + m.Groups[1].Value))
                            if (k != null) return "origin2://game/launch/?offerIds=" + m.Groups[1].Value;
                }
                if (!HasProtocol("uplay")) return "";
                using (RegistryKey all = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
                {
                    if (all == null) return "";
                    foreach (string id in all.GetSubKeyNames())
                        using (RegistryKey k = all.OpenSubKey(id))
                        {
                            string where = k != null ? k.GetValue("InstallDir") as string : null;
                            if (string.IsNullOrEmpty(where)) continue;
                            if (where.Replace('/', '\\').TrimEnd('\\').Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "uplay://launch/" + id + "/0";
                        }
                }
            }
            catch (Exception ex) { Log.Error("loja do jogo: " + dir, ex); }
            return "";
        }

        static bool HasProtocol(string name)
        {
            using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(name + @"\shell\open\command")) return k != null;
        }

        // Programas de loja instalados fora de "Arquivos de Programas" (ex.: F:\Launcher da Rockstar) nao sao jogos.
        static readonly string[] StoreClients = {
            "RockstarService.exe", "EpicGamesLauncher.exe", "Battle.net Launcher.exe", "GalaxyClient.exe", "steam.exe",
            "UbisoftConnect.exe", "EADesktop.exe", "Origin.exe", "RiotClientServices.exe"
        };

        static bool IsStoreClientDir(string dir)
        {
            foreach (string exe in StoreClients) if (File.Exists(Path.Combine(dir, exe))) return true;
            return false;
        }

        static void ScanStandalone(List<Game> games)
        {
            var usedExe = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedDir = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in games)
            {
                if (!string.IsNullOrEmpty(g.Exe)) usedExe.Add(g.Exe);
                if (!string.IsNullOrEmpty(g.Dir)) usedDir.Add(g.Dir.TrimEnd('\\'));
            }

            var containers = new List<string>();
            foreach (var d in Drives())
            {
                containers.Add(d);
                containers.Add(Path.Combine(d, "Games"));
                containers.Add(Path.Combine(d, "Jogos"));
                containers.Add(Path.Combine(d, "Game"));
                // pastas que as lojas criam: cada pasta dentro delas e um jogo
                foreach (string baseDir in new string[] { d, Path.Combine(d, "Program Files"), Path.Combine(d, "Program Files (x86)") })
                    foreach (string store in StoreFolders)
                        containers.Add(Path.Combine(baseDir, store));
            }

            var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in containers)
            {
                if (!Directory.Exists(c)) continue;
                bool isRoot = Path.GetPathRoot(c).Equals(c, StringComparison.OrdinalIgnoreCase);
                string[] dirs;
                try { dirs = Directory.GetDirectories(c); } catch { continue; }
                foreach (var gd in dirs)
                {
                    try
                    {
                        string name = Path.GetFileName(gd);
                        if (name.StartsWith(".")) continue;
                        if (isRoot)
                        {
                            if (RootSkip.Contains(name)) continue;
                        }
                        else
                        {
                            if (SkipDirs.Contains(name) || StoreNotGames.Contains(name)) continue;
                        }
                        AddFolderGame(games, gd, name, usedExe, usedDir, seenDirs);
                    }
                    catch (Exception ex) { Log.Error("varredura de pastas: " + gd, ex); }
                }
            }

            // o que as lojas anotaram no Windows e mora fora das pastas acima
            foreach (var found in RegisteredGames())
            {
                try
                {
                    if (Directory.Exists(found.Key))
                        AddFolderGame(games, found.Key.TrimEnd('\\'), found.Value, usedExe, usedDir, seenDirs);
                }
                catch (Exception ex) { Log.Error("varredura: jogo registrado em " + found.Key, ex); }
            }
        }

        // Transforma a pasta em um jogo, se ela tiver um executavel e ainda nao estiver na lista.
        static void AddFolderGame(List<Game> games, string gd, string name, HashSet<string> usedExe, HashSet<string> usedDir, HashSet<string> seenDirs)
        {
            string nd = gd.TrimEnd('\\');
            // nao listar a propria pasta do app (nem a versao antiga) como jogo
            if (name.IndexOf("noah-play", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Noah Play", StringComparison.OrdinalIgnoreCase) >= 0 || System.Windows.Forms.Application.ExecutablePath.StartsWith(nd + "\\", StringComparison.OrdinalIgnoreCase)) return;
            if (seenDirs.Contains(nd)) return;
            // pasta que pertence a um jogo ja detectado (Steam etc.) ou dentro de um
            bool inside = false;
            foreach (var ud in usedDir) { if (nd.Equals(ud, StringComparison.OrdinalIgnoreCase) || nd.StartsWith(ud + "\\", StringComparison.OrdinalIgnoreCase)) { inside = true; break; } }
            if (inside) return;
            if (IsStoreClientDir(nd)) return;

            var fi = PickMainExe(gd, name, 4);
            if (fi == null || IsStoreClientDir(fi.DirectoryName)) return;
            if (usedExe.Contains(fi.FullName)) return;
            seenDirs.Add(nd);

            string title = AliasTitle(fi.Name, name);
            bool ubisoft = fi.FullName.IndexOf("uplay_download", StringComparison.OrdinalIgnoreCase) >= 0;
            var g = new Game();
            g.Id = (ubisoft ? "Ubisoft:" : "PC:") + nd.ToLowerInvariant();
            g.Title = title;
            g.Source = ubisoft ? "Ubisoft" : "PC";
            g.Badge = ubisoft ? "Ubisoft" : "PC";
            g.Exe = fi.FullName;
            g.Dir = fi.DirectoryName;
            g.LaunchMode = 0;
            g.Url = StoreUrl(nd);
            g.Watch = WatchNameFor(nd, fi.FullName);
            g.IconExe = fi.FullName;
            string banner = FindBannerArt(nd);
            if (banner == "") banner = FindBannerArt(g.Dir);
            g.BannerPath = banner ?? "";
            g.Desc = ubisoft ? "Jogo Ubisoft (abre pelo Ubisoft Connect)" : "Jogo instalado no PC";
            g.DriveLabel = DriveLabelFor(fi.FullName);
            usedExe.Add(fi.FullName);
            usedDir.Add(nd);
            games.Add(g);
        }

        // ---------------- atalhos do usuario (%APPDATA%\NoahPlay\Jogos) ----------------

        static string ResolveShortcut(string lnk)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return "";
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                if (sc == null) return "";
                object tp = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
                return Convert.ToString(tp);
            }
            catch (Exception ex) { Log.Error("varredura: atalho " + lnk, ex); return ""; }
        }

        static void ScanCustom(List<Game> games)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "Jogos");
            if (!Directory.Exists(dir)) return;
            var files = new List<string>();
            try { files.AddRange(Directory.GetFiles(dir, "*.lnk")); files.AddRange(Directory.GetFiles(dir, "*.exe")); files.AddRange(Directory.GetFiles(dir, "*.url")); }
            catch (Exception ex) { Log.Error("varredura: ler atalhos do usuario", ex); return; }
            foreach (var f in files)
            {
                try
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    string title = Path.GetFileNameWithoutExtension(f);
                    var g = new Game();
                    g.Id = "Custom:" + f.ToLowerInvariant();
                    g.Title = title;
                    g.Source = "PC";
                    g.Badge = "Atalho";
                    g.Desc = "Atalho adicionado por você na pasta Jogos";
                    if (ext == ".lnk")
                    {
                        string target = ResolveShortcut(f);
                        g.LaunchMode = 1;
                        g.Url = f;
                        if (!string.IsNullOrEmpty(target) && File.Exists(target))
                        {
                            g.IconExe = target;
                            g.Watch = Path.GetFileNameWithoutExtension(target);
                            string tdir = Path.GetDirectoryName(target);
                            g.Dir = tdir;
                            g.DriveLabel = DriveLabelFor(target);
                        }
                    }
                    else if (ext == ".exe")
                    {
                        g.LaunchMode = 0;
                        g.Exe = f;
                        g.Dir = Path.GetDirectoryName(f);
                        g.Watch = Path.GetFileNameWithoutExtension(f);
                        g.IconExe = f;
                        g.DriveLabel = DriveLabelFor(f);
                    }
                    else
                    {
                        g.LaunchMode = 1;
                        g.Url = f;
                    }
                    games.Add(g);
                }
                catch (Exception ex) { Log.Error("varredura: atalho do usuario " + Path.GetFileName(f), ex); }
            }
        }
    }
}
