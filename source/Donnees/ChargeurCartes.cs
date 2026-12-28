using static BarakTracker.Js;

namespace BarakTracker;

/// <summary>Un endroit où des objets précis peuvent apparaître au sol (sert à dire où trouver une clé).</summary>
public record struct ObjetAuSol(string Carte, string[] Objets, double X, double Y, double Z);

/// <summary>Une porte fermée à clé.</summary>
public record struct PorteACle(string Carte, string Cle, double X, double Y, double Z);

/// <summary>Ce que la lecture des cartes a donné : le modèle pour le programme, et le même contenu pour la page.</summary>
public class CartesLues
{
    public Dictionary<string, CarteInfo> Cartes = new();
    /// <summary>Nom de la scène dans les journaux du jeu → identifiant de la carte.</summary>
    public Dictionary<string, string> Scenes = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Durée d'un raid en minutes, par carte.</summary>
    public Dictionary<string, int> Durees = new();
    /// <summary>Nom court de la carte dans les données (« customs ») → identifiant du jeu.</summary>
    public Dictionary<string, string> IdParNom = new();
    /// <summary>Les cartes qui ont un plan, dans l'ordre des données.</summary>
    public List<string> Ordre = new();
    public List<ObjetAuSol> AuSol = new();
    public List<PorteACle> Portes = new();
    public JsonObject Json = new(), SansCarte = new();
}

/// <summary>Lit les cartes : plan, étages, vue satellite, repères, sorties, dangers, boss, butin.</summary>
public static class ChargeurCartes
{
    const string Roubles = "5449016a4bdc2d6f028b456f", Euros = "569668774bdc2da2298b4568", Dollars = "5696686a4bdc2da3298b456a";

    /// <summary>Noms des boss et ennemis spéciaux, par identifiant du jeu.</summary>
    static readonly Dictionary<string, string> NomsBoss = new()
    {
        ["bossBully"] = "Reshala", ["bossKilla"] = "Killa", ["bossKojaniy"] = "Shturman", ["bossGluhar"] = "Glukhar", ["bossSanitar"] = "Sanitar",
        ["bossTagilla"] = "Tagilla", ["bossKnight"] = "Les Goons", ["bossZryachiy"] = "Zryachiy", ["bossBoar"] = "Kaban", ["bossKolontay"] = "Kollontay",
        ["bossPartisan"] = "Partisan", ["sectantPriest"] = "Cultistes", ["exUsecFree"] = "Rogues", ["ExUsec"] = "Rogues", ["bossTagillaAgro"] = "Ombre de Tagilla",
        ["blackDivision"] = "Black Division", ["bossBullyBlackDiv"] = "Black Division", ["pmcBotBlackDiv"] = "Black Division",
        // Les ennemis du Labo et du Brise-glace.
        ["PmcBot"] = "Raiders", ["pmcBot"] = "Raiders", ["bossWedge"] = "The Wedge", ["bossWedgeLab"] = "The Wedge"
    };

    /// <summary>Contenants qui valent le détour (mode farm) : nom, pluriel, famille (pour l'icône) et poids (intérêt).</summary>
    static readonly Dictionary<string, (string nom, string pluriel, string cat, int poids)> Butins = new()
    {
        ["safe"] = ("Coffre-fort", "coffres-forts", "coffre", 10), ["bank-safe"] = ("Coffre de banque", "coffres de banque", "coffre", 12),
        ["shturmans-stash"] = ("Cache de Shturman (clé)", "caches de Shturman", "coffre", 8),
        ["cash-register"] = ("Caisse enregistreuse", "caisses enregistreuses", "caisse", 3), ["bank-cash-register"] = ("Caisse de banque", "caisses de banque", "caisse", 4),
        ["pc-block"] = ("Tour d'ordinateur", "tours d'ordinateur", "pc", 4),
        ["buried-barrel-cache"] = ("Cache enterrée", "caches enterrées", "cache", 5), ["ground-cache"] = ("Cache au sol", "caches au sol", "cache", 5),
        ["technical-supply-crate"] = ("Caisse technique", "caisses techniques", "boite", 3), ["plastic-suitcase"] = ("Valise", "valises", "boite", 3),
        ["weapon-box"] = ("Caisse d'armes", "caisses d'armes", "boite", 2), ["jacket"] = ("Veste", "vestes", "boite", 1),
        ["medcase"] = ("Mallette de soins", "mallettes de soins", "soins", 1), ["medbag"] = ("Sac de soins", "sacs de soins", "soins", 1),
        ["medical-supply-crate"] = ("Caisse de soins", "caisses de soins", "soins", 1)
    };

