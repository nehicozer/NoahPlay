// ============================================================
//  NOAH PLAY - varredura dos jogos instalados (parte 3)
//  O que as lojas anotam no Windows (EA, Ubisoft, Rockstar,
//  Battle.net, Amazon, HoYoverse, Roblox) e os jogos da
//  Microsoft Store instalados fora da pasta XboxGames.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NoahPlay
{
    public static partial class Scanner
    {
        // nomes das pastas em que as lojas costumam instalar
        static readonly string[] StoreFolders = {
            "EA Games", "Origin Games", @"Ubisoft\Ubisoft Game Launcher\games", "Rockstar Games",
            "GOG Games", @"GOG Galaxy\Games", "Epic Games", @"Amazon Games\Library"
        };

        // dentro das pastas acima, o que e programa da loja e nao jogo
        static readonly HashSet<string> StoreNotGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Launcher", "Social Club", "DirectXRedist", "EA Desktop", "Epic Online Services", "GalaxyCommunication"
        };

        static readonly Regex GamePublisher = new Regex(@"(?i)(blizzard|activision|mihoyo|cognosphere|hoyoverse|rockstar games|electronic arts|ubisoft|kuro games|nexon|ncsoft|gameforge|wargaming|garena|innersloth)");
        static readonly Regex NotAGame = new Regex(@"(?i)(launcher|battle\.net|social club|\bconnect\b|\bea app\b|ea desktop|^origin$|redistributable|runtime|driver|anti.?cheat|\bupdate|\bsdk\b|\beditor\b|riot client|valorant|league of legends|runeterra|teamfight)");

        // pasta de instalacao -> nome do jogo, segundo o proprio Windows
        static List<KeyValuePair<string, string>> RegisteredGames()
        {
            var res = new List<KeyValuePair<string, string>>();
            EachKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\EA Games", delegate(string name, RegistryKey k)
            {
                Found(res, k.GetValue("Install Dir") as string, name);
            });
            EachKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs", delegate(string id, RegistryKey k)
            {
                string dir = k.GetValue("InstallDir") as string;
                if (!string.IsNullOrEmpty(dir)) Found(res, dir, Path.GetFileName(dir.Replace('/', '\\').TrimEnd('\\')));
            });
            EachKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Rockstar Games", delegate(string name, RegistryKey k)
            {
                if (!StoreNotGames.Contains(name) && !NotAGame.IsMatch(name)) Found(res, k.GetValue("InstallFolder") as string, name);
            });
            // lista de programas instalados: so entra o que e de uma editora de jogos ou veio da Amazon Games
            foreach (var hive in new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (string path in new string[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                    EachKey(hive, path, delegate(string id, RegistryKey k)
                    {
                        string name = k.GetValue("DisplayName") as string;
                        if (string.IsNullOrEmpty(name) || NotAGame.IsMatch(name)) return;
                        string publisher = k.GetValue("Publisher") as string ?? "";
                        string remove = k.GetValue("UninstallString") as string ?? "";
                        if (GamePublisher.IsMatch(publisher) || remove.IndexOf("Amazon Game Remover", StringComparison.OrdinalIgnoreCase) >= 0)
                            Found(res, k.GetValue("InstallLocation") as string, name);
                    });
            return res;
        }

        static void Found(List<KeyValuePair<string, string>> list, string dir, string name)
        {
            if (string.IsNullOrEmpty(dir)) return;
            dir = dir.Trim('"', ' ').Replace('/', '\\').TrimEnd('\\');
            if (dir.Length < 4) return; // nunca a raiz de um disco
            // nem a propria pasta de programas: algum instalador anota so ela
            string leaf = Path.GetFileName(dir);
            if (leaf.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase) || leaf.Equals("Windows", StringComparison.OrdinalIgnoreCase)) return;
            list.Add(new KeyValuePair<string, string>(dir, name));
        }

        static void EachKey(RegistryKey hive, string path, Action<string, RegistryKey> visit)
        {
            try
            {
                using (RegistryKey all = hive.OpenSubKey(path))
                {
                    if (all == null) return;
                    foreach (string name in all.GetSubKeyNames())
                    {
                        try { using (RegistryKey k = all.OpenSubKey(name)) if (k != null) visit(name, k); }
                        catch (Exception ex) { Log.Error("varredura: registro " + path + "\\" + name, ex); }
                    }
                }
            }
            catch (Exception ex) { Log.Error("varredura: registro " + path, ex); }
        }

        // Jogos da Microsoft Store / Xbox onde quer que estejam: todo jogo tem um MicrosoftGame.config
        // no pacote. O Minecraft Launcher e o Roblox da loja entram pelo nome.
        static void ScanStorePackages(List<Game> games)
        {
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in games) if (g.LaunchMode == 3) known.Add(g.Url);
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in games) titles.Add(Norm(g.Title));

            foreach (var app in ShellApps())
            {
                try
                {
                    string aumid = app.Key, title = app.Value;
                    if (known.Contains(aumid) || title.Length == 0 || titles.Contains(Norm(title))) continue;
                    string root = RegisteredPackageRoot(aumid);
                    if (root.Length == 0) continue;
                    string cfg = PickFile(root, "MicrosoftGame.config", "MicrosoftGame.Config");
                    bool byName = title == "Minecraft Launcher" || title == "Roblox";
                    if (cfg == "" && !byName) continue;
                    string exe = "", icon = "";
                    if (cfg != "")
                    {
                        string rel = Attr("Executable", "Name", File.ReadAllText(cfg));
                        if (!string.IsNullOrEmpty(rel)) exe = PickFile(root, rel.Replace('/', '\\'));
                    }
                    icon = PickFile(root, @"Resources\Square480x480Logo.png", "Square480x480Logo.png", @"Resources\Logo.png", "Logo.png", @"Resources\StoreLogo.png", "StoreLogo.png", @"Assets\StoreLogo.png");
                    var game = new Game();
                    game.Id = "Store:" + aumid;
                    game.Title = title;
                    game.Source = "Xbox";
                    game.Badge = "Xbox";
                    game.Exe = exe;
                    game.Dir = root;
                    game.IconExe = exe;
                    game.IconPng = icon;
                    game.Watch = BuildWatchList(exe, root);
                    game.Note = "Xbox";
                    game.Desc = "Jogo Xbox / Microsoft Store";
                    game.DriveLabel = DriveLabelFor(root);
                    game.LaunchMode = 3;
                    game.Url = aumid;
                    known.Add(aumid);
                    titles.Add(Norm(title));
                    games.Add(game);
                }
                catch (Exception ex) { Log.Error("varredura Microsoft Store: " + app.Value, ex); }
            }
        }
    }
}
