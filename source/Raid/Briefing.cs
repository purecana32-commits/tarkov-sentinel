namespace BarakTracker;

/// <summary>Le briefing : ce qu'il faut savoir pendant que le raid charge.</summary>
public class BriefingInfo
{
    public string Carte, Conseille;
    public int Duree, Mines;
    /// <summary>Les quêtes à avancer sur cette carte, dans l'ordre conseillé. n = objectifs à faire ici ; no = le numéro de la quête (0 : pas de numéro).</summary>
    public List<(string nom, int n, int no)> Quetes = new();
    public List<string> Sac = new(), Boss = new(), BossNoms = new();
    /// <summary>Les clés que les objectifs d'ici demandent. statut : 1 = tu l'as, 0 = pas dit, -1 = tu ne l'as pas. ici = elle peut apparaître sur cette carte.</summary>
    public List<(string id, string nom, string quete, int statut, bool ici)> Cles = new();
    /// <summary>Clés qui te manquent pour une quête d'une autre carte, et qui peuvent apparaître sur celle-ci.</summary>
    public List<string> Chercher = new();

    public JsonObject Json()
    {
        var q = new JsonArray();
        foreach (var (nom, n, no) in Quetes) { var jq = new JsonObject { ["nom"] = nom, ["n"] = n }; if (no > 0) jq["no"] = no; q.Add(jq); }
        var s = new JsonArray(); foreach (var x in Sac) s.Add(x);
        var b = new JsonArray(); foreach (var x in Boss) b.Add(x);
        var o = new JsonObject { ["carte"] = Carte, ["duree"] = Duree, ["quetes"] = q, ["sac"] = s, ["boss"] = b, ["mines"] = Mines };
        var jc = new JsonArray(); foreach (var c in Cles) jc.Add(new JsonObject { ["id"] = c.id, ["nom"] = c.nom, ["quete"] = c.quete, ["statut"] = c.statut, ["ici"] = c.ici });
        if (jc.Count > 0) o["cles"] = jc;
        var jch = new JsonArray(); foreach (var x in Chercher) jch.Add(x);
        if (jch.Count > 0) o["chercher"] = jch;
        if (Conseille != null) o["conseille"] = Conseille;
        return o;
    }

    public string Phrase(bool court)
    {
        var sb = new StringBuilder("Raid sur ").Append(Carte).Append('.');
        if (Duree > 0 && Etat.Mode != "SPT") sb.Append(" Tu as ").Append(Duree).Append(" minutes.");
        if (Quetes.Count == 0)
        {
            sb.Append(" Attention : aucune de tes quêtes n'est sur cette carte.");
            if (Conseille != null) sb.Append(" Le raid conseillé était ").Append(Conseille).Append('.');
        }
        else sb.Append(' ').Append(Quetes.Count).Append(Quetes.Count > 1 ? " quêtes ici : " : " quête ici : ").Append(string.Join(", ", Quetes.Take(3).Select(x => x.nom))).Append(Quetes.Count > 3 ? ", et d'autres." : ".");
        // Les clés : c'est ce qui fait rater un raid, donc on le dit même en voix courte.
        foreach (var c in Cles.Where(c => c.statut == 0).Take(2)) sb.Append(" Attention, clé obligatoire pour ").Append(c.quete).Append(" : ").Append(c.nom).Append('.');
        foreach (var c in Cles.Where(c => c.statut < 0).Take(2))
            sb.Append(" Tu n'as pas : ").Append(c.nom).Append(". Je ne t'emmène pas à ").Append(c.quete).Append('.').Append(c.ici ? " Elle peut apparaître sur cette carte : je te montre où." : "");
        if (Chercher.Count > 0) sb.Append(" Une clé qui te manque peut apparaître ici : ").Append(string.Join(", ", Chercher.Take(2))).Append(". Je te montre où.");
        if (court) return sb.ToString();
        if (Sac.Count > 0) sb.Append(" À emporter : ").Append(string.Join(", ", Sac.Take(3))).Append('.');
        if (BossNoms.Count > 0) sb.Append(" Boss possible : ").Append(string.Join(", ", BossNoms.Take(2))).Append('.');
        return sb.ToString();
    }
}

