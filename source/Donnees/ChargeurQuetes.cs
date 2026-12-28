using static BarakTracker.Js;

namespace BarakTracker;

/// <summary>Ce que la lecture des quêtes a donné : le modèle pour le programme, et le même contenu pour la page.</summary>
public class QuetesLues
{
    public Dictionary<string, QueteInfo> Quetes = new();
    public Dictionary<string, ObjInfo> Objectifs = new();
    /// <summary>Les clés que des objectifs demandent (identifiants du jeu), dans l'ordre où on les a rencontrées.</summary>
    public HashSet<string> Cles = new();
    /// <summary>Les objets donnés en récompense : l'objet, et le nom de la quête qui le donne.</summary>
    public List<(string objet, string quete)> Recompenses = new();
    public JsonObject Json = new();
}

/// <summary>Lit les quêtes : objectifs, endroits, clés demandées, ce qu'il faut emporter, et la chaîne des quêtes.</summary>
public static class ChargeurQuetes
{
    public static QuetesLues Lire(Sources src, Textes tx)
    {
        var r = new QuetesLues();

        // Page de quêtes déjà faite : textes français des objectifs, ordre conseillé, vidéos.
        var page = new Dictionary<string, (JsonElement fiche, int rang)>();
        string fp = src.Prepare("page_quetes.json");
        using var dPage = File.Exists(fp) ? JsonDocument.Parse(Octets(fp)) : null;
        if (dPage != null)
        {
            int k = 0;
            foreach (var e in dPage.RootElement.EnumerateArray()) { var id = S(e, "i"); if (id != null) page[id] = (e, k++); }
        }

        using var dTasks = JsonDocument.Parse(Octets(src.Telecharge("tasks.json")));
        foreach (var pt in dTasks.RootElement.GetProperty("data").GetProperty("tasks").EnumerateObject())
        {
            page.TryGetValue(pt.Name, out var p);
            LireQuete(pt.Name, pt.Value, p.fiche, p.rang, tx, r);
        }
        RelierLesSuites(r);
        return r;
    }

    static void LireQuete(string id, JsonElement t, JsonElement fiche, int rang, Textes tx, QuetesLues r)
    {
        bool aFiche = fiche.ValueKind == JsonValueKind.Object;
        string nom = tx.NomQuete(id);
        string marchand = tx.Marchands.TryGetValue((S(t, "trader") ?? "") + " Nickname", out var mn) ? mn : "";
        var qi = new QueteInfo
        {
            Id = id, Nom = nom, Wiki = S(t, "wikiLink"), Marchand = marchand,
            Niveau = (int)N(t, "minPlayerLevel"), Kappa = B(t, "kappaRequired"), Faction = S(t, "factionName") ?? "Any",
            Xp = (int)Math.Clamp(N(t, "experience"), 0, 10_000_000)
        };
        var cartes = new List<string>();
        void AjouterCarte(string c) { if (!string.IsNullOrEmpty(c) && !cartes.Contains(c)) cartes.Add(c); }
        AjouterCarte(S(t, "map"));

        var textes = aFiche ? A(fiche, "o") : new List<JsonElement>();
        var objs = A(t, "objectives");
        var jobjs = new JsonArray();
        for (int i = 0; i < objs.Count; i++)
        {
            // Le texte de la page de quêtes ne vaut que si elle a autant d'objectifs que le jeu.
            string texteFiche = textes.Count == objs.Count && textes[i].ValueKind == JsonValueKind.Array && textes[i].GetArrayLength() > 0
                && textes[i][0].ValueKind == JsonValueKind.String ? textes[i][0].GetString() : null;
            jobjs.Add(LireObjectif(objs[i], texteFiche, qi, AjouterCarte, tx, r));
        }

        var jq = new JsonObject
        {
            ["id"] = id, ["nom"] = nom, ["en"] = tx.QuetesEn.TryGetValue(id + " name", out var en) ? en : nom, ["marchand"] = marchand,
            ["niveau"] = qi.Niveau, ["wiki"] = qi.Wiki, ["objectifs"] = jobjs
        };
        jq["cartes"] = Liste(cartes);
        var cles = ClesUtiles(t, tx);
        if (cles.Count > 0) jq["cles"] = cles;
        if (qi.Kappa) jq["kappa"] = true;
        LirePrerequis(t, qi);
        if (aFiche)
        {
            qi.Ordre = rang;
            jq["ordre"] = rang;
            var v = A(fiche, "v");
            if (v.Count >= 5 && Regex.IsMatch(Str(v[0]), "^[A-Za-z0-9_-]{6,20}$"))
                jq["video"] = new JsonObject { ["id"] = Str(v[0]), ["langue"] = Str(v[1]), ["chaine"] = Str(v[2]), ["date"] = Str(v[3]), ["duree"] = Str(v[4]) };
        }
        if (O(t, "finishRewards", out var recFin))
        {
            foreach (var ri in A(recFin, "items")) if (S(ri, "item") is string objet) r.Recompenses.Add((objet, nom));
            LireCeQuElleOuvre(recFin, qi, tx);
        }
        // Un choix : cette quête échoue si on en finit une autre.
        foreach (var fc in A(t, "failConditions"))
            if (S(fc, "type") == "taskStatus" && S(fc, "task") is string autre && autre != id && Chaines(fc, "status").Contains("complete") && !qi.Echec.Contains(autre)) qi.Echec.Add(autre);
        if (qi.Xp > 0) jq["xp"] = qi.Xp;
        if (qi.Ouvre.Count > 0) jq["ouvre"] = Liste(qi.Ouvre);
        if (qi.Offres > 0) { jq["offres"] = qi.Offres; jq["achats"] = Liste(qi.Achats); }
        r.Json[id] = jq;
        r.Quetes[id] = qi;
    }