    /// <summary>Le dessin d'une carte tel que tarkov.dev le décrit (plan, étages, repères), et le lieu auquel il appartient.</summary>
    readonly record struct Dessin(JsonElement Def, string Groupe);

    /// <summary>Le rectangle du jeu que couvre le dessin d'une carte.</summary>
    readonly record struct Cadre(double X1, double Z1, double X2, double Z2)
    {
        public double Xmin => Math.Min(X1, X2); public double Xmax => Math.Max(X1, X2);
        public double Zmin => Math.Min(Z1, Z2); public double Zmax => Math.Max(Z1, Z2);
        /// <summary>Le point est-il dans le dessin, ou à moins de « marge » mètres du bord ?</summary>
        public bool Contient(double x, double z, double marge) => x >= Xmin - marge && x <= Xmax + marge && z >= Zmin - marge && z <= Zmax + marge;
    }

    /// <summary>Ce dont on a besoin pendant toute la lecture.</summary>
    class Contexte
    {
        public Sources Src; public Textes Tx;
        public CartesLues R = new();
        public Dictionary<string, Dessin> Dessins = new();
        public Dictionary<string, (JsonElement el, string id)> ParNom = new();
        /// <summary>Les sortes de contenants (coffre-fort, caisse…) : identifiant → nom court.</summary>
        public Dictionary<string, string> Contenants = new();
    }

    public static CartesLues Lire(Sources src, Textes tx)
    {
        using var dDef = JsonDocument.Parse(Octets(src.Telecharge("cartes_def.json")));
        using var dMaps = JsonDocument.Parse(Octets(src.Telecharge("maps.json")));
        var data = dMaps.RootElement.GetProperty("data");
        var c = new Contexte { Src = src, Tx = tx };
        LireDessins(dDef.RootElement, c);
        foreach (var pm in data.GetProperty("maps").EnumerateObject())
        {
            string k = S(pm.Value, "normalizedName");
            if (k != null) { c.ParNom[k] = (pm.Value, pm.Name); c.R.IdParNom[k] = pm.Name; }
        }
        if (O(data, "lootContainers", out var lcs))
            foreach (var pc in lcs.EnumerateObject()) { string k = S(pc.Value, "normalizedName"); if (k != null) c.Contenants[pc.Name] = k; }
        foreach (var pm in data.GetProperty("maps").EnumerateObject()) LireCarte(pm.Name, pm.Value, c);
        return c.R;
    }

    static void LireDessins(JsonElement racine, Contexte c)
    {
        foreach (var g in racine.EnumerateArray())
        {
            string nn = S(g, "normalizedName");
            foreach (var m in A(g, "maps"))
            {
                if (S(m, "projection") != "interactive") continue;
                c.Dessins[nn] = new Dessin(m, nn);
                foreach (var alt in A(m, "altMaps")) if (alt.ValueKind == JsonValueKind.String) c.Dessins.TryAdd(alt.GetString(), new Dessin(m, nn));
                break;
            }
        }
    }

    /// <summary>Trouve le dessin d'une carte. Une variante d'une carte connue (exemple : ground-zero-tutorial) reprend le dessin de celle-ci.
    /// « source » = la carte dont on montre les sorties et les dangers ; « emprunt » = le nom de cette carte si ce n'est pas la même.</summary>
    static bool TrouverDessin(string nn, JsonElement e, Contexte c, out Dessin dessin, out JsonElement source, out string emprunt)
    {
        source = e; emprunt = null;
        if (c.Dessins.TryGetValue(nn ?? "", out dessin)) return true;
        var parent = c.Dessins.Keys.Where(k => (nn ?? "").StartsWith(k + "-", StringComparison.Ordinal)).OrderByDescending(k => k.Length).FirstOrDefault();
        if (parent == null) return false;
        dessin = c.Dessins[parent];
        // Le tutoriel n'a aucune sortie dans les données : on montre celles de la carte normale.
        if (A(e, "extracts").Count == 0 && c.ParNom.TryGetValue(parent, out var pe))
        {
            source = pe.el;
            emprunt = c.Tx.NomCarte(pe.id, parent);
        }
        return true;
    }