public static class Briefing
{
    /// <summary>À appeler sous le verrou. conseil = le conseil du moment (le numéro de chaque quête, et la carte qui était conseillée).</summary>
    public static BriefingInfo Calculer(string carteId, JsonObject conseil)
    {
        if (carteId == null || !Donnees.Cartes.TryGetValue(carteId, out var carte)) return null;
        var i = new BriefingInfo { Carte = carte.Nom, Duree = carte.Duree };
        void Sac(string t) { if (!string.IsNullOrWhiteSpace(t) && !i.Sac.Contains(t)) i.Sac.Add(t); }
        static string Cle(string nom) => nom.StartsWith("clé", StringComparison.OrdinalIgnoreCase) || nom.StartsWith("carte", StringComparison.OrdinalIgnoreCase) ? nom : "clé " + nom;
        // Le numéro de la quête dans l'ordre conseillé (0 si le conseil ne le dit pas).
        int Numero(string id) { try { return conseil?["priorites"]?[id]?["rang"]?.GetValue<int>() ?? 0; } catch { return 0; } }
        foreach (var kv in Etat.QuetesMode())
        {
            if (kv.Value.S != "active" || !Donnees.Quetes.TryGetValue(kv.Key, out var q)) continue;
            int n = 0;
            foreach (var o in q.Objectifs)
            {
                if (o.Id == null || Etat.EstCoche(o.Id) || Conseil.SansRaid.Contains(o.Type)) continue;
                bool ici = o.Pts.Any(pt => Donnees.MemeCarte(pt.Carte, carteId))
                    || (o.Pts.Count == 0 && o.Cartes.Count > 0 && o.Cartes.Count <= 3 && o.Cartes.Any(c => Donnees.MemeCarte(c, carteId)));
                if (!ici) continue;
                int stc = Etat.StatutCles(o);
                for (int gi = 0; gi < o.ClesIds.Count; gi++)
                {
                    var g = o.ClesIds[gi];
                    int sg = Etat.StatutGroupe(g);
                    string nomC = gi < o.Cles.Count ? o.Cles[gi] : "clé";
                    bool peutIci = g.Any(k => Donnees.Cles.TryGetValue(k, out var ck) && ck.Sol.Any(s => Donnees.MemeCarte(s.Carte, carteId)));
                    if (!i.Cles.Any(x => x.id == g[0] && x.quete == q.Nom)) i.Cles.Add((g[0], nomC, q.Nom, sg, peutIci));
                    if (sg > 0) Sac(Cle(nomC));
                }
                if (stc < 0) continue;   // porte fermée, pas la clé : cet objectif ne compte pas pour ce raid
                n++;
                Sac(o.Apporter);
            }
            if (n == 0) continue;
            i.Quetes.Add((q.Nom, n, Numero(q.Id)));
        }
        // Dans l'ordre conseillé : le plus petit numéro d'abord (les quêtes sans numéro à la fin, sans changer leur ordre).
        i.Quetes = i.Quetes.Select((x, rang) => (x, rang)).OrderBy(y => y.x.no > 0 ? y.x.no : int.MaxValue).ThenBy(y => y.rang).Select(y => y.x).ToList();
        foreach (var k in Guide.ClesManquantes())
            if (!i.Cles.Any(x => x.id == k.Id) && !i.Chercher.Contains(k.Nom) && k.Sol.Any(s => Donnees.MemeCarte(s.Carte, carteId))) i.Chercher.Add(k.Nom);
        foreach (var b in carte.Boss.Where(b => b.Chance >= 20).OrderByDescending(b => b.Chance))
        {
            i.Boss.Add(b.Nom + " (" + b.Chance + " %)");
            i.BossNoms.Add(b.Nom);
        }
        i.Mines = carte.Dangers.Count(d => d.Type == "mines");
        try
        {
            if (i.Quetes.Count == 0 && conseil?["cartes"] is JsonArray ca && ca.Count > 0)
            {
                string nom = ca[0]?["nom"]?.GetValue<string>();
                if (nom != null && nom != carte.Nom) i.Conseille = nom;
            }
        }
        catch { }
        return i;
    }
}
