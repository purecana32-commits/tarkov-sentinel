using static BarakTracker.Js;

namespace BarakTracker;

/// <summary>Ce que la lecture des clés a donné : le modèle pour le programme, et le même contenu pour la page.</summary>
public class ClesLues
{
    public Dictionary<string, CleInfo> Cles = new();
    public JsonObject Json = new();
}

/// <summary>
/// Les clés que les quêtes demandent, et où les trouver. Les endroits viennent des données des cartes ;
/// les phrases, les trocs et « dans les vestes » viennent de cles_fr.json (écrit à la main, modifiable).
/// </summary>
public static class ChargeurCles
{
    public static ClesLues Lire(Sources src, Textes tx, CartesLues cartes, QuetesLues quetes)
    {
        var r = new ClesLues();
        JsonDocument notes = null;
        try { string f = src.Reglable("cles_fr.json"); if (File.Exists(f)) notes = JsonDocument.Parse(Octets(f)); } catch { }
        using (notes)
            foreach (var id in quetes.Cles.OrderBy(k => tx.NomObjet(k), StringComparer.OrdinalIgnoreCase))
            {
                var ci = new CleInfo { Id = id, Nom = tx.NomObjet(id) };
                var jk = new JsonObject { ["nom"] = ci.Nom };
                jk["sol"] = EndroitsAuSol(ci, cartes);
                jk["portes"] = Portes(id, cartes);
                if (notes != null && O(notes.RootElement, id, out var note)) AjouterNotes(note, ci, jk);
                jk["ou"] = ParCarte(ci, cartes, tx);
                var recompense = Liste(quetes.Recompenses.Where(x => x.objet == id).Select(x => x.quete).Distinct());
                if (recompense.Count > 0) jk["recompense"] = recompense;
                r.Json[id] = jk;
                r.Cles[id] = ci;
            }
        return r;
    }

    /// <summary>Les endroits où la clé peut apparaître au sol.</summary>
    static JsonArray EndroitsAuSol(CleInfo ci, CartesLues cartes)
    {
        var j = new JsonArray();
        foreach (var s in cartes.AuSol)
        {
            if (Array.IndexOf(s.Objets, ci.Id) < 0) continue;
            var cp = new ClePoint { Id = "k|" + ci.Id + "|" + Math.Round(s.X) + "|" + Math.Round(s.Z), Carte = s.Carte, X = s.X, Y = s.Y, Z = s.Z, N = s.Objets.Length };
            ci.Sol.Add(cp);
            var jp = new JsonObject { ["id"] = cp.Id, ["c"] = s.Carte }.Place(s.X, s.Y, s.Z);
            jp["n"] = cp.N;
            j.Add(jp);
        }
        return j;
    }

    /// <summary>Les portes que la clé ouvre.</summary>
    static JsonArray Portes(string id, CartesLues cartes)
    {
        var j = new JsonArray();
        foreach (var p in cartes.Portes) if (p.Cle == id) j.Add(new JsonObject { ["c"] = p.Carte }.Place(p.X, p.Y, p.Z));
        return j;
    }

    /// <summary>Ce que j'ai noté à la main pour cette clé : page du wiki, où elle traîne, qui la porte, trocs, phrases par carte.</summary>
    static void AjouterNotes(JsonElement note, CleInfo ci, JsonObject jk)
    {
        if (S(note, "wiki") is string wiki && wiki.StartsWith("https://escapefromtarkov.fandom.com/", StringComparison.Ordinal)) jk["wiki"] = wiki;
        foreach (var champ in new[] { "partout", "sur", "autres" })
        {
            var ja = Liste(Chaines(note, champ));
            if (ja.Count > 0) jk[champ] = ja;
        }
        var trocs = new JsonArray();
        foreach (var tr in A(note, "troc"))
        {
            var contre = Liste(Chaines(tr, "contre"));
            if (S(tr, "marchand") == null || contre.Count == 0) continue;
            var jt = new JsonObject { ["marchand"] = S(tr, "marchand"), ["niveau"] = (int)N(tr, "niveau", 1), ["contre"] = contre };
            if (S(tr, "apres") is string apres) jt["apres"] = apres;
            trocs.Add(jt);
        }
        if (trocs.Count > 0) jk["troc"] = trocs;
        if (O(note, "lieux", out var lieux))
            foreach (var pl in lieux.EnumerateObject())
            {
                var textes = Chaines(lieux, pl.Name).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                if (textes.Count > 0) ci.Textes[pl.Name] = textes;
            }
    }

    /// <summary>Par carte : mes phrases et le nombre d'endroits connus (les variantes d'une carte ne comptent qu'une fois).
    /// D'abord les cartes où la clé a le plus de chances d'être là (peu d'autres objets possibles au même endroit).</summary>
    static JsonArray ParCarte(CleInfo ci, CartesLues cartes, Textes tx)
    {
        string GroupeDe(string carte) => cartes.Cartes.TryGetValue(carte, out var c) ? (c.Groupe ?? c.Id) : carte;
        var ou = new JsonArray();
        var groupes = ci.Sol.Select(s => GroupeDe(s.Carte)).Concat(ci.Textes.Keys).Distinct().ToList();
        foreach (var g in groupes.OrderBy(g => ci.Sol.Where(s => GroupeDe(s.Carte) == g).Select(s => s.N).DefaultIfEmpty(99).Min()))
        {
            var pts = ci.Sol.Where(s => GroupeDe(s.Carte) == g).ToList();
            string idCarte = cartes.Ordre.FirstOrDefault(x => GroupeDe(x) == g);
            string nom = idCarte != null ? cartes.Cartes[idCarte].Nom : cartes.IdParNom.TryGetValue(g, out var idg) ? tx.NomCarte(idg, g) : g;
            var jo = new JsonObject { ["grp"] = g, ["nom"] = nom, ["pts"] = pts.Select(s => Math.Round(s.X) + "|" + Math.Round(s.Z)).Distinct().Count() };
            if (idCarte != null) jo["c"] = idCarte;
            if (pts.Count > 0) jo["min"] = pts.Min(s => s.N);
            if (ci.Textes.TryGetValue(g, out var textes)) jo["textes"] = Liste(textes);
            ou.Add(jo);
        }
        return ou;
    }
}
