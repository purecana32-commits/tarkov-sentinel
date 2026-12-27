namespace BarakTracker;

/// <summary>
/// Le conseiller de balles : pour chaque calibre, la meilleure balle que tes marchands vendent maintenant, et la suivante à viser.
/// Ce ne sont que des calculs sur des données publiques (balles, offres des marchands) et sur ce que tu as dit
/// (le niveau de tes marchands, ton arme) ou que le programme sait déjà (tes quêtes finies).
/// Il ne voit ni ton argent ni ta réserve, il n'achète rien, et rien ici ne touche au jeu.
/// </summary>
public static class ConseilBalles
{
    /// <summary>« Introduction » (Le Mécano) : c'est la quête qui ouvre Jaeger.</summary>
    public const string QueteJaeger = "5d2495a886f77425cd51e403";

    static readonly Dictionary<string, string> Calibres = new()
    {
        ["Caliber1143x23ACP"] = ".45 ACP", ["Caliber127x33"] = ".50 AE", ["Caliber127x55"] = "12,7 x 55 mm", ["Caliber127x99"] = ".50 BMG",
        ["Caliber12g"] = "Calibre 12", ["Caliber20g"] = "Calibre 20", ["Caliber23x75"] = "23 x 75 mm", ["Caliber366TKM"] = ".366 TKM",
        ["Caliber46x30"] = "4,6 x 30 mm", ["Caliber545x39"] = "5,45 x 39 mm", ["Caliber556x45NATO"] = "5,56 x 45 mm", ["Caliber57x28"] = "5,7 x 28 mm",
        ["Caliber58x42"] = "5,8 x 42 mm", ["Caliber68x51"] = "6,8 x 51 mm", ["Caliber762x25TT"] = "7,62 x 25 mm TT", ["Caliber762x35"] = ".300 Blackout",
        ["Caliber762x39"] = "7,62 x 39 mm", ["Caliber762x51"] = "7,62 x 51 mm", ["Caliber762x54R"] = "7,62 x 54 mm R", ["Caliber784x49"] = ".308 ME",
        ["Caliber86x70"] = ".338 Lapua Magnum", ["Caliber93x64"] = "9,3 x 64 mm", ["Caliber9x18PM"] = "9 x 18 mm PM", ["Caliber9x19PARA"] = "9 x 19 mm",
        ["Caliber9x21"] = "9 x 21 mm", ["Caliber9x33R"] = ".357 Magnum", ["Caliber9x39"] = "9 x 39 mm"
    };

    /// <summary>L'ordre des marchands à l'écran (les autres viennent après).</summary>
    static readonly string[] Ordre = { "prapor", "skier", "peacekeeper", "mechanic", "jaeger", "ref" };

    public static string NomCalibre(string cal) => Calibres.TryGetValue(cal ?? "", out var n) ? n : (cal ?? "?").Replace("Caliber", "");

    /// <summary>Repère simple et connu des joueurs : une balle perce bien un gilet quand sa pénétration vaut au moins
    /// dix fois la classe du gilet (30 pour une classe 3). De 0 (ne perce aucun gilet) à 6.</summary>
    public static int Classe(int penetration) => Math.Clamp(penetration / 10, 0, 6);

    /// <summary>Il ne manque presque rien pour la classe du dessus : elle passe parfois.</summary>
    public static bool Presque(int penetration) => penetration < 60 && penetration % 10 >= 5;

    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    static string Nombre(double n) => n == Math.Round(n) ? ((long)n).ToString(CultureInfo.InvariantCulture) : n.ToString("0.##", Fr);
    static string NomQuete(string id) => Donnees.Quetes.TryGetValue(id ?? "", out var q) ? q.Nom + (q.Marchand.Length > 0 ? " » (" + q.Marchand + ")" : " »") : "… »";
    static bool PeutFermer(MarchandInfo m) => m.Cle == "jaeger";
    static int Force(BalleInfo b) => b.Degats * b.Plombs;

    /// <summary>Ce que tous les calculs regardent : les données, tes quêtes finies, et le niveau de chaque marchand
    /// (Dits = ceux dont tu as donné le niveau toi-même).</summary>
    class Vue
    {
        public BallesInfo B; public HashSet<string> Finies;
        public Dictionary<string, int> Niveaux = new(); public HashSet<string> Dits = new();
    }

