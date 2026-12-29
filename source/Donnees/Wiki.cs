using System.Net;
using System.Net.Http;

namespace BarakTracker;

/// <summary>
/// Photos "où chercher" du wiki de la communauté (Fandom, licence CC BY-NC-SA).
/// Le programme lit seulement la liste des photos d'une page (interface publique du wiki).
/// Les images elles-mêmes sont affichées par le navigateur, directement depuis le wiki.
/// </summary>
public static class Wiki
{
    static readonly HttpClient http = Creer();
    static readonly SemaphoreSlim un = new(1, 1);
    const string Vide = "{\"images\":[]}";
    const string Hote = "https://static.wikia.nocookie.net/";

    static HttpClient Creer()
    {
        var h = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(25) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("TarkovSentinel/" + Program.Version + " (application compagnon personnelle)");
        return h;
    }

    static string Attr(string balise, string nom)
    {
        var m = Regex.Match(balise, "\\s" + Regex.Escape(nom) + "=\"([^\"]*)\"");
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;
    }

    static string Taille(string u, int largeur)
    {
        int r = u.IndexOf("/revision/latest", StringComparison.Ordinal);
        if (r < 0) return u;
        int q = u.IndexOf('?', r);
        return u.Substring(0, r) + "/revision/latest/scale-to-width-down/" + largeur + (q >= 0 ? u.Substring(q) : "");
    }

    static List<(string url, string legende)> Images(string html, bool tout)
    {
        var l = new List<(string, string)>(); var vus = new HashSet<string>();
        foreach (Match m in Regex.Matches(html, "<img\\b[^>]*>"))
        {
            string b = m.Value;
            string src = Attr(b, "data-src") ?? Attr(b, "src");
            if (src == null || !src.StartsWith(Hote, StringComparison.Ordinal) || src.Contains('"') || src.Contains('<')) continue;
            int.TryParse(Attr(b, "width"), out int w);
            if (w < 150) continue;
            if (tout && Attr(b, "data-relevant") != "1") continue;
            string cle = Attr(b, "data-image-key") ?? src;
            if (!vus.Add(cle)) continue;
            l.Add((src, Attr(b, "alt") ?? ""));
        }
        return l;
    }

    public static async Task<string> Pour(string id)
    {
        if (!Donnees.Quetes.TryGetValue(id ?? "", out var q) || string.IsNullOrEmpty(q.Wiki)) return Vide;
        string dir = Path.Combine(Donnees.Dossier, "cache", "wiki");
        Directory.CreateDirectory(dir);
        string f = Path.Combine(dir, id + ".json");
        bool Frais() => File.Exists(f) && (DateTime.Now - File.GetLastWriteTime(f)).TotalDays < 14;
        if (Frais()) return await File.ReadAllTextAsync(f);
        int i = q.Wiki.IndexOf("/wiki/", StringComparison.Ordinal);
        if (i < 0) return Vide;
        string titre = q.Wiki.Substring(i + 6);
        await un.WaitAsync();
        try
        {
            if (Frais()) return await File.ReadAllTextAsync(f);
            string json = await http.GetStringAsync("https://escapefromtarkov.fandom.com/api.php?action=parse&format=json&redirects=1&prop=text&page=" + titre);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("parse", out var parse)) return Vide;
            string html = parse.GetProperty("text").GetProperty("*").GetString() ?? "";
            int g = html.IndexOf("id=\"Guide\"", StringComparison.Ordinal);
            var images = new List<(string url, string legende)>();
            if (g >= 0)
            {
                int fin = html.IndexOf("<h2", g, StringComparison.Ordinal);
                images = Images(fin > 0 ? html.Substring(g, fin - g) : html.Substring(g), false);
            }
            if (images.Count == 0) images = Images(html, true);
            var arr = new JsonArray();
            foreach (var im in images.Take(24)) arr.Add(new JsonObject { ["u"] = Taille(im.url, 1600), ["m"] = Taille(im.url, 480), ["l"] = im.legende });
            var o = new JsonObject { ["page"] = q.Wiki, ["images"] = arr, ["source"] = "Wiki Escape from Tarkov (Fandom), licence CC BY-NC-SA" };
            string s = o.ToJsonString();
            await File.WriteAllTextAsync(f, s);
            return s;
        }
        catch (Exception ex)
        {
            return new JsonObject { ["images"] = new JsonArray(), ["page"] = q.Wiki, ["erreur"] = ex.Message }.ToJsonString();
        }
        finally { un.Release(); }
    }

    /// <summary>Prépare à l'avance la liste des photos des quêtes en cours, doucement (une page à la fois).</summary>
    public static void Prechauffer()
    {
        // Pendant les essais, jamais d'Internet de sa propre initiative (une photo demandée par la page reste possible).
        if (Program.Test) return;
        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(5000);
                List<string> ids;
                lock (Etat.Verrou) ids = Etat.QuetesMode().Where(k => k.Value.S == "active").Select(k => k.Key).ToList();
                foreach (var id in ids) { await Pour(id); await Task.Delay(1200); }
            }
            catch { }
        });
    }
}
