// ============================================================
//  NOAH PLAY - capas em alta resolucao (arte oficial da Steam)
//  1) a mesma capa da loja no tamanho dobrado (1232x706);
//  2) a arte grande da biblioteca com o logo oficial por cima.
//  Cada capa e baixada uma vez. Sem arte grande, fica a capa atual.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;

namespace NoahPlay
{
    public static class HdArt
    {
        const int OutW = 1232, OutH = 706;
        const int GoodWidth = 900;      // capa atual com essa largura ja serve
        const int RetryDays = 14;
        static string storeApi = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=";
        static string[] hosts = { "https://shared.cloudflare.steamstatic.com/store_item_assets/", "https://cdn.cloudflare.steamstatic.com/" };

        // capas que o Neto escolheu e estao no catalogo: nunca trocar
        static readonly string[] Keep = { "1815780", "377160" };

        static string detailsApi = "https://store.steampowered.com/api/appdetails?filters=basic&appids=";

        static readonly object IdsLock = new object();
        static Dictionary<string, string[]> ids; // titulo normalizado -> { appid, nome esperado }

        public static string PathFor(string key) { return Path.Combine(Folder, key + ".jpg"); }

        static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoahPlay", "CapasHD"); }
        }

        // jogos de outras lojas que tambem existem na Steam (lista local: nenhum titulo sai do PC)
        static string[] SteamId(Game g)
        {
            if (g.Id != null && g.Id.StartsWith("Steam:")) return new string[] { g.Id.Substring(6), "" };
            lock (IdsLock)
            {
                if (ids == null)
                {
                    ids = new Dictionary<string, string[]>();
                    string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalogo");
                    try
                    {
                        foreach (string line in ReadLines(Path.Combine(folder, "steam-ids.tsv")))
                        {
                            string[] p = line.Split('\t');
                            if (p.Length == 3) ids[WebArt.Norm(p[0])] = new string[] { p[1], p[2] };
                        }
                        foreach (string line in ReadLines(Path.Combine(folder, "index.tsv")))
                        {
                            string[] p = line.Split('\t');
                            if (p.Length != 4 || p[0] != "Steam") continue;
                            string key = WebArt.Norm(p[2]);
                            if (!ids.ContainsKey(key)) ids[key] = new string[] { p[1], p[2] };
                        }
                    }
                    catch (Exception ex) { Log.Error("capas HD: ler catalogo", ex); }
                }
                string[] found;
                return ids.TryGetValue(WebArt.Norm(g.Title), out found) ? found : null;
            }
        }

        static string[] ReadLines(string file)
        {
            return File.Exists(file) ? File.ReadAllLines(file, Encoding.UTF8) : new string[0];
        }