    /// <summary>Le niveau de tes marchands dans le mode affiché : celui que tu as dit, sinon 1
    /// (Jaeger : fermé tant que la quête « Introduction » n'est pas finie). À appeler sous le verrou.</summary>
    static Vue Regarder(HashSet<string> finies = null)
    {
        var v = new Vue { B = Donnees.Balles, Finies = finies ?? Conseil.Finies(Etat.QuetesMode()) };
        Dictionary<string, int> dits = null;
        Program.Cfg.Marchands?.TryGetValue(Etat.Mode, out dits);
        foreach (var m in v.B.Marchands.Values)
        {
            if (dits != null && dits.TryGetValue(m.Cle, out int n)) { v.Niveaux[m.Id] = Math.Clamp(n, PeutFermer(m) ? 0 : 1, m.NiveauMax); v.Dits.Add(m.Id); }
            else v.Niveaux[m.Id] = PeutFermer(m) && !v.Finies.Contains(QueteJaeger) ? 0 : 1;
        }
        return v;
    }

    /// <summary>Peux-tu prendre cette offre maintenant ? Sinon, « manque » dit ce qu'il te faut, et « ecart » si c'est loin.</summary>
    static (bool ok, string manque, int ecart) Acces(Vue v, string marchand, int niveau, string quete)
    {
        var m = v.B.Marchands[marchand]; int n = v.Niveaux[marchand];
        var manques = new List<string>(); int ecart = 0;
        if (n == 0)
        {
            manques.Add(m.Nom + (niveau > 1 ? " niveau " + niveau : "") + " (pas encore ouvert" + (m.Cle == "jaeger" ? " : quête « " + NomQuete(QueteJaeger) : "") + ")");
            ecart += 10 + 2 * niveau;
        }
        else if (n < niveau) { manques.Add(m.Nom + " niveau " + niveau); ecart += 2 * (niveau - n); }
        if (quete != null && !v.Finies.Contains(quete)) { manques.Add("la quête « " + NomQuete(quete)); ecart += 1; }
        return (manques.Count == 0, string.Join(" et ", manques), ecart);
    }

    record Choix(BalleInfo Balle, OffreInfo Offre);

    /// <summary>La meilleure balle d'un calibre que tu peux acheter maintenant contre de l'argent :
    /// celle qui perce le plus (à égalité, celle qui fait le plus mal), chez le marchand le moins cher.</summary>
    static Choix Meilleure(Vue v, string calibre)
    {
        Choix m = null;
        foreach (var b in v.B.Balles)
        {
            if (b.Calibre != calibre) continue;
            var o = b.Offres.Where(x => Acces(v, x.Marchand, x.Niveau, x.Quete).ok).OrderBy(x => x.Prix).FirstOrDefault();
            if (o == null) continue;
            if (m == null || b.Penetration > m.Balle.Penetration || (b.Penetration == m.Balle.Penetration && Force(b) > Force(m.Balle))) m = new Choix(b, o);
        }
        return m;
    }

    /// <summary>La prochaine balle à viser : elle perce plus que la meilleure du moment, et c'est celle qui demande
    /// le moins de chemin (niveau du marchand, quête à finir).</summary>
    static (BalleInfo balle, string comment) Ensuite(Vue v, string calibre, Choix meilleure)
    {
        BalleInfo r = null; string comment = null; int ecart = int.MaxValue;
        foreach (var b in v.B.Balles)
        {
            if (b.Calibre != calibre || (meilleure != null && b.Penetration <= meilleure.Balle.Penetration)) continue;
            foreach (var o in b.Offres)
            {
                var a = Acces(v, o.Marchand, o.Niveau, o.Quete);
                if (a.ok) continue;
                if (a.ecart < ecart || (a.ecart == ecart && b.Penetration > r.Penetration)) { r = b; comment = a.manque; ecart = a.ecart; }
            }
        }
        return (r, comment);
    }

    static JsonObject JsonOffre(Vue v, OffreInfo o)
    {
        var a = Acces(v, o.Marchand, o.Niveau, o.Quete);
        var j = new JsonObject { ["marchand"] = v.B.Marchands[o.Marchand].Nom, ["niv"] = o.Niveau, ["prix"] = o.Prix, ["monnaie"] = o.Monnaie, ["prixMonnaie"] = o.PrixMonnaie, ["ok"] = a.ok };
        if (o.Limite > 0) j["limite"] = o.Limite;
        if (o.Quete != null) j["quete"] = true;
        if (!a.ok) j["manque"] = a.manque;
        return j;
    }

    static JsonObject JsonTroc(Vue v, TrocInfo t)
    {
        var a = Acces(v, t.Marchand, t.Niveau, t.Quete);
        var contre = new JsonArray();
        foreach (var c in t.Contre) contre.Add(Nombre(c.Nb) + " × " + c.Nom);
        var j = new JsonObject { ["marchand"] = v.B.Marchands[t.Marchand].Nom, ["niv"] = t.Niveau, ["nb"] = Nombre(t.Nb), ["contre"] = contre, ["ok"] = a.ok };
        if (!a.ok) j["manque"] = a.manque;
        return j;
    }