    static void LireCarte(string id, JsonElement e, Contexte c)
    {
        var r = c.R; var tx = c.Tx;
        string nn = S(e, "normalizedName"), scene = S(e, "scenePath");
        string nom = tx.NomCarte(id, nn);
        int duree = (int)N(e, "raidDuration", 40);
        if (!string.IsNullOrEmpty(scene)) r.Scenes[scene] = id;
        r.Durees[id] = duree;
        r.SansCarte[id] = nom;

        // Sans dessin utilisable, la carte reste dans la liste « sans carte » : le programme la reconnaît, mais ne peut rien montrer.
        if (!TrouverDessin(nn, e, c, out var dessin, out var src, out string emprunt)) return;
        var def = dessin.Def;
        string svgPath = S(def, "svgPath");
        string svg = string.IsNullOrEmpty(svgPath) ? null : svgPath.Substring(svgPath.LastIndexOf('/') + 1);
        string fichierSvg = svg == null ? null : c.Src.Plan(svg);
        var vb = fichierSvg == null ? null : PlanCarte.LireViewBox(fichierSvg);
        // Carte sans plan dessiné (Le labo, Le labyrinthe, Brise-glace) : tarkov.dev n'en donne que des images, étage par étage.
        // Ces images servent alors de carte. Une carte qui annonce un plan mais dont le plan manque reste « sans carte ».
        bool sansPlan = svg == null;
        if (vb == null && !sansPlan) return;
        var bornes = sansPlan ? A(def, "bounds") : A(def, "svgBounds"); if (bornes.Count != 2) bornes = A(def, "bounds");
        if (bornes.Count != 2 || bornes.Any(b => b.ValueKind != JsonValueKind.Array || b.GetArrayLength() < 2)) return;
        var cadre = new Cadre(bornes[0][0].GetDouble(), bornes[0][1].GetDouble(), bornes[1][0].GetDouble(), bornes[1][1].GetDouble());
        double rotation = N(def, "coordinateRotation");
        if (sansPlan) vb = PlanCarte.CadreSansPlan(cadre.X1, cadre.Z1, cadre.X2, cadre.Z2, rotation);
        if (vb == null) return;
        var aff = PlanCarte.Affine(cadre.X1, cadre.Z1, cadre.X2, cadre.Z2, rotation, vb);
        var sat = Satellite(def, aff);
        if (sansPlan && sat == null) return;   // ni plan ni images : rien à montrer
        r.SansCarte.Remove(id);

        var info = new CarteInfo { Id = id, Nom = nom, Groupe = dessin.Groupe, Duree = duree };
        var jc = new JsonObject
        {
            ["id"] = id, ["cle"] = nn, ["grp"] = dessin.Groupe, ["nom"] = nom, ["svg"] = svg,
            ["vb"] = Arr(vb), ["aff"] = Arr(aff), ["duree"] = duree,
            ["bornes"] = Arr(cadre.Xmin, cadre.Zmin, cadre.Xmax, cadre.Zmax)
        };
        if (sat != null) jc["sat"] = sat;
        jc["etages"] = Etages(def, sansPlan);
        jc["reperes"] = Reperes(def, info, tx);
        if (emprunt != null) jc["emprunt"] = emprunt;
        jc["sorties"] = Sorties(src, info, cadre, emprunt != null, tx);
        jc["transits"] = Transits(src, tx);
        jc["serrures"] = Serrures(src, tx);
        jc["dangers"] = ZonesDangereuses(src, info);
        jc["boss"] = Boss(src, info);
        jc["scavs"] = ZonesDeScavs(src);
        Butin(src, info, jc, c.Contenants);
        NoterObjetsEtPortes(id, e, r);

        r.Json[id] = jc;
        r.Cartes[id] = info;
        r.Ordre.Add(id);
    }

    /// <summary>Adresse des images satellite : seulement celles de tarkov.dev, au format attendu.</summary>
    static string Tuiles(string u) =>
        u != null && (u.StartsWith("https://assets.tarkov.dev/", StringComparison.Ordinal) || u.StartsWith("https://maps.tarkov.dev/", StringComparison.Ordinal))
        && u.EndsWith("/{z}/{x}/{y}.png", StringComparison.Ordinal) && !u.Contains('"') && !u.Contains('<') ? u : null;