        static int WidthOf(string file)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return 0;
                using (var fs = File.OpenRead(file))
                using (var img = Image.FromStream(fs, false, false)) return img.Width;
            }
            catch { return 0; }
        }

        // Devolve true quando chegou uma capa nova.
        public static bool Download(Game g, string key, string currentArt)
        {
            string[] steam = SteamId(g);
            if (steam == null || Array.IndexOf(Keep, steam[0]) >= 0) return false;
            string art = PathFor(key), miss = Path.ChangeExtension(art, ".miss");
            if (File.Exists(art) || WidthOf(currentArt) >= GoodWidth) return false;
            if (File.Exists(miss) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(miss)).TotalDays < RetryDays) return false;
            Directory.CreateDirectory(Folder);

            string id = steam[0];
            Dictionary<string, object> item = StoreItem(id);
            // jogo de outra loja: so usa a arte se a Steam confirmar que o numero e desse jogo
            string name = Json.S(item, "name", "");
            if (steam[1].Length > 0 && name.Length == 0) name = NameFromStore(id);
            if (steam[1].Length > 0 && !SameName(name, steam[1]))
            {
                File.WriteAllText(miss, "nome diferente");
                return false;
            }
            var assets = Json.GetDict(item, "assets");
            string format = Json.S(assets, "asset_url_format", "");

            string from = SaveCapsule(id, assets, format, art) ? "capa dobrada" : (SaveHero(id, assets, format, art) ? "arte grande + logo" : "nao encontrada");
            Log.WriteLine("[CapaHD] " + g.Title + " (" + id + "): " + from);
            if (File.Exists(art)) { File.Delete(miss); return true; }
            File.WriteAllText(miss, "");
            return false;
        }

        static bool SameName(string a, string b)
        {
            a = WebArt.Norm(a); b = WebArt.Norm(b);
            return a.Length >= 4 && b.Length >= 4 && (a.StartsWith(b) || b.StartsWith(a));
        }

        static string NameFromStore(string id)
        {
            byte[] data = Get(detailsApi + id);
            if (data == null) return "";
            return Json.S(Json.GetDict(Json.GetDict(Json.Obj(Encoding.UTF8.GetString(data)), id), "data"), "name", "");
        }

        static Dictionary<string, object> StoreItem(string id)
        {
            string query = "{\"ids\":[{\"appid\":" + id + "}],\"context\":{\"language\":\"english\",\"country_code\":\"BR\"},\"data_request\":{\"include_assets\":true}}";
            byte[] data = Get(storeApi + Uri.EscapeDataString(query));
            if (data == null) return null;
            var list = Json.GetList(Json.GetDict(Json.Obj(Encoding.UTF8.GetString(data)), "response"), "store_items");
            return list != null && list.Count > 0 ? list[0] as Dictionary<string, object> : null;
        }

        // enderecos possiveis de uma arte: o informado pela loja e o padrao antigo
        static List<string> Urls(string id, Dictionary<string, object> assets, string format, string field, string big, string plain)
        {
            var names = new List<string>();
            string listed = Json.S(assets, field + "_2x", "");
            if (listed.Length > 0) names.Add(listed);
            string normal = Json.S(assets, field, "");
            if (normal.Length > 0 && big != null) names.Add(normal.Replace(".jpg", "_2x.jpg"));
            if (normal.Length > 0 && plain != null) names.Add(normal);
            var urls = new List<string>();
            if (format.Length > 0)
                foreach (string n in names) urls.Add(hosts[0] + format.Replace("${FILENAME}", n));
            if (big != null) urls.Add(hosts[1] + "steam/apps/" + id + "/" + big);
            if (plain != null) urls.Add(hosts[1] + "steam/apps/" + id + "/" + plain);
            return urls;
        }

        static Bitmap FirstImage(List<string> urls, int minWidth)
        {
            foreach (string url in urls)
            {
                byte[] data = Get(url);
                if (data == null) continue;
                Bitmap b = Decode(data);
                if (b == null) continue;
                if (b.Width >= minWidth) return b;
                b.Dispose();
            }
            return null;
        }

        static bool SaveCapsule(string id, Dictionary<string, object> assets, string format, string art)
        {
            using (Bitmap b = FirstImage(Urls(id, assets, format, "main_capsule", "capsule_616x353_2x.jpg", null), GoodWidth))
            {
                if (b == null) return false;
                SaveJpeg(b, art);
                return true;
            }
        }

        static bool SaveHero(string id, Dictionary<string, object> assets, string format, string art)
        {
            // a propria Steam costuma ter essas artes guardadas no PC
            Bitmap logo = Scanner.LoadBitmap(Scanner.SteamCacheArt(id, "logo.png")) ??
                FirstImage(Urls(id, assets, format, "logo", null, "logo.png"), 60);
            if (logo == null) return false; // sem o logo a capa ficaria sem o nome do jogo
            using (logo)
            {
                Bitmap hero = Scanner.LoadBitmap(Scanner.SteamCacheArt(id, "library_hero.jpg"));
                if (hero != null && hero.Width < 1900) { hero.Dispose(); hero = null; }
                if (hero == null) hero = FirstImage(Urls(id, assets, format, "library_hero", null, "library_hero.jpg"), 1900);
                if (hero == null) return false;
                using (hero)
                using (Bitmap cover = Compose(hero, logo))
                    SaveJpeg(cover, art);
                return true;
            }
        }

        // arte grande cortada no formato do cartao, com o logo no centro
        static Bitmap Compose(Bitmap hero, Bitmap logo)
        {
            var outp = new Bitmap(OutW, OutH, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(outp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Black);
                float s = Math.Max((float)OutW / hero.Width, (float)OutH / hero.Height);
                float w = OutW / s, h = OutH / s;
                g.DrawImage(hero, new RectangleF(-1, -1, OutW + 2, OutH + 2), new RectangleF((hero.Width - w) / 2f, (hero.Height - h) / 2f, w, h), GraphicsUnit.Pixel);

                float ls = Math.Min(OutW * 0.62f / logo.Width, OutH * 0.40f / logo.Height);
                float lw = logo.Width * ls, lh = logo.Height * ls;
                var r = new RectangleF((OutW - lw) / 2f, OutH * 0.46f - lh / 2f, lw, lh);
                // sombra suave atras do logo, para ler o nome em cima de arte clara
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(RectangleF.Inflate(r, lw * 0.28f, lh * 0.60f));
                    using (var shade = new PathGradientBrush(path))
                    {
                        shade.CenterColor = Color.FromArgb(135, 0, 0, 0);
                        shade.SurroundColors = new Color[] { Color.FromArgb(0, 0, 0, 0) };
                        g.FillPath(shade, path);
                    }
                }
                g.DrawImage(logo, r);
            }
            return outp;
        }

        static void SaveJpeg(Bitmap b, string path)
        {
            string tmp = path + ".tmp";
            ImageCodecInfo jpeg = Array.Find(ImageCodecInfo.GetImageEncoders(), delegate(ImageCodecInfo c) { return c.FormatID == ImageFormat.Jpeg.Guid; });
            using (var p = new EncoderParameters(1))
            {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                b.Save(tmp, jpeg, p);
            }
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }

        static Bitmap Decode(byte[] data)
        {
            try
            {
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms)) return new Bitmap(img);
            }
            catch { return null; }
        }

        // null = a Steam respondeu que nao tem; falha de internet sobe para tentar na proxima abertura
        static byte[] Get(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            req.UserAgent = "NoahPlay";
            try
            {
                using (var res = (HttpWebResponse)req.GetResponse())
                using (var input = res.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    input.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r == null) throw;
                int code = (int)r.StatusCode;
                r.Close();
                if (code == 429 || code >= 500) throw;
                return null;
            }
        }
    }
}