    static JsonObject JsonBalle(Vue v, BalleInfo b)
    {
        var offres = new JsonArray(); var trocs = new JsonArray(); bool achat = false, troc = false;
        foreach (var o in b.Offres.OrderByDescending(x => Acces(v, x.Marchand, x.Niveau, x.Quete).ok).ThenBy(x => x.Prix))
        {
            var jo = JsonOffre(v, o); offres.Add(jo);
            achat |= jo["ok"].GetValue<bool>();
        }
        foreach (var t in b.Trocs.OrderByDescending(x => Acces(v, x.Marchand, x.Niveau, x.Quete).ok).ThenBy(x => x.Niveau))
        {
            var jt = JsonTroc(v, t); trocs.Add(jt);
            troc |= jt["ok"].GetValue<bool>();
        }
        var j = new JsonObject
        {
            ["id"] = b.Id, ["nom"] = b.Nom, ["court"] = b.Court, ["type"] = b.Type, ["deg"] = b.Degats, ["nb"] = b.Plombs,
            ["pen"] = b.Penetration, ["arm"] = b.Usure, ["vit"] = b.Vitesse, ["classe"] = Classe(b.Penetration),
            // achat = un marchand te la vend maintenant ; troc = seulement en échange d'objets ; plusTard = pas encore ; non = aucun marchand
            ["etat"] = achat ? "achat" : troc ? "troc" : offres.Count + trocs.Count > 0 ? "plusTard" : "non",
            ["offres"] = offres, ["trocs"] = trocs
        };
        if (Presque(b.Penetration)) j["presque"] = true;
        if (b.Tracante) j["trac"] = true;
        return j;
    }

    static JsonObject JsonArme(ArmeInfo a) => new() { ["id"] = a.Id, ["nom"] = a.Nom, ["court"] = a.Court, ["cal"] = a.Calibre };

    static JsonArray JsonMarchands(Vue v)
    {
        var l = new JsonArray();
        foreach (var m in v.B.Marchands.Values.OrderBy(m => { int i = Array.IndexOf(Ordre, m.Cle); return i < 0 ? 99 : i; }).ThenBy(m => m.Nom))
        {
            int n = v.Niveaux[m.Id];
            var j = new JsonObject { ["id"] = m.Id, ["nom"] = m.Nom, ["niveau"] = n, ["max"] = m.NiveauMax, ["dit"] = v.Dits.Contains(m.Id) };
            if (PeutFermer(m)) j["peutFermer"] = true;
            if (n == 0) j["note"] = "Il s'ouvre quand tu finis la quête « " + NomQuete(QueteJaeger) + ".";
            else
            {
                var suivant = m.Niveaux.FirstOrDefault(x => x.Niveau == n + 1);
                if (suivant.Niveau == n + 1)
                    j["note"] = "Pour son niveau " + (n + 1) + " : être niveau " + suivant.Joueur + (suivant.Reputation > 0 ? ", avec " + Nombre(suivant.Reputation) + " de réputation chez lui." : ".");
            }
            l.Add(j);
        }
        return l;
    }