    /// <summary>Vue satellite : les images de tarkov.dev, découpées en petits carrés (« tuiles »).
    /// On calcule où tombe chaque carré dans le même repère que le plan. Rien si la carte n'a pas de vue satellite.</summary>
    static JsonObject Satellite(JsonElement def, double[] aff)
    {
        var tr = A(def, "transform"); var bt = A(def, "bounds");
        string tuiles = Tuiles(S(def, "tilePath"));
        if (tuiles == null || tr.Count != 4 || bt.Count != 2 || !(tr[0].GetDouble() > 0) || !(tr[2].GetDouble() > 0)) return null;
        double ech = Math.Sqrt(aff[0] * aff[0] + aff[1] * aff[1]);
        double t0 = tr[0].GetDouble(), t1 = tr[1].GetDouble(), t2 = tr[2].GetDouble(), t3 = tr[3].GetDouble();
        return new JsonObject
        {
            // La page demande les images au programme, qui les garde sur ce PC (voir ImagesSat).
            ["u"] = ImagesSat.Local(tuiles) ?? tuiles, ["t"] = (int)N(def, "tileSize", 256),
            ["zmin"] = (int)N(def, "minZoom", 1), ["zmax"] = (int)N(def, "maxZoom", 6),
            ["kx"] = ech / t0, ["ky"] = ech / t2, ["ox"] = aff[2] - ech * t1 / t0, ["oy"] = aff[5] - ech * t3 / t2,
            ["b"] = Arr(bt[0][0].GetDouble(), bt[0][1].GetDouble(), bt[1][0].GetDouble(), bt[1][1].GetDouble())
        };
    }

    static string NomEtage(string n) => (n ?? "").Trim() switch
    {
        "2nd Floor" => "1er étage",
        "3rd Floor" => "2e étage",
        "4th Floor" => "3e étage",
        "5th Floor" => "4e étage",
        "Underground" => "Sous-sol",
        "Tunnels" => "Tunnels",
        "Garage" => "Garage",
        "Bunkers" => "Bunkers",
        "Second Level" => "Niveau 2",
        "Technical" => "Niveau technique",
        // Les ponts du Brise-glace, du plus bas (-3) au plus haut (9).
        "Engine Room (-3)" => "Machines (-3)",
        "Fuel Pumps (-2)" => "Pompes à carburant (-2)",
        "Storage/Security (-1)" => "Stockage, sécurité (-1)",
        "Infirmary (0)" => "Infirmerie (0)",
        "Helipad (1)" => "Héliport (1)",
        "Gym/Canteen (2)" => "Sport, cantine (2)",
        "Archives (3)" => "Archives (3)",
        "Conference Room (4)" => "Salle de réunion (4)",
        "Cabins (5)" => "Cabines (5)",
        "Officers' Deck (6)" => "Pont des officiers (6)",
        "Stairs (blocked) (7)" => "Escalier bloqué (7)",
        "Bridge (8)" => "Passerelle (8)",
        "Bridge Roof (9)" => "Toit de la passerelle (9)",
        _ => n
    };

    /// <summary>Les étages : le rez-de-chaussée, puis chaque étage avec les zones (et les hauteurs) où il s'applique.
    /// Sur une carte sans plan dessiné, un étage est une série d'images ; son rang (« r ») vient de sa hauteur.</summary>
    static JsonArray Etages(JsonElement def, bool sansPlan)
    {
        var etages = new JsonArray();
        var couches = A(def, "layers");
        string nomBase = "RDC";
        if (sansPlan)
        {
            string lb = (S(def, "layerLabel") ?? "").Trim();
            nomBase = lb.Length > 0 ? NomEtage(lb) : couches.Any(l => S(l, "name") == "Second Level") ? "Niveau 1" : "RDC";
        }
        etages.Add(new JsonObject { ["nom"] = nomBase, ["g"] = S(def, "svgLayer") ?? "" });
        // Le point le plus bas de chaque étage (null = inconnu), pour les ranger du plus bas au plus haut.
        var hb = A(def, "heightRange");
        var bas = new List<double?> { hb.Count == 2 && hb[0].ValueKind == JsonValueKind.Number ? hb[0].GetDouble() : null };
        foreach (var l in couches)
        {
            string g = S(l, "svgLayer"), te = Tuiles(S(l, "tilePath"));
            // Un étage se montre par son dessin dans le plan ; sur une carte sans plan, par ses images.
            if (sansPlan ? te == null : string.IsNullOrEmpty(g)) continue;
            var je = new JsonObject { ["nom"] = NomEtage(S(l, "name")), ["g"] = g ?? "" };
            if (te != null) je["t"] = ImagesSat.Local(te) ?? te;
            var zones = new JsonArray(); double? plusBas = null;
            foreach (var ex in A(l, "extents"))
            {
                var h = A(ex, "height"); if (h.Count != 2) continue;
                var bs = new JsonArray();
                foreach (var bb in A(ex, "bounds"))
                {
                    if (bb.ValueKind != JsonValueKind.Array || bb.GetArrayLength() < 2) continue;
                    bs.Add(Arr(bb[0][0].GetDouble(), bb[0][1].GetDouble(), bb[1][0].GetDouble(), bb[1][1].GetDouble()));
                }
                zones.Add(new JsonObject { ["h"] = Arr(h[0].GetDouble(), h[1].GetDouble()), ["b"] = bs });
                plusBas = Math.Min(plusBas ?? double.MaxValue, h[0].GetDouble());
            }
            je["z"] = zones;
            etages.Add(je);
            bas.Add(plusBas);
        }
        // Rang : 0 pour l'étage de départ, 1, 2… au-dessus, -1, -2… en dessous. Seulement si toutes les hauteurs sont connues.
        if (sansPlan && etages.Count > 1 && bas.All(b => b != null))
            for (int i = 0; i < etages.Count; i++) etages[i]["r"] = bas.Count(b => b < bas[i]) - bas.Count(b => b < bas[0]);
        return etages;
    }