    static readonly System.Text.RegularExpressions.Regex DitTrouveEnRaid = new(@"trouv\w* en raid|found in raid",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static JsonObject LireObjectif(JsonElement o, string texteFiche, QueteInfo qi, Action<string> ajouterCarte, Textes tx, QuetesLues r)
    {
        string oid = S(o, "id"), type = S(o, "type") ?? "";
        string texte = tx.Objectif(oid, texteFiche) ?? type;
        int nb = (int)N(o, "count", 0);
        // « Trouvé en raid » : le drapeau des données, ou le texte du jeu quand il le dit lui-même (pour quelques quêtes le drapeau manque).
        bool fir = B(o, "foundInRaid") || ((type == "giveItem" || type == "findItem") && DitTrouveEnRaid.IsMatch(texte));
        var oi = new ObjInfo { Id = oid, Type = type, Texte = texte, Nb = nb, Opt = B(o, "optional"), Sortie = !string.IsNullOrEmpty(S(o, "exitName")), Fir = fir };
        qi.Objectifs.Add(oi);
        if (oid != null) r.Objectifs[oid] = oi;

        var jo = new JsonObject { ["id"] = oid, ["t"] = texte, ["type"] = type };
        if (nb > 1) jo["n"] = nb;
        if (oi.Opt) jo["opt"] = true;
        if (fir) jo["fir"] = true;

        foreach (var carte in Chaines(o, "maps")) { oi.Cartes.Add(carte); ajouterCarte(carte); }
        if (oi.Cartes.Count > 0) jo["cartes"] = Liste(oi.Cartes);

        var pts = Endroits(o, oi, ajouterCarte);
        if (pts.Count > 0) jo["pts"] = pts;
        ClesDemandees(o, oi, jo, tx, r);
        AEmporter(o, type, nb, jo, tx);
        if (jo["apporter"] != null) oi.Apporter = jo["apporter"].GetValue<string>();
        return jo;
    }

    /// <summary>Les endroits d'un objectif : ses zones, puis les endroits possibles d'un objet à trouver (sans doublon).</summary>
    static JsonArray Endroits(JsonElement o, ObjInfo oi, Action<string> ajouterCarte)
    {
        var pts = new JsonArray(); var vus = new HashSet<string>();
        foreach (var z in A(o, "zones"))
        {
            if (!O(z, "position", out var p)) continue;
            string mc = S(z, "map");
            if (!vus.Add(mc + "|" + R(N(p, "x")) + "|" + R(N(p, "z")))) continue;
            var jz = new JsonObject { ["c"] = mc }.Place(p);
            var cz = Contour(z); if (cz != null) jz["o"] = cz;
            pts.Add(jz);
            ajouterCarte(mc);
            oi.Pts.Add(new PtInfo { Carte = mc, X = N(p, "x"), Y = N(p, "y"), Z = N(p, "z"), Haut = N(z, "top"), Bas = N(z, "bottom"), Contour = ContourExact(z) });
        }
        foreach (var pl in A(o, "possibleLocations"))
        {
            string mc = S(pl, "map"); var liste = A(pl, "positions");
            foreach (var p in liste)
            {
                if (!vus.Add(mc + "|" + R(N(p, "x")) + "|" + R(N(p, "z")))) continue;
                var jp = new JsonObject { ["c"] = mc }.Place(p);
                if (liste.Count > 1) jp["i"] = true;
                pts.Add(jp);
                oi.Pts.Add(new PtInfo { Carte = mc, X = N(p, "x"), Y = N(p, "y"), Z = N(p, "z") });
            }
            ajouterCarte(mc);
        }
        return pts;
    }

    /// <summary>Les clés qu'il faut pour l'objectif. Chaque groupe = « une de celles-ci » ; on garde les noms et les identifiants, dans le même ordre.</summary>
    static void ClesDemandees(JsonElement o, ObjInfo oi, JsonObject jo, Textes tx, QuetesLues r)
    {
        var noms = new JsonArray(); var ids = new JsonArray();
        foreach (var grp in A(o, "requiredKeys"))
        {
            if (grp.ValueKind != JsonValueKind.Array) continue;
            var groupe = grp.EnumerateArray().Where(k => k.ValueKind == JsonValueKind.String).Select(k => k.GetString()).Where(k => tx.NomObjet(k) != null).Distinct().ToArray();
            if (groupe.Length == 0) continue;
            string nom = string.Join(" ou ", groupe.Select(tx.NomObjet).Distinct());
            oi.Cles.Add(nom); noms.Add(nom);
            oi.ClesIds.Add(groupe); ids.Add(Liste(groupe));
            foreach (var k in groupe) r.Cles.Add(k);
        }
        if (noms.Count > 0) { jo["cles"] = noms; jo["clesId"] = ids; }
    }

    /// <summary>Ce qu'il faut emporter (à poser) ou garder (trouvé en raid).</summary>
    static void AEmporter(JsonElement o, string type, int nb, JsonObject jo, Textes tx)
    {
        var ids = Chaines(o, "items").ToList();
        if (type == "mark" && S(o, "markerItem") != null) jo["apporter"] = tx.NomObjet(S(o, "markerItem")) ?? "Balise";
        else if (type == "plantItem" && ids.Count > 0) jo["apporter"] = (nb > 1 ? nb + "× " : "") + (tx.NomObjet(ids[0]) ?? "objet");
        else if ((type == "findItem" || type == "giveItem") && ids.Count > 0)
            jo["objet"] = (nb > 1 ? nb + "× " : "") + (tx.NomObjet(ids[0]) ?? "objet") + (ids.Count > 1 ? " (ou équivalent)" : "");
    }

    /// <summary>Clés utiles pour la quête, avec la carte où elles servent (pour la page).</summary>
    static JsonArray ClesUtiles(JsonElement t, Textes tx)
    {
        var cles = new JsonArray();
        foreach (var nk in A(t, "neededKeys"))
        {
            var noms = Chaines(nk, "keys").Select(tx.NomObjet).Where(n => n != null).Distinct().ToList();
            if (noms.Count > 0) cles.Add(new JsonObject { ["nom"] = string.Join(" ou ", noms), ["carte"] = S(nk, "map") });
        }
        return cles;
    }

    /// <summary>Ce que la quête ouvre une fois rendue : un marchand, des achats chez les marchands (on garde le nom des trois premiers).</summary>
    static void LireCeQuElleOuvre(JsonElement recFin, QueteInfo qi, Textes tx)
    {
        foreach (var m in Chaines(recFin, "traderUnlock"))
        {
            string n = tx.NomMarchand(m, null);
            if (n != null && !qi.Ouvre.Contains(n)) qi.Ouvre.Add(n);
        }
        foreach (var of in A(recFin, "offerUnlock"))
        {
            qi.Offres++;
            string n = tx.NomCourt(S(of, "item")) ?? tx.NomObjet(S(of, "item"));
            if (n != null && qi.Achats.Count < 3 && !qi.Achats.Contains(n)) qi.Achats.Add(n);
        }
    }

    /// <summary>Chaîne des quêtes : ce qu'il faut avoir fini (ou pris) avant, et le niveau du marchand demandé.</summary>
    static void LirePrerequis(JsonElement t, QueteInfo qi)
    {
        foreach (var rq in A(t, "taskRequirements"))
        {
            string rid = S(rq, "task") ?? (O(rq, "task", out var rt) ? S(rt, "id") : null);
            if (rid != null) qi.Prerequis.Add((rid, Chaines(rq, "status").ToArray()));
        }
        foreach (var rq in A(t, "traderRequirements"))
            if (S(rq, "requirementType") == "level") qi.NiveauMarchand = Math.Max(qi.NiveauMarchand, (int)N(rq, "value"));
    }

    /// <summary>Ce que chaque quête débloque une fois finie.</summary>
    static void RelierLesSuites(QuetesLues r)
    {
        foreach (var q in r.Quetes.Values)
            foreach (var (avantId, statuts) in q.Prerequis)
                if (statuts.Contains("complete") && r.Quetes.TryGetValue(avantId, out var avant) && !avant.Suite.Contains(q.Id)) avant.Suite.Add(q.Id);
        foreach (var q in r.Quetes.Values)
            if (q.Suite.Count > 0 && r.Json[q.Id] is JsonObject jq) jq["suite"] = Liste(q.Suite);
    }
}
