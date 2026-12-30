// ============================================================
//  NOAH PLAY - jogos so de mouse e teclado
//  Ficam numa aba propria; as outras mostram os de controle.
//  Quem decide, nesta ordem: a escolha feita a mao, a lista
//  abaixo, o que a loja da Steam informa. Na duvida, o jogo
//  fica com os de controle.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NoahPlay
{
    public partial class MainForm
    {
        const string MouseTab = "Mouse e teclado";
        bool checkingControllers;

        // jogos conhecidos sem suporte a controle no PC (so letras e numeros, minusculo)
        static readonly HashSet<string> KnownMouseGames = new HashSet<string> {
            "valorant", "leagueoflegends", "teamfighttactics", "legendsofruneterra",
            "counterstrike", "counterstrike2", "counterstrikeglobaloffensive", "dota2",
            "bloonstd6", "hearthstone", "heroesofthestorm", "starcraft", "starcraftii",
            "warcraftiii", "worldofwarcraft", "magicthegatheringarena"
        };

        bool IsMouseOnly(Game g)
        {
            bool mouse;
            if (config.MouseChoice.TryGetValue(g.Id, out mouse)) return mouse;
            if (KnownMouseGames.Contains(Regex.Replace(g.Title.ToLowerInvariant(), "[^a-z0-9]", ""))) return true;
            return config.MouseStore.TryGetValue(g.Id, out mouse) && mouse;
        }

        // Favoritos mostra tudo o que a pessoa marcou, dos dois lados.
        bool InCategory(Game g, string cat)
        {
            if (cat == "Favoritos") return g.Favorite;
            if (cat == MouseTab) return IsMouseOnly(g);
            return !IsMouseOnly(g) && (cat == "Todos" || g.Source == cat);
        }

        // a faixa "Continuar jogando" segue o lado da aba
        bool ShowsAsRecent(Game g)
        {
            return g.LastPlayed > 0 && (category == "Favoritos" || IsMouseOnly(g) == (category == MouseTab));
        }

        void ToggleMouseOnly()
        {
            Game g = Current;
            if (g == null) return;
            bool mouse = !IsMouseOnly(g);
            config.MouseChoice[g.Id] = mouse;
            config.Save();
            int at = selected;
            Sfx("favoritar");
            sceneArtEpoch++;
            RebuildCategories(g.Id);
            // o jogo saiu desta aba: a selecao fica no mesmo lugar, sem voltar ao comeco
            if (!viewGames.Exists(delegate(Game x) { return x.Id == g.Id; }) && viewGames.Count > 0)
            {
                selected = Math.Max(0, Math.Min(at, viewGames.Count - 1));
                UpdateScrollTarget(GetLayout());
            }
            Toast(g.Title + (mouse ? " foi para Mouse e teclado" : " voltou para os jogos de controle"));
        }

        // Pergunta a loja da Steam, uma vez por jogo, se ele aceita controle. Sem internet, tenta na proxima.
        void CheckControllerSupport(List<Game> games)
        {
            if (checkingControllers) return;
            var ids = new List<string>();
            foreach (var g in games)
                if (g.Id.StartsWith("Steam:") && !config.MouseStore.ContainsKey(g.Id)) ids.Add(g.Id);
            if (ids.Count == 0) return;
            checkingControllers = true;
            var worker = new Thread(delegate()
            {
                foreach (string id in ids)
                {
                    try
                    {
                        bool? mouse = AskSteam(id.Substring(6));
                        if (mouse == null) continue;
                        string key = id;
                        Ui(delegate
                        {
                            config.MouseStore[key] = mouse.Value;
                            if (!mouse.Value) return;
                            sceneArtEpoch++;
                            RebuildCategories(null);
                        });
                    }
                    catch (Exception ex) { Log.Error("consultar controle na Steam", ex); break; }
                }
                Ui(delegate { config.Save(); checkingControllers = false; });
            });
            worker.IsBackground = true;
            worker.Priority = ThreadPriority.BelowNormal;
            worker.Start();
        }

        // true = a ficha da loja nao fala em controle; null = a loja nao respondeu sobre o jogo
        static bool? AskSteam(string appid)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create("https://store.steampowered.com/api/appdetails?filters=categories&appids=" + appid);
            req.Timeout = 6000;
            req.ReadWriteTimeout = 6000;
            req.UserAgent = "NoahPlay";
            string json;
            using (var res = req.GetResponse())
            using (var reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                json = reader.ReadToEnd();
            if (!json.Contains("\"categories\"")) return null;
            // 28 = controle completo, 18 = parcial
            return !Regex.IsMatch(json, "\"id\":\\s*(18|28)\\b");
        }
    }
}