    /// <summary>Les noms de lieux écrits sur la carte (« Dortoirs », « Station-service »…).</summary>
    static JsonArray Reperes(JsonElement def, CarteInfo info, Textes tx)
    {
        var reperes = new JsonArray();
        foreach (var l in A(def, "labels"))
        {
            var pos = A(l, "position"); string t = tx.Lieu(S(l, "text"));
            if (pos.Count < 2 || string.IsNullOrWhiteSpace(t)) continue;
            double lx = pos[0].GetDouble(), lz = pos[1].GetDouble();
            var jr = new JsonObject { ["t"] = t, ["x"] = R(lx), ["z"] = R(lz) };
            if (l.TryGetProperty("top", out var tp) && tp.ValueKind == JsonValueKind.Number) jr["y"] = R((N(l, "top") + N(l, "bottom")) / 2);
            reperes.Add(jr);
            info.Reperes.Add(new RepereInfo { Nom = t, X = lx, Z = lz });
        }
        return reperes;
    }

    /// <summary>La condition d'une sortie, en clair, et si elle est « spéciale » (pas ouverte à tous, ou à payer).</summary>
    static (string texte, bool speciale) ConditionDeSortie(JsonElement x, string nomDonnees, string nom, string groupe, Textes tx)
    {
        string c = null; bool spec = false;
        if (tx.Sorties.TryGetValue(groupe + "|" + nomDonnees, out var cc) || tx.Sorties.TryGetValue(nomDonnees, out cc)) { c = cc.texte; spec = cc.speciale; }
        if (c == null)
        {
            if (Regex.IsMatch(nom, "fus[ée]e", RegexOptions.IgnoreCase) || Regex.IsMatch(nomDonnees, "flare", RegexOptions.IgnoreCase)) { c = "Il faut tirer une fusée verte"; spec = true; }
            else if (Regex.IsMatch(nom, "co-?op", RegexOptions.IgnoreCase)) { c = "Coop avec un scav joueur : pas possible seul"; spec = true; }
            else if (Regex.IsMatch(nomDonnees, "secret", RegexOptions.IgnoreCase)) { c = "Sortie secrète"; spec = true; }
        }
        if (O(x, "transferItem", out var ti))
        {
            string it = S(ti, "item"); int nb = (int)N(ti, "count", 1);
            // Une sortie se paie en roubles, ou en euros (l'hélicoptère du Brise-glace) ; sinon c'est un objet à avoir sur soi.
            string monnaie = it == Roubles ? " ₽" : it == Euros ? " €" : it == Dollars ? " $" : null;
            string prix = monnaie != null ? nb.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ") + monnaie : (nb > 1 ? nb + "× " : "") + (tx.NomObjet(it) ?? "un objet spécial");
            c = (c == null ? "" : c + " · ") + (monnaie != null ? "Prix : " : "Il faut : ") + prix; spec = true;
        }
        return (c ?? "Regarde si elle est dans ta liste (touche O deux fois)", spec);
    }

