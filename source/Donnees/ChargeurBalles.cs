using System.Net;
using System.Net.Http;
using static BarakTracker.Js;

namespace BarakTracker;

/// <summary>
/// Les balles et les offres des marchands (fichiers publics de tarkov.dev).
/// Le gros fichier des objets du jeu (17 Mo) n'est pas gardé : le programme en tire un petit fichier, « balles.json »,
/// avec seulement les balles, qui les vend, à quel prix, contre quoi, et les armes qui les tirent.
/// Les noms français viennent des textes du jeu déjà rangés dans « donnees ».
/// </summary>
public static class ChargeurBalles
{
    public const string Fichier = "balles.json";

    /// <summary>Essais : dossier où lire items.json, traders.json et barters.json, au lieu d'aller sur Internet.</summary>
    public static string Force;

    const string AdresseObjets = "https://json.tarkov.dev/pve/items", AdresseMarchands = "https://json.tarkov.dev/pve/traders", AdresseTrocs = "https://json.tarkov.dev/pve/barters";

    /// <summary>Ce qui se charge dans une arme sans être une balle : fusées éclairantes, grenades de lance-grenades, disques, roquettes.</summary>
    static readonly HashSet<string> CalibresHors = new() { "Caliber26x75", "Caliber40x46", "Caliber40mmRU", "Caliber20x1mm", "Caliber725" };

    // ---------- Télécharger et réduire ----------

    /// <summary>
    /// Va chercher les trois fichiers publics et renvoie le texte du petit fichier « balles.json ».
    /// Rien n'est écrit ici : celui qui appelle vérifie d'abord, puis range.
    /// </summary>
    public static async Task<string> Preparer()
    {
        byte[] objets, marchands, trocs;
        if (Force != null)
        {
            objets = File.ReadAllBytes(Path.Combine(Force, "items.json"));
            marchands = File.ReadAllBytes(Path.Combine(Force, "traders.json"));
            trocs = File.ReadAllBytes(Path.Combine(Force, "barters.json"));
        }
        else
        {
            try
            {
                using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(180) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("TarkovSentinel/" + Program.Version);
                marchands = await http.GetByteArrayAsync(AdresseMarchands);
                trocs = await http.GetByteArrayAsync(AdresseTrocs);
                objets = await http.GetByteArrayAsync(AdresseObjets);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                throw new InvalidOperationException("Impossible de joindre tarkov.dev. Vérifie Internet, puis réessaie.", ex);
            }
        }
        using var dObjets = JsonDocument.Parse(SansMarque(objets));
        using var dMarchands = JsonDocument.Parse(SansMarque(marchands));
        using var dTrocs = JsonDocument.Parse(SansMarque(trocs));
        if (!O(dObjets.RootElement, "data", out var d1) || !O(d1, "items", out var lesObjets) || !O(dMarchands.RootElement, "data", out var lesMarchands))
            throw new InvalidDataException("Les données reçues n'ont pas la forme attendue : rien n'a changé.");
        var j = Extraire(lesObjets, lesMarchands, A(dTrocs.RootElement, "data"), DateTime.Now);
        int balles = j["balles"].AsArray().Count, offres = j["balles"].AsArray().Sum(b => b["offres"].AsArray().Count), armes = j["armes"].AsArray().Count;
        // Un fichier coupé en route ou vidé ne doit pas remplacer de bonnes données.
        if (Force == null ? balles < 100 || offres < 50 || armes < 50 : balles == 0)
            throw new InvalidDataException("Les données reçues sont incomplètes (" + balles + " balles, " + offres + " offres, " + armes + " armes) : rien n'a changé.");
        return j.ToJsonString();
    }

    /// <summary>Le contenu sans la marque d'encodage du début, s'il y en a une.</summary>
    static ReadOnlyMemory<byte> SansMarque(byte[] o) => o.Length >= 3 && o[0] == 0xEF && o[1] == 0xBB && o[2] == 0xBF ? o.AsMemory(3) : o;

    /// <summary>Un nombre sans décimales inutiles (les fichiers en sont plus courts).</summary>
    static double Court(double v, int decimales) => Math.Round(v, decimales);