    /// <summary>Tout ce qu'il faut à la fenêtre « Quelles balles acheter ? ». À appeler sous le verrou.</summary>
    public static JsonObject Json()
    {
        var b = Donnees.Balles;
        var o = new JsonObject { ["pret"] = b.Pret, ["mode"] = Etat.Mode };
        if (!b.Pret) return o;
        var v = Regarder();
        o["date"] = b.Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
        o["age"] = b.Date == null ? 0 : Math.Max(0, (int)(DateTime.Today - b.Date.Value.Date).TotalDays);
        // puces = au moins une balle s'achète au marché aux puces (sinon : marchands, trocs et butin seulement)
        o["puces"] = b.Balles.Any(x => x.Puces);
        o["marchands"] = JsonMarchands(v);
        o["marchandsDits"] = v.Dits.Count > 0;
        string monArme = null;
        Program.Cfg.Armes?.TryGetValue(Etat.Mode, out monArme);
        var arme = monArme == null ? null : b.Armes.FirstOrDefault(a => a.Id == monArme);
        if (arme != null) o["monArme"] = JsonArme(arme);

        var calibres = new List<(JsonObject j, int pen, string nom)>();
        foreach (var g in b.Balles.GroupBy(x => x.Calibre))
        {
            var meilleure = Meilleure(v, g.Key); var ensuite = Ensuite(v, g.Key, meilleure);
            var jc = new JsonObject { ["id"] = g.Key, ["nom"] = NomCalibre(g.Key) };
            var armes = new JsonArray();
            foreach (var a in b.Armes.Where(a => a.Calibre == g.Key).OrderBy(a => a.Court, StringComparer.OrdinalIgnoreCase)) armes.Add(JsonArme(a));
            jc["armes"] = armes;
            if (meilleure != null) jc["meilleure"] = meilleure.Balle.Id;
            if (ensuite.balle != null) jc["ensuite"] = new JsonObject { ["id"] = ensuite.balle.Id, ["comment"] = ensuite.comment };
            var balles = new JsonArray();
            foreach (var x in g.OrderByDescending(x => x.Penetration).ThenByDescending(Force)) balles.Add(JsonBalle(v, x));
            jc["balles"] = balles;
            calibres.Add((jc, meilleure?.Balle.Penetration ?? -1, NomCalibre(g.Key)));
        }
        // D'abord les calibres où tu peux acheter quelque chose, celui qui perce le plus en tête.
        var jcs = new JsonArray();
        foreach (var c in calibres.OrderByDescending(c => c.pen).ThenBy(c => c.nom, StringComparer.OrdinalIgnoreCase)) jcs.Add(c.j);
        o["calibres"] = jcs;
        return o;
    }

    /// <summary>Une ligne pour « Mon conseil » : la balle à acheter pour ton arme. À appeler sous le verrou.</summary>
    public static JsonObject Resume(HashSet<string> finies)
    {
        var b = Donnees.Balles;
        var o = new JsonObject { ["pret"] = b.Pret };
        string monArme = null;
        if (!b.Pret || Program.Cfg.Armes?.TryGetValue(Etat.Mode, out monArme) != true) return o;
        var arme = b.Armes.FirstOrDefault(a => a.Id == monArme);
        if (arme == null) return o;
        var v = Regarder(finies);
        var meilleure = Meilleure(v, arme.Calibre);
        o["arme"] = arme.Court; o["calibre"] = NomCalibre(arme.Calibre);
        if (meilleure == null) return o;
        o["balle"] = meilleure.Balle.Court; o["pen"] = meilleure.Balle.Penetration; o["classe"] = Classe(meilleure.Balle.Penetration);
        o["offre"] = JsonOffre(v, meilleure.Offre);
        return o;
    }

    // ---------- Ce que tu dis au programme ----------

    /// <summary>Tu donnes le niveau d'un marchand (0 = pas encore ouvert, pour Jaeger seulement). Renvoie false si la demande n'a pas de sens.</summary>
    public static bool ReglerMarchand(string id, int niveau, string qui)
    {
        lock (Etat.Verrou)
        {
            if (id == null || !Donnees.Balles.Marchands.TryGetValue(id, out var m)) return false;
            niveau = Math.Clamp(niveau, PeutFermer(m) ? 0 : 1, m.NiveauMax);
            var cfg = Program.Cfg; cfg.Marchands ??= new();
            if (!cfg.Marchands.TryGetValue(Etat.Mode, out var d) || d == null) cfg.Marchands[Etat.Mode] = d = new();
            d[m.Cle] = niveau;
            Journal.Ecrire(qui + " : marchand " + m.Nom + " (" + Etat.NomMode(Etat.Mode) + ") : " + (niveau == 0 ? "pas encore ouvert" : "niveau " + niveau));
        }
        Program.Cfg.Sauver();
        return true;
    }

    /// <summary>Tu dis quelle est ton arme (null = plus d'arme choisie). Renvoie false si l'arme n'est pas connue.</summary>
    public static bool ChoisirArme(string id, string qui)
    {
        lock (Etat.Verrou)
        {
            var cfg = Program.Cfg; cfg.Armes ??= new();
            if (string.IsNullOrEmpty(id)) { cfg.Armes.Remove(Etat.Mode); Journal.Ecrire(qui + " : plus d'arme choisie pour les balles (" + Etat.NomMode(Etat.Mode) + ")"); }
            else
            {
                var arme = Donnees.Balles.Armes.FirstOrDefault(a => a.Id == id);
                if (arme == null) return false;
                cfg.Armes[Etat.Mode] = id;
                Journal.Ecrire(qui + " : mon arme (" + Etat.NomMode(Etat.Mode) + ") : " + arme.Court + ", " + NomCalibre(arme.Calibre));
            }
        }
        Program.Cfg.Sauver();
        return true;
    }
}