    static JsonArray Sorties(JsonElement src, CarteInfo info, Cadre cadre, bool empruntees, Textes tx)
    {
        var sorties = new JsonArray();
        foreach (var x in A(src, "extracts"))
        {
            if (!O(x, "position", out var p)) continue;
            // Sortie très loin en dehors du dessin (erreur dans les données) : on ne la montre pas.
            if (!cadre.Contient(N(p, "x"), N(p, "z"), 150)) continue;
            string sid = S(x, "id"), nomDonnees = S(x, "name") ?? "", fac = S(x, "faction") ?? "";
            string sn = tx.NomSortie(nomDonnees);
            var (c, spec) = ConditionDeSortie(x, nomDonnees, sn, info.Groupe, tx);
            // Sorties empruntées à la carte normale : aucune n'est sûre dans le tutoriel.
            if (empruntees && !spec) c = "Pas sûr dans le tutoriel : regarde ta liste (touche O deux fois)";
            bool simple = !spec && c.StartsWith("Simple", StringComparison.Ordinal);
            var js = new JsonObject { ["id"] = sid, ["nom"] = sn, ["f"] = fac }.Place(p);
            js["c"] = c;
            if (spec) js["s"] = true;
            else if (simple) js["simple"] = true;
            var cs = Contour(x); if (cs != null) js["o"] = cs;
            sorties.Add(js);
            info.Sorties.Add(new SortieInfo { Id = sid, Nom = sn, NomDonnees = nomDonnees, Faction = fac, X = N(p, "x"), Y = N(p, "y"), Z = N(p, "z"), Spec = spec, Simple = simple });
        }
        return sorties;
    }

    /// <summary>Passages vers une autre carte.</summary>
    static JsonArray Transits(JsonElement src, Textes tx)
    {
        var transits = new JsonArray();
        foreach (var x in A(src, "transits"))
        {
            if (!O(x, "position", out var p)) continue;
            string d = S(x, "description") ?? "";
            transits.Add(new JsonObject { ["nom"] = tx.Cartes.TryGetValue(d, out var tf) ? tf : "Transit" }.Place(p));
        }
        return transits;
    }

    /// <summary>Portes fermées à clé, avec le nom de la clé.</summary>
    static JsonArray Serrures(JsonElement src, Textes tx)
    {
        var serrures = new JsonArray();
        foreach (var x in A(src, "locks"))
        {
            if (!O(x, "position", out var p)) continue;
            string k = S(x, "key"); string kn = tx.NomObjet(k);
            if (kn == null) continue;
            var jl = new JsonObject { ["cle"] = k, ["nom"] = kn }.Place(p);
            if (B(x, "needsPower")) jl["courant"] = true;
            serrures.Add(jl);
        }
        return serrures;
    }

    /// <summary>Dangers : zones minées, tireurs d'élite possibles.</summary>
    static JsonArray ZonesDangereuses(JsonElement src, CarteInfo info)
    {
        var dangers = new JsonArray();
        foreach (var x in A(src, "hazards"))
        {
            if (!O(x, "position", out var p)) continue;
            string ht = S(x, "hazardType") ?? "";
            var di = new DangerInfo
            {
                Type = ht == "minefield" ? "mines" : ht == "sniper" ? "sniper" : "danger",
                X = N(p, "x"), Z = N(p, "z"), Haut = N(x, "top"), Bas = N(x, "bottom"), Contour = ContourExact(x)
            };
            // Un « danger » sans précision (les pièges du Labyrinthe) : on ne garde que les vrais pièges, qui sont petits.
            // Une zone qui couvre toute la carte (le dessous du sol) ne se montre pas : on ne verrait plus rien dessous,
            // et l'alerte parlerait sans arrêt.
            if (di.Type == "danger" && di.Contour != null
                && di.Contour.Max(q => q[0]) - di.Contour.Min(q => q[0]) > 25 && di.Contour.Max(q => q[1]) - di.Contour.Min(q => q[1]) > 25) continue;
            var jd = new JsonObject { ["t"] = di.Type }.Place(p);
            var cs = Contour(x); if (cs != null) jd["o"] = cs;
            dangers.Add(jd);
            info.Dangers.Add(di);
        }
        return dangers;
    }

    /// <summary>Boss : où ils peuvent être, et avec quelle chance (chiffres des données PvE).</summary>
    static JsonArray Boss(JsonElement src, CarteInfo info)
    {
        var parBoss = new Dictionary<string, (double chance, List<(double x, double y, double z)> pts)>();
        foreach (var bo in A(src, "bosses"))
        {
            if (!NomsBoss.TryGetValue(S(bo, "mob") ?? "", out var nb)) continue;
            double ch = N(bo, "spawnChance");
            if (ch <= 0) continue;
            if (!parBoss.TryGetValue(nb, out var g)) g = (0, new List<(double, double, double)>());
            foreach (var sl in A(bo, "spawnLocations"))
            {
                var ps = A(sl, "positions");
                if (ps.Count == 0) continue;
                // Un seul point par endroit : le milieu de ses positions (et pas deux fois le même coin).
                double mx = ps.Average(q => N(q, "x")), my = ps.Average(q => N(q, "y")), mz = ps.Average(q => N(q, "z"));
                if (!g.pts.Any(q => Math.Abs(q.x - mx) < 15 && Math.Abs(q.z - mz) < 15)) g.pts.Add((mx, my, mz));
            }
            parBoss[nb] = (Math.Max(g.chance, ch), g.pts);
        }
        var boss = new JsonArray();
        foreach (var kv in parBoss.OrderByDescending(kv => kv.Value.chance))
        {
            int pc = (int)Math.Round(Math.Min(1, kv.Value.chance) * 100);
            var jp = new JsonArray();
            foreach (var q in kv.Value.pts.Take(8)) jp.Add(new JsonObject().Place(q.x, q.y, q.z));
            boss.Add(new JsonObject { ["nom"] = kv.Key, ["p"] = pc, ["pts"] = jp });
            info.Boss.Add(new BossInfo { Nom = kv.Key, Chance = pc });
        }
        return boss;
    }

