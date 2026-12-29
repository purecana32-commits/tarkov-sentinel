using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using Microsoft.AspNetCore.Http;

namespace BarakTracker;

/// <summary>
/// Les images de la vue satellite, gardées sur ce PC. La page les demande au programme (adresses /sat/…), jamais
/// directement à Internet : la première fois, le programme va chercher l'image chez tarkov.dev et la range dans
/// donnees\cartes\sat ; ensuite elle vient du disque. La carte s'affiche plus vite, elle marche sans Internet pour
/// les endroits déjà vus, et le téléphone n'a besoin que du PC.
/// </summary>
public static class ImagesSat
{
    /// <summary>Pour les essais (--sat-source) : les images sont lues dans ce dossier, pas sur Internet.</summary>
    public static string Force;

    /// <summary>Clé locale → adresse d'origine des images (avec {z}/{x}/{y}). Seules ces adresses-là peuvent être demandées.</summary>
    static readonly ConcurrentDictionary<string, string> modeles = new();
    /// <summary>Images qui n'existent pas chez tarkov.dev : on ne les redemande pas avant une heure.</summary>
    static readonly ConcurrentDictionary<string, DateTime> absentes = new();
    /// <summary>Six téléchargements à la fois au plus.</summary>
    static readonly SemaphoreSlim guichet = new(6);
    static readonly Lazy<HttpClient> http = new(() =>
    {
        var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("TarkovSentinel/" + Program.Version);
        return c;
    });
    const int OctetsMaxImage = 4 * 1024 * 1024;
    /// <summary>Au-delà de 4 Go d'images gardées, on n'en range plus de nouvelles (la carte continue de marcher par Internet).</summary>
    const long Plafond = 4L * 1024 * 1024 * 1024;
    static long octetsGardes = -1;

    static string Dossier => Path.Combine(Program.DossierDonnees, "cartes", "sat");

    /// <summary>Donne à une adresse d'images de tarkov.dev son adresse sur ce PC (« sat/clé/{z}/{x}/{y}.png »).
    /// null si on ne sait pas lui faire une clé propre : la page garde alors l'adresse d'origine.</summary>
    public static string Local(string modele)
    {
        const string fin = "/{z}/{x}/{y}.png";
        if (modele == null || !modele.EndsWith(fin, StringComparison.Ordinal)) return null;
        if (!Uri.TryCreate(modele.Substring(0, modele.Length - fin.Length), UriKind.Absolute, out var u)) return null;
        string cle = Regex.Replace((u.Host.StartsWith("maps.", StringComparison.Ordinal) ? "m-" : "") + u.AbsolutePath.Trim('/'), "[^A-Za-z0-9_.-]+", "_").Trim('_', '.');
        if (cle.Length == 0 || cle.Length > 80 || cle.Contains("..")) return null;
        modeles[cle] = modele;
        return "sat/" + cle + fin;
    }

    static bool EstPng(byte[] o) => o != null && o.Length > 24 && o.Length <= OctetsMaxImage && o[0] == 0x89 && o[1] == 0x50 && o[2] == 0x4E && o[3] == 0x47;

    static IResult Donner(HttpContext ctx, byte[] o)
    {
        // Une image de la carte ne change pas : le navigateur peut la garder une semaine.
        ctx.Response.Headers["Cache-Control"] = "public, max-age=604800";
        return Results.Bytes(o, "image/png");
    }

    /// <summary>Répond à la page : l'image vient du disque si on l'a déjà, sinon d'Internet (et elle est rangée pour la prochaine fois).</summary>
    public static async Task<IResult> Servir(string cle, int z, int x, string fichier, HttpContext ctx)
    {
        if (cle == null || !modeles.TryGetValue(cle, out string modele)) return Results.NotFound();
        var m = Regex.Match(fichier ?? "", @"^(\d{1,5})\.png$");
        if (!m.Success || z < 0 || z > 9) return Results.NotFound();
        int y = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), max = (1 << z) * 4;
        if (x < 0 || x >= max || y >= max) return Results.NotFound();
        string chemin = Path.Combine(Dossier, cle, z.ToString(CultureInfo.InvariantCulture), x + "_" + y + ".png");
        try
        {
            if (File.Exists(chemin)) { var deja = await File.ReadAllBytesAsync(chemin); if (EstPng(deja)) return Donner(ctx, deja); }
        }
        catch { /* fichier illisible : on le redemande */ }
        string id = cle + "/" + z + "/" + x + "/" + y;
        if (absentes.TryGetValue(id, out var quand) && (DateTime.Now - quand).TotalMinutes < 60) return Results.NotFound();
        byte[] o;
        await guichet.WaitAsync();
        try
        {
            // Vingt secondes au plus par image : une connexion qui reste muette ne garde plus sa place au guichet pour toujours.
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            o = await Chercher(cle, modele, z, x, y, limite.Token);
        }
        catch (Exception) { return Results.StatusCode(502); }   // pas d'Internet, ou le site ne répond pas : on réessaiera
        finally { guichet.Release(); }
        if (!EstPng(o)) { absentes[id] = DateTime.Now; return Results.NotFound(); }
        Ranger(chemin, o);
        return Donner(ctx, o);
    }

    /// <summary>Va chercher une image. null = elle n'existe pas ; une erreur = pas de réponse (Internet coupé).</summary>
    static async Task<byte[]> Chercher(string cle, string modele, int z, int x, int y, CancellationToken limite)
    {
        if (Force != null)
        {
            string f = Path.Combine(Force, cle, z.ToString(CultureInfo.InvariantCulture), x.ToString(CultureInfo.InvariantCulture), y + ".png");
            if (File.Exists(Path.Combine(Force, "panne.txt"))) throw new IOException("panne simulée");
            return File.Exists(f) ? await File.ReadAllBytesAsync(f) : null;
        }
        string url = modele.Replace("{z}", z.ToString(CultureInfo.InvariantCulture)).Replace("{x}", x.ToString(CultureInfo.InvariantCulture)).Replace("{y}", y.ToString(CultureInfo.InvariantCulture));
        using var rep = await http.Value.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limite);
        if (rep.StatusCode == HttpStatusCode.NotFound || rep.StatusCode == HttpStatusCode.Forbidden || rep.StatusCode == HttpStatusCode.Gone) return null;
        rep.EnsureSuccessStatusCode();
        if (rep.Content.Headers.ContentLength > OctetsMaxImage) return null;
        return await rep.Content.ReadAsByteArrayAsync(limite);
    }

    /// <summary>Range l'image sur le disque : à côté d'abord, puis à sa place, pour ne jamais laisser une image à moitié écrite.</summary>
    static void Ranger(string chemin, byte[] o)
    {
        try
        {
            if (octetsGardes < 0) octetsGardes = Compter().octets;
            if (octetsGardes > Plafond) return;
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            string tmp = chemin + "." + Environment.CurrentManagedThreadId + ".tmp";
            File.WriteAllBytes(tmp, o);
            File.Move(tmp, chemin, true);
            Interlocked.Add(ref octetsGardes, o.Length);
        }
        catch { /* disque plein ou protégé : la carte marche quand même, par Internet */ }
    }

    /// <summary>Combien d'images sont gardées sur ce PC, et leur poids.</summary>
    public static (int n, long octets) Compter()
    {
        try
        {
            if (!Directory.Exists(Dossier)) return (0, 0);
            int n = 0; long o = 0;
            foreach (var f in new DirectoryInfo(Dossier).EnumerateFiles("*.png", SearchOption.AllDirectories)) { n++; o += f.Length; }
            return (n, o);
        }
        catch { return (0, 0); }
    }
}