    static string Quete(JsonElement e)
    {
        if (S(e, "taskUnlock") is string s && s.Length > 0) return s;
        return O(e, "taskUnlock", out var q) ? S(q, "id") : null;
    }

    /// <summary>Des objets du jeu, des marchands et des trocs, ne garde que ce qui concerne les balles.</summary>
    public static JsonObject Extraire(JsonElement objets, JsonElement marchands, List<JsonElement> trocs, DateTime date)
    {
        var balles = new Dictionary<string, JsonObject>();
        var boites = new Dictionary<string, (string balle, double nb)>();   // une boîte de balles = tant de balles de telle sorte
        var utilises = new HashSet<string>();                               // les marchands qui vendent ou troquent des balles
        var lesBalles = new JsonArray(); var lesArmes = new JsonArray(); var lesMarchands = new JsonArray();

        foreach (var p in objets.EnumerateObject())
        {
            var o = p.Value; string id = S(o, "id") ?? p.Name;
            var types = Chaines(o, "types").ToHashSet();
            if (types.Contains("ammoBox"))
            {
                var dedans = A(o, "containsItems");
                if (dedans.Count == 1 && S(dedans[0], "item") != null && N(dedans[0], "count") > 0) boites[id] = (S(dedans[0], "item"), N(dedans[0], "count"));
                continue;
            }
            if (!types.Contains("ammo") || !O(o, "properties", out var pr)) continue;
            string cal = S(pr, "caliber"), type = S(pr, "ammoType");
            if (string.IsNullOrEmpty(cal) || CalibresHors.Contains(cal) || (type != "bullet" && type != "buckshot")) continue;
            var jb = new JsonObject
            {
                ["id"] = id, ["nn"] = S(o, "normalizedName"), ["cal"] = cal, ["type"] = type,
                ["deg"] = (int)N(pr, "damage"), ["pen"] = (int)N(pr, "penetrationPower"), ["arm"] = (int)N(pr, "armorDamage"),
                ["nb"] = Math.Max(1, (int)N(pr, "projectileCount", 1)), ["vit"] = (int)N(pr, "initialSpeed")
            };
            if (B(pr, "tracer")) jb["trac"] = true;
            if (!types.Contains("noFlea")) jb["puces"] = true;
            jb["offres"] = new JsonArray(); jb["trocs"] = new JsonArray();
            balles[id] = jb; lesBalles.Add(jb);
        }

        // Les offres contre de l'argent : sur la balle elle-même, ou sur une boîte (le prix est alors ramené à une balle).
        foreach (var p in objets.EnumerateObject())
        {
            var o = p.Value; string id = S(o, "id") ?? p.Name;
            bool boite = boites.TryGetValue(id, out var b);
            if (!balles.TryGetValue(boite ? b.balle : id, out var jb)) continue;
            double lot = boite ? b.nb : 1;
            foreach (var f in A(o, "buyFromTrader"))
            {
                string m = S(f, "trader");
                if (m == null || N(f, "priceRUB") <= 0) continue;
                var jo = new JsonObject
                {
                    ["m"] = m, ["niv"] = Math.Max(1, (int)N(f, "minTraderLevel", 1)), ["prix"] = Court(N(f, "priceRUB") / lot, 2),
                    ["monnaie"] = S(f, "currency") ?? "RUB", ["prixMonnaie"] = Court(N(f, "price") / lot, 3)
                };
                if (Quete(f) is string q) jo["quete"] = q;
                if (N(f, "buyLimit") > 0) jo["limite"] = (int)(N(f, "buyLimit") * lot);
                jb["offres"].AsArray().Add(jo); utilises.Add(m);
            }
        }

        // Les trocs. Le même troc est parfois écrit deux fois (la boîte, et les balles en vrac) : on n'en garde qu'un.
        var vus = new HashSet<string>();
        foreach (var t in trocs)
        {
            if (!O(t, "offeredItem", out var offert)) continue;
            string quoi = S(offert, "item"), m = S(t, "trader"); double n = N(offert, "count", 1);
            if (quoi == null || m == null) continue;
            if (boites.TryGetValue(quoi, out var b)) { quoi = b.balle; n *= b.nb; }
            if (n <= 0 || !balles.TryGetValue(quoi, out var jb)) continue;
            var contre = new List<(string id, double nb)>();
            foreach (var r in A(t, "requiredItems")) if (S(r, "item") is string ri && N(r, "count", 1) > 0) contre.Add((ri, N(r, "count", 1)));
            if (contre.Count == 0) continue;
            // Des nombres entiers quand c'est possible : « 4 balles contre 5 pièces » plutôt que « 1 balle contre 1,25 pièce ».
            for (int k = 1; k <= 40; k++)
            {
                if (Math.Abs(n * k - Math.Round(n * k)) > 1e-6 || contre.Any(c => Math.Abs(c.nb * k - Math.Round(c.nb * k)) > 1e-6)) continue;
                n = Math.Round(n * k); contre = contre.Select(c => (c.id, Math.Round(c.nb * k))).ToList();
                break;
            }
            int niv = Math.Max(1, (int)N(t, "minTraderLevel", 1));
            string cle = m + "|" + niv + "|" + quoi + "|" + string.Join("+", contre.OrderBy(c => c.id, StringComparer.Ordinal).Select(c => c.id + "x" + Math.Round(c.nb / n, 4).ToString(CultureInfo.InvariantCulture)));
            if (!vus.Add(cle)) continue;
            // Chez Ref, le prix en pièces GP tombe rarement juste (19,62 pièces pour 20 balles) : on ne peut pas donner
            // un morceau de pièce, donc on compte la pièce entière.
            contre = contre.Select(c => (c.id, Math.Ceiling(c.nb - 1e-6))).ToList();
            var jc = new JsonArray();
            foreach (var c in contre) jc.Add(new JsonObject { ["id"] = c.id, ["nb"] = Court(c.nb, 3) });
            var jt = new JsonObject { ["m"] = m, ["niv"] = niv, ["nb"] = Court(n, 3), ["contre"] = jc };
            if (Quete(t) is string q) jt["quete"] = q;
            jb["trocs"].AsArray().Add(jt); utilises.Add(m);
        }

        // Les armes : leur calibre est celui des balles qu'elles acceptent (c'est plus sûr que le calibre écrit sur l'arme).
        foreach (var p in objets.EnumerateObject())
        {
            var o = p.Value;
            if (!Chaines(o, "types").Contains("gun") || !O(o, "properties", out var pr)) continue;
            string cal = Chaines(pr, "allowedAmmo").Select(a => balles.TryGetValue(a, out var jb) ? jb["cal"].GetValue<string>() : null).FirstOrDefault(c => c != null);
            if (cal == null) continue;
            lesArmes.Add(new JsonObject { ["id"] = S(o, "id") ?? p.Name, ["nn"] = S(o, "normalizedName"), ["cal"] = cal });
        }

        foreach (var p in marchands.EnumerateObject())
        {
            var m = p.Value; string id = S(m, "id") ?? p.Name;
            if (!utilises.Contains(id)) continue;
            var niveaux = new JsonArray();
            foreach (var l in A(m, "levels"))
                if (N(l, "level") >= 1) niveaux.Add(new JsonObject { ["n"] = (int)N(l, "level"), ["joueur"] = (int)N(l, "requiredPlayerLevel"), ["rep"] = Court(N(l, "requiredReputation"), 2) });
            lesMarchands.Add(new JsonObject { ["id"] = id, ["cle"] = S(m, "normalizedName") ?? id, ["niveaux"] = niveaux });
        }

        return new JsonObject
        {
            ["date"] = date.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), ["source"] = "json.tarkov.dev/pve",
            ["marchands"] = lesMarchands, ["balles"] = lesBalles, ["armes"] = lesArmes
        };
    }

    // ---------- Lire le petit fichier ----------

    /// <summary>Lit « balles.json ». Pas de fichier, ou fichier abîmé : une liste vide (la page proposera de le télécharger).</summary>
    public static BallesInfo Lire(Sources src, Textes tx)
    {
        // Pendant une mise à jour complète, le fichier neuf attend à part ; sinon c'est celui de « donnees ».
        string f = src.Telecharge(Fichier);
        if (!File.Exists(f)) f = src.Prepare(Fichier);
        if (!File.Exists(f)) return new BallesInfo();
        try { return DepuisTexte(Encoding.UTF8.GetString(Octets(f)), tx); }
        catch (Exception ex) { Journal.Erreur("lecture de balles.json", ex); return new BallesInfo(); }
    }

    /// <summary>Un nom lisible quand les textes français ne connaissent pas encore l'objet : « 762x39mm-t-45m1-gzh » devient « 762x39mm t 45m1 gzh ».</summary>
    static string Secours(string nn, string id) => string.IsNullOrEmpty(nn) ? id : nn.Replace('-', ' ');

    public static BallesInfo DepuisTexte(string texte, Textes tx)
    {
        var r = new BallesInfo();
        using var doc = JsonDocument.Parse(texte);
        var racine = doc.RootElement;
        if (DateTime.TryParse(S(racine, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) r.Date = d;
        foreach (var m in A(racine, "marchands"))
        {
            string id = S(m, "id"); if (id == null) continue;
            string cle = S(m, "cle") ?? id;
            var mi = new MarchandInfo { Id = id, Cle = cle, Nom = tx.NomMarchand(id, char.ToUpperInvariant(cle[0]) + cle.Substring(1)) };
            foreach (var l in A(m, "niveaux")) mi.Niveaux.Add(((int)N(l, "n"), (int)N(l, "joueur"), N(l, "rep")));
            r.Marchands[id] = mi;
        }
        foreach (var b in A(racine, "balles"))
        {
            string id = S(b, "id"), cal = S(b, "cal"); if (id == null || cal == null) continue;
            string nom = tx.NomObjet(id) ?? Secours(S(b, "nn"), id);
            var bi = new BalleInfo
            {
                Id = id, Calibre = cal, Type = S(b, "type") ?? "bullet", Nom = nom, Court = tx.NomCourt(id) ?? nom,
                Degats = (int)N(b, "deg"), Penetration = (int)N(b, "pen"), Usure = (int)N(b, "arm"), Plombs = Math.Max(1, (int)N(b, "nb", 1)), Vitesse = (int)N(b, "vit"),
                Tracante = B(b, "trac"), Puces = B(b, "puces")
            };
            foreach (var o in A(b, "offres"))
            {
                string m = S(o, "m"); if (m == null || !r.Marchands.ContainsKey(m)) continue;
                bi.Offres.Add(new OffreInfo
                {
                    Marchand = m, Niveau = Math.Clamp((int)N(o, "niv", 1), 1, 4), Prix = N(o, "prix"), Monnaie = S(o, "monnaie") ?? "RUB",
                    PrixMonnaie = N(o, "prixMonnaie"), Quete = S(o, "quete"), Limite = (int)N(o, "limite")
                });
            }
            foreach (var t in A(b, "trocs"))
            {
                string m = S(t, "m"); if (m == null || !r.Marchands.ContainsKey(m)) continue;
                var ti = new TrocInfo { Marchand = m, Niveau = Math.Clamp((int)N(t, "niv", 1), 1, 4), Nb = N(t, "nb", 1), Quete = S(t, "quete") };
                foreach (var c in A(t, "contre")) if (S(c, "id") is string ci) ti.Contre.Add((tx.NomObjet(ci) ?? "un objet", N(c, "nb", 1)));
                if (ti.Contre.Count > 0 && ti.Nb > 0) bi.Trocs.Add(ti);
            }
            r.Balles.Add(bi);
        }
        var calibres = r.Balles.Select(b => b.Calibre).ToHashSet();
        foreach (var a in A(racine, "armes"))
        {
            string id = S(a, "id"), cal = S(a, "cal"); if (id == null || cal == null || !calibres.Contains(cal)) continue;
            string nom = tx.NomObjet(id) ?? Secours(S(a, "nn"), id);
            r.Armes.Add(new ArmeInfo { Id = id, Calibre = cal, Nom = nom, Court = tx.NomCourt(id) ?? nom });
        }
        return r;
    }
}