    /// <summary>Zones où les scavs apparaissent (utile pour les quêtes « tue des scavs ») : le milieu de chaque zone.</summary>
    static JsonArray ZonesDeScavs(JsonElement src)
    {
        var zs = new Dictionary<string, (double x, double y, double z, int n)>();
        foreach (var sp in A(src, "spawns"))
        {
            if (!O(sp, "position", out var p) || !A(sp, "sides").Any(q => Str(q) == "scav") || !A(sp, "categories").Any(q => Str(q) == "bot")) continue;
            string zn = S(sp, "zoneName") ?? "";
            if (zn.Length == 0) continue;
            zs.TryGetValue(zn, out var g);
            zs[zn] = (g.x + N(p, "x"), g.y + N(p, "y"), g.z + N(p, "z"), g.n + 1);
        }
        var scavs = new JsonArray();
        foreach (var g in zs.Values.Where(g => g.n >= 2).OrderByDescending(g => g.n))
        {
            var js = new JsonObject().Place(g.x / g.n, g.y / g.n, g.z / g.n);
            js["n"] = g.n;
            scavs.Add(js);
        }
        return scavs;
    }

    /// <summary>Butin (mode farm) : les contenants de valeur, regroupés quand ils sont tout proches.</summary>
    static void Butin(JsonElement src, CarteInfo info, JsonObject jc, Dictionary<string, string> contenants)
    {
        var groupes = new List<(double x, double y, double z, Dictionary<string, int> quoi)>();
        foreach (var lc in A(src, "lootContainers"))
        {
            if (!O(lc, "position", out var p) || !contenants.TryGetValue(S(lc, "lootContainer") ?? "", out var type) || !Butins.ContainsKey(type)) continue;
            double px = N(p, "x"), py = N(p, "y"), pz = N(p, "z");
            int gi = groupes.FindIndex(g => Math.Abs(g.y - py) < 3.5 && (g.x - px) * (g.x - px) + (g.z - pz) * (g.z - pz) < 13 * 13);
            if (gi < 0) { groupes.Add((px, py, pz, new Dictionary<string, int> { [type] = 1 })); continue; }
            var gr = groupes[gi]; gr.quoi[type] = gr.quoi.TryGetValue(type, out var n0) ? n0 + 1 : 1;
        }
        var butin = new JsonArray(); var comptes = new Dictionary<string, int>(); int richesse = 0;
        foreach (var g in groupes)
        {
            var tri = g.quoi.OrderByDescending(kv => Butins[kv.Key].poids).ThenByDescending(kv => kv.Value).ToList();
            int score = g.quoi.Sum(kv => Butins[kv.Key].poids * kv.Value);
            string nomB = string.Join(", ", tri.Take(2).Select(kv => kv.Value > 1 ? kv.Value + " " + Butins[kv.Key].pluriel : Butins[kv.Key].nom)) + (tri.Count > 2 ? "…" : "");
            string cat = Butins[tri[0].Key].cat;
            var bi = new ButinInfo { Id = "b|" + Math.Round(g.x) + "|" + Math.Round(g.z) + "|" + Math.Round(g.y), Nom = nomB, Cat = cat, X = g.x, Y = g.y, Z = g.z, Score = score };
            info.Butin.Add(bi);
            butin.Add(new JsonObject { ["id"] = bi.Id, ["n"] = nomB, ["k"] = cat, ["s"] = score }.Place(g.x, g.y, g.z));
            foreach (var kv in g.quoi)
            {
                comptes[kv.Key] = comptes.TryGetValue(kv.Key, out var c0) ? c0 + kv.Value : kv.Value;
                if (Butins[kv.Key].cat != "soins") richesse += Butins[kv.Key].poids * kv.Value;
            }
        }
        jc["butin"] = butin;
        jc["richesse"] = richesse;
        jc["butinResume"] = string.Join(", ", comptes.Where(kv => Butins[kv.Key].poids >= 3).OrderByDescending(kv => Butins[kv.Key].poids)
            .Select(kv => kv.Value + " " + (kv.Value > 1 ? Butins[kv.Key].pluriel : Butins[kv.Key].nom.ToLowerInvariant())));
    }

