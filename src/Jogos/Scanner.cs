// ============================================================
//  NOAH PLAY - varredura dos jogos instalados (parte 1)
//  Drives, arte (icones/banners), Steam e Riot Games
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NoahPlay
{
    public class DriveMeta
    {
        public string Letter = "";
        public string Label = "";
        public bool Known = false;
        public bool IsSsd = false;
        public double FreeGB = 0, TotalGB = 0;

        public string ChipText()
        {
            string free = FreeGB >= 1000 ? (FreeGB / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " TB" : FreeGB.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
            if (Known) return Letter + " " + (IsSsd ? "SSD" : "HD") + " - " + free + " livres";
            return Letter + " - " + free + " livres";
        }
    }

    public static partial class Scanner
    {
        public static List<DriveMeta> DriveList = new List<DriveMeta>();
        public static string RiotBase = "";
        public static string RiotClientExe = "";

        // ---------------- APIs do Windows ----------------

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, ref STORAGE_PROPERTY_QUERY lpInBuffer, int nInBufferSize, IntPtr lpOutBuffer, int nOutBufferSize, out int lpBytesReturned, IntPtr lpOverlapped);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr hObject);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string szFileName, int nIconIndex, int cxIcon, int cyIcon, IntPtr[] phicon, uint[] piconid, uint nIcons, uint flags);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential)]
        struct STORAGE_PROPERTY_QUERY { public uint PropertyId; public uint QueryType; public uint AdditionalParameters; }

        // ---------------- unidades ----------------

        // WMI (Windows 8+): descobre se a unidade esta em um disco SSD ou HD
        static bool? ProbeWmi(string letter)
        {
            try
            {
                if (string.IsNullOrEmpty(letter)) return null;
                int drive = char.ToUpperInvariant(letter[0]);
                using (var partSearcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter=" + drive))
                {
                    foreach (ManagementObject part in partSearcher.Get())
                    {
                        try
                        {
                            uint disk = Convert.ToUInt32(part["DiskNumber"]);
                            using (var diskSearcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT MediaType FROM MSFT_PhysicalDisk WHERE DeviceId='" + disk + "'"))
                            {
                                foreach (ManagementObject d in diskSearcher.Get())
                                {
                                    ushort mt = Convert.ToUInt16(d["MediaType"]);
                                    if (mt == 4) return true;   // SSD
                                    if (mt == 3) return false;  // HDD
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        static bool? ProbeIsSsd(string letter)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = CreateFile(@"\\.\" + letter, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == IntPtr.Zero || h == new IntPtr(-1)) return null;
                STORAGE_PROPERTY_QUERY q; q.PropertyId = 6; q.QueryType = 0; q.AdditionalParameters = 0;
                IntPtr outBuf = Marshal.AllocHGlobal(16);
                try
                {
                    int bytes;
                    bool ok = DeviceIoControl(h, 0x002D1400, ref q, Marshal.SizeOf(typeof(STORAGE_PROPERTY_QUERY)), outBuf, 16, out bytes, IntPtr.Zero);
                    if (!ok) return null;
                    byte b = Marshal.ReadByte(outBuf, 8);
                    return b == 0;
                }
                finally { Marshal.FreeHGlobal(outBuf); }
            }
            catch { return null; }
            finally { if (h != IntPtr.Zero && h != new IntPtr(-1)) CloseHandle(h); }
        }

        public static void ProbeDrives()
        {
            var list = new List<DriveMeta>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady) continue;
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        var m = new DriveMeta();
                        m.Letter = d.Name.TrimEnd('\\');
                        try { m.Label = d.VolumeLabel ?? ""; } catch { }
                        m.TotalGB = d.TotalSize / 1073741824.0;
                        m.FreeGB = d.AvailableFreeSpace / 1073741824.0;
                        bool? ssd = ProbeWmi(m.Letter.Substring(0, 1));
                        if (!ssd.HasValue) ssd = ProbeIsSsd(m.Letter);
                        m.Known = ssd.HasValue;
                        m.IsSsd = ssd.HasValue && ssd.Value;
                        list.Add(m);
                    }
                    catch { }
                }
            }
            catch { }
            DriveList = list;
        }

        public static List<string> Drives()
        {
            var res = new List<string>();
            foreach (var m in DriveList) res.Add(m.Letter + "\\");
            if (res.Count == 0) res.Add("C:\\");
            return res;
        }

        public static string DriveLabelFor(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "";
                string root = Path.GetPathRoot(path);
                if (string.IsNullOrEmpty(root)) return "";
                string letter = root.TrimEnd('\\');
                foreach (var m in DriveList)
                    if (string.Equals(m.Letter, letter, StringComparison.OrdinalIgnoreCase))
                        return m.Known ? ((m.IsSsd ? "SSD " : "HD ") + m.Letter) : m.Letter;
                return letter;
            }
            catch { return ""; }
        }

        // ---------------- arte ----------------

        public static Bitmap LoadBitmap(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var tmp = Image.FromStream(fs))
                {
                    var b = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                    }
                    return b;
                }
            }
            catch { return null; }
        }

        public static Bitmap LoadScaled(string path, int maxWidth)
        {
            Bitmap full = LoadBitmap(path);
            if (full == null || full.Width <= maxWidth) return full;
            try
            {
                var small = new Bitmap(maxWidth, Math.Max(1, full.Height * maxWidth / full.Width), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(full, 0, 0, small.Width, small.Height);
                }
                full.Dispose();
                return small;
            }
            catch { return full; }
        }

        public static Bitmap LoadExeIcon(string exe, int size)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
                IntPtr[] h = new IntPtr[1];
                uint[] ids = new uint[1];
                uint r = PrivateExtractIcons(exe, 0, size, size, h, ids, 1, 0);
                if (r > 0 && h[0] != IntPtr.Zero)
                {
                    Bitmap result = null;
                    using (var ic = Icon.FromHandle(h[0]))
                    {
                        var src = ic.ToBitmap();
                        result = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(result)) g.DrawImage(src, 0, 0, src.Width, src.Height);
                        src.Dispose();
                    }
                    DestroyIcon(h[0]);
                    return result;
                }
            }
            catch { }
            try
            {
                var ic = Icon.ExtractAssociatedIcon(exe);
                if (ic != null) { var b = ic.ToBitmap(); ic.Dispose(); return b; }
            }
            catch { }
            return null;
        }

        static string LocalBanner(Game game)
        {
            if (string.IsNullOrEmpty(game.Dir) || !Directory.Exists(game.Dir)) return null;
            string[] folders = { game.Dir, Path.Combine(game.Dir, "Resources"),
                Path.Combine(game.Dir, "Content", "Resources"), Path.Combine(game.Dir, "Images") };
            string[] names = { "keyart.jpg", "keyart.png", "library_hero.jpg", "library_hero.png",
                "header.jpg", "cover.jpg", "cover.png", "SplashScreen.png" };
            foreach (string folder in folders)
                foreach (string name in names)
                {
                    string path = Path.Combine(folder, name);
                    try
                    {
                        if (!File.Exists(path)) continue;
                        using (var img = Image.FromFile(path))
                            if (img.Width >= 640 && img.Height >= 300 && img.Width >= img.Height * 1.2)
                                return path;
                    }
                    catch { }
                }
            return null;
        }

        // tamanho e data do arquivo: diz se a imagem e a mesma ja carregada
        static string FileStamp(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "";
                var fi = new FileInfo(path);
                return fi.Exists ? fi.Length + ":" + fi.LastWriteTimeUtc.Ticks : "";
            }
            catch { return ""; }
        }

        // old = o mesmo jogo ja aberto: a capa dele serve quando o arquivo nao mudou
        public static void LoadArt(Game g, Game old = null)
        {
            try
            {
                if (g == null) return;
                string previousBanner = g.BannerPath;
                WebArt.ApplyCached(g);
                if (string.IsNullOrEmpty(g.BannerPath) || IsGeneratedBanner(g.BannerPath))
                {
                    string local = LocalBanner(g);
                    if (local != null) g.BannerPath = local;
                    else if (IsGeneratedBanner(g.BannerPath))
                    {
                        g.BannerPath = "";
                        g.Banner = null;
                    }
                }
                // Uma arte provisoria pode ter sido reaproveitada durante a busca.
                // A troca de caminho exige recarregar o bitmap correspondente.
                if (!string.Equals(previousBanner, g.BannerPath, StringComparison.OrdinalIgnoreCase))
                    g.Banner = null;
                string source = g.BannerPath, stamp = FileStamp(source);
                bool reused = g.Banner == null && old != null && old.Banner != null && stamp.Length > 0 &&
                    old.ArtSource == source && old.ArtStamp == stamp;
                if (reused) { g.Banner = old.Banner; g.BannerPath = old.BannerPath; }
                if (g.Banner == null && !string.IsNullOrEmpty(g.BannerPath) && File.Exists(g.BannerPath)) g.Banner = LoadScaled(g.BannerPath, 1280);
                if (g.Logo == null && !string.IsNullOrEmpty(g.LogoPath) && File.Exists(g.LogoPath)) g.Logo = LoadScaled(g.LogoPath, 660);
                if (g.Icon == null)
                {
                    if (!string.IsNullOrEmpty(g.IconPng) && File.Exists(g.IconPng)) g.Icon = LoadBitmap(g.IconPng);
                    if (g.Icon == null && !string.IsNullOrEmpty(g.IconExe) && File.Exists(g.IconExe)) g.Icon = LoadExeIcon(g.IconExe, 256);
                }
                if (g.Banner == null) ArtGen.EnsureFromIcon(g);
                else if (!reused) ArtGen.AdaptIfNeeded(g);
                g.ArtSource = source;
                g.ArtStamp = stamp;
            }
            catch { }
        }

        static bool IsGeneratedBanner(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                string generated = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "NoahPlay", "Artes").TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return Path.GetFullPath(path).StartsWith(generated, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        // ---------------- varredura completa ----------------

        public static List<Game> Scan(Action drivesReady = null)
        {
            ProbeDrives();
            if (drivesReady != null) drivesReady();
            var games = new List<Game>();
            TryRun("Steam", delegate { ScanSteam(games); });
            TryRun("Riot", delegate { ScanRiot(games); });
            TryRun("Epic", delegate { ScanEpic(games); });
            TryRun("GOG", delegate { ScanGog(games); });
            TryRun("Xbox", delegate { ScanXbox(games); });
            TryRun("Microsoft Store", delegate { ScanStorePackages(games); });
            TryRun("pastas soltas", delegate { ScanStandalone(games); });
            TryRun("atalhos do usuario", delegate { ScanCustom(games); });
            // remove ids repetidos
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var final = new List<Game>();
            foreach (var g in games)
            {
                if (string.IsNullOrEmpty(g.Id) || string.IsNullOrEmpty(g.Title)) continue;
                if (seen.Contains(g.Id)) continue;
                seen.Add(g.Id);
                final.Add(g);
            }
            return final;
        }

        static void TryRun(string name, Action a)
        {
            try { a(); } catch (Exception ex) { Log.Error("varredura: " + name, ex); }
        }

        // ---------------- Steam ----------------

        static string MatchVdf(string txt, string key)
        {
            Match m = Regex.Match(txt, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        // procura a arte na pasta do jogo e nas subpastas (formato novo do cache da Steam)
        static string SteamArt(string dir, params string[] names)
        {
            try
            {
                if (!Directory.Exists(dir)) return null;
                string[] all = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
                foreach (var n in names)
                    foreach (var f in all)
                        if (string.Equals(Path.GetFileName(f), n, StringComparison.OrdinalIgnoreCase)) return f;
            }
            catch { }
            return null;
        }

        static volatile string steamDir = "";

        // arte que o cliente da Steam ja guardou no PC (null se nao houver)
        public static string SteamCacheArt(string appid, string name)
        {
            return steamDir.Length == 0 ? null : SteamArt(Path.Combine(steamDir, @"appcache\librarycache", appid), name);
        }

        static void ScanSteam(List<Game> games)
        {
            string steam = null;
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) { if (k != null) steam = k.GetValue("SteamPath") as string; } } catch { }
            if (string.IsNullOrEmpty(steam))
                try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")) { if (k != null) steam = k.GetValue("InstallPath") as string; } } catch { }
            if (string.IsNullOrEmpty(steam) || !Directory.Exists(steam)) steam = @"C:\Program Files (x86)\Steam";
            if (!Directory.Exists(steam)) return;
            steam = steam.Replace('/', '\\');
            steamDir = steam;

            var libs = new List<string>();
            libs.Add(steam);
            string lf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(lf))
            {
                try
                {
                    string txt = File.ReadAllText(lf);
                    foreach (Match m in Regex.Matches(txt, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace(@"\\", @"\");
                        bool has = false;
                        foreach (var l in libs) if (string.Equals(l, p, StringComparison.OrdinalIgnoreCase)) { has = true; break; }
                        if (!has && Directory.Exists(p)) libs.Add(p);
                    }
                    // formato antigo: "1"  "D:\\SteamLibrary"
                    foreach (Match m in Regex.Matches(txt, "\"[0-9]+\"\\s+\"([A-Za-z]:\\\\\\\\[^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace(@"\\", @"\");
                        bool has = false;
                        foreach (var l in libs) if (string.Equals(l, p, StringComparison.OrdinalIgnoreCase)) { has = true; break; }
                        if (!has && Directory.Exists(p)) libs.Add(p);
                    }
                }
                catch (Exception ex) { Log.Error("varredura Steam: libraryfolders.vdf", ex); }
            }

            foreach (var lib in libs)
            {
                string appsDir = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(appsDir)) continue;
                string[] acfs;
                try { acfs = Directory.GetFiles(appsDir, "appmanifest_*.acf"); } catch { continue; }
                foreach (var acf in acfs)
                {
                    try
                    {
                        string digits = Regex.Match(Path.GetFileName(acf), "[0-9]+").Value;
                        int appid;
                        if (!int.TryParse(digits, out appid)) continue;
                        string txt = File.ReadAllText(acf);
                        string name = MatchVdf(txt, "name");
                        string inst = MatchVdf(txt, "installdir");
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(inst)) continue;
                        if (Regex.IsMatch(name, @"(?i)(redistributable|proton|steam linux runtime|steamworks|steamvr|wallpaper engine|steam controller)")) continue;
                        string dir = Path.Combine(appsDir, "common", inst);
                        if (!Directory.Exists(dir)) continue;
                        var fi = PickMainExe(dir, name, 4);
                        // Counter-Strike 2: o executavel principal e o cs2.exe (os outros sao ferramentas da Valve)
                        if (appid == 730)
                        {
                            string cs2 = Path.Combine(dir, @"game\bin\win64\cs2.exe");
                            if (File.Exists(cs2)) fi = new FileInfo(cs2);
                        }
                        string watch = fi != null ? WatchNameFor(dir, fi.FullName) : "";
                        string lc = Path.Combine(steam, @"appcache\librarycache", appid.ToString());
                        string banner = SteamArt(lc, "library_header.jpg", "library_600x338.jpg", "header.jpg", "library_hero.jpg", "library_600x338.png", "library_600x900.jpg", "library_capsule.jpg", "library_hero_blur.jpg");
                        if (string.IsNullOrEmpty(banner)) banner = FindBannerArt(dir);
                        string logo = SteamArt(lc, "logo.png");
                        var g = new Game();
                        g.Id = "Steam:" + appid;
                        g.Title = name.Trim();
                        g.Source = "Steam";
                        g.Badge = "Steam";
                        g.Exe = dir;
                        g.Dir = dir;
                        g.LaunchMode = 1;
                        g.Url = "steam://rungameid/" + appid;
                        g.Watch = watch;
                        g.IconExe = fi != null ? fi.FullName : (FirstExe(dir, 2) ?? "");
                        g.BannerPath = banner ?? "";
                        g.LogoPath = logo ?? "";
                        g.Note = "Steam";
                        g.DriveLabel = DriveLabelFor(dir);
                        games.Add(g);
                    }
                    catch (Exception ex) { Log.Error("varredura Steam: manifesto " + Path.GetFileName(acf), ex); }
                }
            }
        }

        // ---------------- Riot Games ----------------

        public static void FindRiot()
        {
            if (!string.IsNullOrEmpty(RiotClientExe) && File.Exists(RiotClientExe)) return;
            RiotBase = ""; RiotClientExe = "";
            var bases = new List<string>();
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Riot Games, Inc"))
                {
                    if (k != null)
                        foreach (var sk in k.GetSubKeyNames())
                        {
                            try
                            {
                                using (var s2 = k.OpenSubKey(sk))
                                {
                                    if (s2 == null) continue;
                                    string p = (s2.GetValue("InstallLocation") as string) ?? (s2.GetValue("Location") as string) ?? (s2.GetValue("Path") as string);
                                    if (!string.IsNullOrEmpty(p)) bases.Add(p);
                                }
                            }
                            catch { }
                        }
                }
            }
            catch { }
            foreach (var d in Drives())
            {
                bases.Add(Path.Combine(d, "Riot Games"));
                bases.Add(Path.Combine(d, @"Program Files\Riot Games"));
                bases.Add(Path.Combine(d, @"Program Files (x86)\Riot Games"));
            }
            foreach (var b in bases)
            {
                try
                {
                    if (string.IsNullOrEmpty(b)) continue;
                    string[] cands = new string[] {
                        Path.Combine(b, @"Riot Client\RiotClientServices.exe"),
                        Path.Combine(b, "RiotClientServices.exe"),
                        Path.Combine(b, @"Riot Client\RiotClientServices.exe")
                    };
                    foreach (var c in cands)
                    {
                        if (File.Exists(c))
                        {
                            RiotClientExe = c;
                            RiotBase = Path.GetDirectoryName(c);
                            if (Path.GetFileName(RiotBase).Equals("Riot Client", StringComparison.OrdinalIgnoreCase)) RiotBase = Path.GetDirectoryName(RiotBase);
                            return;
                        }
                    }
                }
                catch { }
            }
        }

        static void ScanRiot(List<Game> games)
        {
            FindRiot();
            if (string.IsNullOrEmpty(RiotClientExe)) return;
            string root = RiotBase;
            AddRiot(games, root, "league_of_legends", "League of Legends", @"League of Legends\LeagueClient.exe", "League of Legends", "MOBA 5 contra 5 em equipe", 196);
            AddRiot(games, root, "teamfighttactics", "Teamfight Tactics", @"Teamfight Tactics\Live\TFTClient.exe", "TFTClient-Win64-Shipping;TFTClient", "Auto-battler estratégico do universo de LoL", 272);
            AddRiot(games, root, "valorant", "VALORANT", @"VALORANT\live\VALORANT.exe", "VALORANT-Win64-Shipping;VALORANT", "FPS tático 5 contra 5", 356);
            AddRiot(games, root, "bacon", "Legends of Runeterra", @"Legends of Runeterra\LoR.exe", "LoR", "Jogo de cartas de Runeterra", 38);
        }

        static void AddRiot(List<Game> games, string root, string product, string title, string relExe, string watch, string desc, int tint)
        {
            try
            {
                // relExe pode ter 2 niveis (ex.: VALORANT\live\VALORANT.exe); a pasta do jogo e a primeira abaixo de root
                string first = relExe.Split('\\')[0];
                string productDir = Path.Combine(root, first);
                string exeFull = Path.Combine(root, relExe);
                if (!Directory.Exists(productDir)) return;
                var g = new Game();
                g.Id = "Riot:" + product;
                g.Title = title;
                g.Source = "Riot";
                g.Badge = "Riot";
                g.Exe = RiotClientExe;
                g.Dir = productDir;
                g.Product = product;
                g.Patchline = "live";
                g.LaunchMode = 2;
                g.Watch = watch;
                g.IconExe = File.Exists(exeFull) ? exeFull : RiotClientExe;
                g.Desc = desc;
                g.Note = "Riot Client";
                g.Tint = tint;
                g.DriveLabel = DriveLabelFor(productDir);
                games.Add(g);
            }
            catch (Exception ex) { Log.Error("varredura Riot: " + title, ex); }
        }

        // ---------------- pastas/arquivos auxiliares ----------------

        static string FirstExe(string dir, int maxDepth)
        {
            var cands = new List<FileInfo>();
            CollectExes(dir, 0, maxDepth, cands);
            foreach (var f in cands) if (!BadExe.IsMatch(f.Name) && f.Length >= 80 * 1024) return f.FullName;
            if (cands.Count > 0) return cands[0].FullName;
            return null;
        }
    }
}
