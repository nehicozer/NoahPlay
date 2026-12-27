// ============================================================
//  NOAH PLAY - capas oficiais baixadas da loja da Steam
//  (tambem serve para jogos de outras lojas que existem na Steam)
//  Cada imagem e baixada uma vez e fica guardada no PC.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;

namespace NoahPlay
{
    public static class WebArt
    {
        const string Cdn = "https://cdn.cloudflare.steamstatic.com/steam/apps/";

        static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "ArtesWeb2"); }
        }

        static string Key(Game g)
        {
            var sb = new StringBuilder();
            uint h = 2166136261;
            foreach (char c in g.Id) { h ^= c; h *= 16777619; }
            foreach (char c in g.Title) if (char.IsLetterOrDigit(c) && sb.Length < 40) sb.Append(c);
            return sb + "-" + h.ToString("x8");
        }

        static string Root { get { return Path.GetDirectoryName(Dir); } }
        static string CustomArtDir { get { return Path.Combine(Root, "CapasFixas"); } }
        static string ThumbDir { get { return Path.Combine(Root, "CapasW"); } }

        static readonly object CatalogLock = new object();
        static Dictionary<string, string> catalog;

        static string CatalogArt(Game g)
        {
            lock (CatalogLock)
            {
                if (catalog == null)
                {
                    catalog = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalogo");
                    string index = Path.Combine(folder, "index.tsv");
                    try
                    {
                        if (File.Exists(index)) foreach (string line in File.ReadAllLines(index, Encoding.UTF8))
                        {
                            string[] parts = line.Split('\t');
                            if (parts.Length != 4) continue;
                            string file = Path.Combine(folder, parts[3].Replace('/', Path.DirectorySeparatorChar));
                            if (!File.Exists(file)) continue;
                            string key = Norm(parts[2]);
                            if (!catalog.ContainsKey(key)) catalog[key] = file;
                            if (parts[0] == "Steam") catalog["Steam:" + parts[1]] = file;
                        }
                    }
                    catch (Exception ex) { Log.Error("catalogo: ler index.tsv", ex); }
                }
                string found;
                if (catalog.TryGetValue(g.Id ?? "", out found) ||
                    catalog.TryGetValue(Norm(g.Title), out found)) return found;
                return null;
            }
        }

        static string BundledRiotArt(Game g)
        {
            if (g.Source != "Riot" || string.IsNullOrEmpty(g.Product)) return null;
            string name = g.Product;
            if (name != "valorant" && name != "league_of_legends" &&
                name != "teamfighttactics" && name != "bacon") return null;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "artes", name + ".jpg");
            return File.Exists(path) ? path : null;
        }

        static string FileTitle(string title)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) title = title.Replace(c.ToString(), "");
            return title.Trim();
        }

        // imagem escolhida por voce tem prioridade; depois, a capa oficial ja baixada
        static string Chosen(Game g)
        {
            foreach (string ext in new string[] { ".jpg", ".png", ".jpeg" })
            {
                string mine = Path.Combine(CustomArtDir, FileTitle(g.Title) + ext);
                if (File.Exists(mine)) return mine;
            }
            string art = Path.Combine(Dir, Key(g) + ".jpg");
            return File.Exists(art) ? art : null;
        }

        static string CustomCover(Game g)
        {
            foreach (string ext in new string[] { ".jpg", ".png", ".jpeg" })
            {
                string file = Path.Combine(CustomArtDir, FileTitle(g.Title) + ext);
                if (File.Exists(file)) return file;
            }
            return null;
        }

        public static string SetCustomCover(Game g, string source)
        {
            Directory.CreateDirectory(CustomArtDir);
            string dest = Path.Combine(CustomArtDir, FileTitle(g.Title) + ".jpg");
            using (var image = Image.FromFile(source))
            using (var copy = new Bitmap(image))
            {
                if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                    copy.Save(dest, System.Drawing.Imaging.ImageFormat.Jpeg);
            }
            return dest;
        }

        public static void ApplyCached(Game g)
        {
            try
            {
                Directory.CreateDirectory(CustomArtDir);
                string art = CustomCover(g) ?? BundledRiotArt(g) ?? CatalogArt(g) ?? Chosen(g);
                if (art == null) return;
                g.BannerPath = art;
                g.LogoPath = ""; // a capa ja traz o nome do jogo
            }
            catch (Exception ex) { Log.Error("capa: aplicar capa guardada", ex); }
        }

        // miniaturas fixas para o W: carregam na hora, sem esperar a biblioteca
        public static List<Game> LoadThumbs()
        {
            var list = new List<Game>();
            try
            {
                if (!Directory.Exists(ThumbDir)) return list;
                foreach (string f in Directory.GetFiles(ThumbDir, "*.jpg"))
                {
                    Bitmap b = Scanner.LoadBitmap(f);
                    if (b != null) list.Add(new Game { Id = "w:" + f, Title = Path.GetFileNameWithoutExtension(f).Split('~')[0], Banner = b });
                    if (list.Count >= 40) break;
                }
            }
            catch (Exception ex) { Log.Error("capas: carregar miniaturas", ex); }
            return list;
        }

        // chamado em segundo plano: le sempre dos arquivos, nunca das imagens que a tela esta desenhando
        public static void SaveThumbs(List<Game> games)
        {
            try
            {
                Directory.CreateDirectory(ThumbDir);
                var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in games)
                {
                    try
                    {
                        string src = g.BannerPath;
                        if (string.IsNullOrEmpty(src) || !File.Exists(src)) continue;
                        string name = FileTitle(g.Title).Replace('~', ' ') + "~" + Key(g) + ".jpg";
                        string dest = Path.Combine(ThumbDir, name);
                        keep.Add(dest);
                        if (File.Exists(dest) && File.GetLastWriteTimeUtc(dest) >= File.GetLastWriteTimeUtc(src)) continue;
                        using (Bitmap b = Scanner.LoadScaled(src, 420))
                            if (b != null) b.Save(dest, System.Drawing.Imaging.ImageFormat.Jpeg);
                    }
                    catch (Exception ex) { Log.Error("salvar miniatura", ex); }
                }
                if (keep.Count > 0)
                    foreach (string f in Directory.GetFiles(ThumbDir, "*.jpg"))
                        if (!keep.Contains(f)) try { File.Delete(f); } catch { }
            }
            catch (Exception ex) { Log.Error("salvar miniaturas", ex); }
        }

        // baixa a arte de um jogo; devolve true se chegou algo novo
        public static bool Download(Game g)
        {
            if (BundledRiotArt(g) != null || CatalogArt(g) != null) return false;
            try
            {
                Directory.CreateDirectory(Dir);
                string art = Path.Combine(Dir, Key(g) + ".jpg");
                string miss = Path.Combine(Dir, Key(g) + ".miss");
                if (File.Exists(art)) return false;
                if (File.Exists(miss) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(miss)).TotalDays < 7) return false;
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2

                // Para outros launchers, use o catalogo local ou uma capa escolhida.
                // Evita enviar titulos locais a uma busca externa.
                string id = g.Source == "Steam" && g.Id.StartsWith("Steam:") ? g.Id.Substring(6) : null;
                if (id != null)
                {
                    // capa oficial de destaque: arte do jogo com o nome, clara e colorida
                    if (Save(Cdn + id + "/capsule_616x353.jpg", art) || Save(HeaderUrl(id), art) || Save(Cdn + id + "/library_hero.jpg", art)) return true;
                }
                File.WriteAllText(miss, "");
            }
            catch (Exception ex) { Log.Error("download da capa oficial", ex); } // sem internet: tenta de novo na proxima abertura
            return false;
        }

        static HttpWebResponse Open(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 6000;
            req.ReadWriteTimeout = 6000;
            req.UserAgent = "NoahPlay";
            return (HttpWebResponse)req.GetResponse();
        }

        static string Text(string url)
        {
            using (var res = Open(url))
            using (var r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                return r.ReadToEnd();
        }

        // false = a imagem nao existe; erros de rede sobem para quem chamou
        static bool Save(string url, string path)
        {
            if (url == null) return false;
            string tmp = path + ".tmp";
            try
            {
                using (var res = Open(url))
                using (var input = res.GetResponseStream())
                using (var output = File.Create(tmp))
                    input.CopyTo(output);
                using (Image.FromFile(tmp)) { } // confere se e mesmo uma imagem
                File.Copy(tmp, path, true);
                return true;
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return false;
                throw;
            }
            finally { try { File.Delete(tmp); } catch (Exception ex) { Log.Error("salvar capa: remover temporario", ex); } }
        }

        static string Norm(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        static string FindAppId(string title)
        {
            string want = Norm(title);
            if (want.Length < 2) return null;
            var root = Json.Obj(Text("https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(title)));
            var items = Json.GetList(root, "items");
            if (items == null) return null;
            string close = null;
            foreach (var o in items)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string name = Norm(Json.S(d, "name", ""));
                string id = Json.I(d, "id", 0).ToString();
                if (name == want) return id;
                if (close == null && want.Length >= 6 && name.StartsWith(want)) close = id;
            }
            return close;
        }

        // jogos novos guardam a capa em outro endereco, informado pela loja
        static string HeaderUrl(string id)
        {
            var root = Json.Obj(Text("https://store.steampowered.com/api/appdetails?filters=basic&appids=" + id));
            var data = Json.GetDict(Json.GetDict(root, id), "data");
            string url = Json.S(data, "header_image", "");
            return url.Length == 0 ? null : url;
        }
    }
}