    /// <summary>Pour les clés : les endroits où un objet précis peut apparaître (16 objets possibles au plus : au-delà c'est du butin au hasard), et les portes.</summary>
    static void NoterObjetsEtPortes(string id, JsonElement e, CartesLues r)
    {
        foreach (var sol in A(e, "lootLoose"))
        {
            var objets = A(sol, "items");
            if (objets.Count == 0 || objets.Count > 16 || !O(sol, "position", out var p)) continue;
            r.AuSol.Add(new ObjetAuSol(id, Chaines(sol, "items").ToArray(), N(p, "x"), N(p, "y"), N(p, "z")));
        }
        foreach (var porte in A(e, "locks"))
            if (S(porte, "key") is string cle && O(porte, "position", out var p)) r.Portes.Add(new PorteACle(id, cle, N(p, "x"), N(p, "y"), N(p, "z")));
    }
}

/// <summary>Le passage des coordonnées du jeu à celles du plan dessiné.</summary>
static class PlanCarte
{
    /// <summary>La taille du dessin (viewBox du fichier SVG), ou null si on ne la trouve pas.</summary>
    public static double[] LireViewBox(string fichier)
    {
        string debut;
        using (var sr = new StreamReader(fichier, Encoding.UTF8))
        {
            var buf = new char[30000];
            int n = sr.Read(buf, 0, buf.Length);
            debut = new string(buf, 0, n);
        }
        var m = Regex.Match(debut, "viewBox=\"\\s*(-?[\\d.]+)[\\s,]+(-?[\\d.]+)[\\s,]+(-?[\\d.]+)[\\s,]+(-?[\\d.]+)\\s*\"");
        if (!m.Success) return null;
        return Enumerable.Range(1, 4).Select(i => double.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
    }

    /// <summary>Le cadre d'une carte sans plan dessiné : le rectangle du jeu qu'elle couvre, tourné comme la carte.
    /// Une unité = un mètre, comme sur les plans dessinés. null si le rectangle est vide.</summary>
    public static double[] CadreSansPlan(double x1, double z1, double x2, double z2, double rotDeg)
    {
        double rad = rotDeg * Math.PI / 180.0;
        double c = Math.Round(Math.Cos(rad), 9), s = Math.Round(Math.Sin(rad), 9);
        double xmin = Math.Min(x1, x2), xmax = Math.Max(x1, x2), zmin = Math.Min(z1, z2), zmax = Math.Max(z1, z2);
        double larg = Math.Abs((xmin * c - zmax * s) - (xmax * c - zmin * s)), haut = Math.Abs((xmin * s + zmax * c) - (xmax * s + zmin * c));
        return larg > 1 && haut > 1 ? new[] { 0, 0, larg, haut } : null;
    }

    /// <summary>Passage coordonnées du jeu (x, z) vers coordonnées de l'image SVG, comme le fait la carte de tarkov.dev.</summary>
    public static double[] Affine(double x1, double z1, double x2, double z2, double rotDeg, double[] vb)
    {
        double rad = rotDeg * Math.PI / 180.0;
        double c = Math.Round(Math.Cos(rad), 9), s = Math.Round(Math.Sin(rad), 9);
        double xmin = Math.Min(x1, x2), xmax = Math.Max(x1, x2), zmin = Math.Min(z1, z2), zmax = Math.Max(z1, z2);
        // écran : sx = x*c - z*s ; sy = -(x*s + z*c)
        double nwx = xmin * c - zmax * s, nwy = -(xmin * s + zmax * c);
        double sex = xmax * c - zmin * s, sey = -(xmax * s + zmin * c);
        double gauche = Math.Min(nwx, sex), haut = Math.Min(nwy, sey);
        double larg = Math.Abs(nwx - sex), hautr = Math.Abs(nwy - sey);
        double k = Math.Min(larg / vb[2], hautr / vb[3]);
        double offX = (larg - vb[2] * k) / 2, offY = (hautr - vb[3] * k) / 2;
        return new[]
        {
            c / k, -s / k, (-gauche - offX) / k + vb[0],
            -s / k, -c / k, (-haut - offY) / k + vb[1]
        };
    }
}
