namespace BarakTracker;

/// <summary>Le conseiller : quelle quête faire en premier, quelle carte lancer, ce que chaque quête débloque.
/// Ce ne sont que des calculs sur ce que le programme sait déjà (quêtes prises et finies, cases cochées). Rien ici ne touche au jeu.</summary>
public static class Conseil
{
    /// <summary>Objectifs qui se font chez le marchand ou dans la planque : pas besoin de raid.</summary>
    internal static readonly HashSet<string> SansRaid = new() { "giveItem", "giveQuestItem", "traderLevel", "sellItem", "buildWeapon", "taskStatus", "skill", "playerLevel", "traderStanding", "experience", "globalVariable", "dialogue" };

    /// <summary>Objectifs « remets tel objet au marchand » : quand il ne reste que ça, la quête se finit sans raid.</summary>
    static readonly HashSet<string> Remise = new() { "giveItem", "giveQuestItem", "sellItem", "buildWeapon" };

    class Prio { public double Score; public List<string> Raisons = new(); public bool Rendre, Planque; public int Faits, Total; }

    static bool Officielle(QueteInfo q) => q.Ordre != int.MaxValue && q.Faction == "Any";

    /// <summary>Quêtes finies : celles que le programme a vues finir, plus celles qu'on peut en déduire
    /// (si tu as une quête, celles qu'il fallait finir avant sont finies). À appeler sous le verrou.</summary>
    public static HashSet<string> Finies(Dictionary<string, QStat> d)
    {
        var f = new HashSet<string>(); var pile = new Stack<string>(); var vus = new HashSet<string>();
        foreach (var kv in d)
        {
            if (kv.Value.S == "finie") f.Add(kv.Key);
            if (kv.Value.S == "finie" || kv.Value.S == "active") pile.Push(kv.Key);
        }
        while (pile.Count > 0)
        {
            string id = pile.Pop();
            if (!vus.Add(id) || !Donnees.Quetes.TryGetValue(id, out var q)) continue;
            foreach (var (rid, statuts) in q.Prerequis)
            {
                if (statuts.Length == 0 || statuts.Any(s => s != "complete")) continue;
                if (d.TryGetValue(rid, out var st) && (st.S == "active" || st.S == "echouee")) continue;   // ce que le programme a vu passe avant
                f.Add(rid); pile.Push(rid);
            }
        }
        return f;
    }

    static double Part(ObjInfo o)
    {
        if (o.Id == null) return 0;
        if (Etat.EstCoche(o.Id)) return 1;
        if (o.Nb <= 1) return 0;
        int n = 0;
        if (Etat.Mode == "SPT" && Etat.CompteursAuto.TryGetValue(o.Id, out var a)) n = a;
        else if (Etat.CompteursDuMode().TryGetValue(o.Id, out var m)) n = m;
        return Math.Min(1.0, n / (double)o.Nb);
    }

    static List<ObjInfo> Obligatoires(QueteInfo q)
    {
        var l = q.Objectifs.Where(o => !o.Opt).ToList();
        return l.Count > 0 ? l : q.Objectifs;
    }

    /// <summary>Les cartes (une par lieu : l'Usine de jour et de nuit comptent pour une) où cet objectif se fait.</summary>
    static HashSet<string> Lieux(ObjInfo o)
    {
        var l = new HashSet<string>();
        foreach (var pt in o.Pts) if (pt.Carte != null && Donnees.Cartes.TryGetValue(pt.Carte, out var c)) l.Add(c.Groupe ?? c.Id);
        foreach (var id in o.Cartes) if (Donnees.Cartes.TryGetValue(id, out var c)) l.Add(c.Groupe ?? c.Id);
        return l;
    }

    static string Noms(IEnumerable<string> noms, int max)
    {
        var l = noms.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
        return string.Join(", ", l.Take(max)) + (l.Count > max ? "…" : "");
    }

    static Prio Priorite(QueteInfo q, HashSet<string> finies, Dictionary<string, QStat> d)
    {
        var p = new Prio();
        var liste = Obligatoires(q);
        p.Total = liste.Count; p.Faits = liste.Count(o => o.Id != null && Etat.EstCoche(o.Id));
        double avance = liste.Count == 0 ? 0 : liste.Sum(Part) / liste.Count;
        p.Rendre = Etat.Mode == "SPT" ? Etat.ARendre.Contains(q.Id) : liste.Count > 0 && p.Faits == liste.Count;
        var restants = liste.Where(o => o.Id == null || !Etat.EstCoche(o.Id)).ToList();
        p.Planque = !p.Rendre && restants.Count > 0 && restants.All(o => Remise.Contains(o.Type));

        // Ce qu'elle débloque : les quêtes suivantes pas encore prises.
        var suite = q.Suite.Where(id => Donnees.Quetes.TryGetValue(id, out var s) && Officielle(s) && !finies.Contains(id) && !(d.TryGetValue(id, out var st) && st.S == "active")).ToList();
        int loin = 0; var vus = new HashSet<string>(suite); var file = new Queue<string>(suite);
        while (file.Count > 0 && loin < 30)
        {
            if (!Donnees.Quetes.TryGetValue(file.Dequeue(), out var s)) continue;
            foreach (var id in s.Suite) if (vus.Add(id)) { loin++; file.Enqueue(id); }
        }
        p.Score = 40 * Math.Min(suite.Count, 3) + 4 * Math.Min(loin, 15) + (q.Kappa ? 12 : 0) + 25 * avance;
        if (p.Rendre) p.Raisons.Add("tout est fait : il reste à la rendre" + (q.Marchand.Length > 0 ? " à " + q.Marchand : ""));
        else if (p.Planque) p.Raisons.Add("se finit sans raid : il reste à remettre les objets" + (q.Marchand.Length > 0 ? " à " + q.Marchand : ""));
        if (suite.Count > 0) p.Raisons.Add("débloque " + suite.Count + " quête" + (suite.Count > 1 ? "s" : "") + " : " + Noms(suite.Select(id => Donnees.Quetes[id].Nom), 2));
        if (q.Kappa) p.Raisons.Add("compte pour le Kappa");
        if (!p.Rendre && avance >= 0.5) p.Raisons.Add("déjà bien avancée");
        return p;
    }

    /// <summary>Niveau du joueur : celui du réglage, sinon au moins celui que demandent ses quêtes connues.</summary>
    static int Niveau(Dictionary<string, QStat> d, HashSet<string> finies)
    {
        if (Program.Cfg.NiveauDuMode() > 0) return Program.Cfg.NiveauDuMode();
        int n = 1;
        foreach (var id in finies.Concat(d.Where(kv => kv.Value.S == "active").Select(kv => kv.Key)))
            if (Donnees.Quetes.TryGetValue(id, out var q) && q.Niveau > n && q.Niveau < 80) n = q.Niveau;
        return n;
    }

    /// <summary>Ce que tous les morceaux du conseil regardent : tes quêtes du mode affiché, et ce qu'on en a déduit.</summary>
    record Vue(Dictionary<string, QStat> Statuts, HashSet<string> Finies, List<QueteInfo> Actives, Dictionary<string, Prio> Prios);

    static JsonArray Tableau(IEnumerable<string> textes) { var a = new JsonArray(); foreach (var x in textes) a.Add(x); return a; }

    /// <summary>La carte à montrer pour un lieu (l'Usine de jour et de nuit sont le même lieu).</summary>
    static CarteInfo CarteDuLieu(string lieu) => Donnees.Cartes.Values.FirstOrDefault(c => (c.Groupe ?? c.Id) == lieu);

    /// <summary>Le conseil du moment, pour l'écran. À appeler sous le verrou.</summary>
    public static JsonObject Json()
    {
        var d = Etat.QuetesMode();
        var finies = Finies(d);
        var actives = d.Where(kv => kv.Value.S == "active" && Donnees.Quetes.ContainsKey(kv.Key)).Select(kv => Donnees.Quetes[kv.Key]).ToList();
        var v = new Vue(d, finies, actives, actives.ToDictionary(q => q.Id, q => Priorite(q, finies, d)));
        var o = new JsonObject();
        AjouterCartes(o, v);
        o["cles"] = ClesDemandees(v);
        AjouterOrdre(o, v);
        AjouterAPrendre(o, v);
        o["relire"] = ListeARelire(v);
        // balles = la balle à acheter pour ton arme (une ligne ; le détail est dans « Quelles balles acheter ? »).
        try { o["balles"] = ConseilBalles.Resume(finies); }
        catch (Exception ex) { Journal.Erreur("conseil de balles", ex); }
        return o;
    }

    /// <summary>Cartes : où il reste le plus à faire (les quatre premières), et combien d'objectifs se font n'importe où.</summary>
    static void AjouterCartes(JsonObject o, Vue v)
    {
        var parLieu = new Dictionary<string, Dictionary<string, int>>(); int partout = 0;
        foreach (var q in v.Actives)
        {
            if (v.Prios[q.Id].Rendre) continue;
            foreach (var ob in Obligatoires(q))
            {
                if (ob.Id == null || Etat.EstCoche(ob.Id) || SansRaid.Contains(ob.Type)) continue;
                if (Etat.StatutCles(ob) < 0) continue;   // il te manque la clé : ne compte pas pour choisir le raid
                var lieux = Lieux(ob);
                if (lieux.Count == 0 || lieux.Count > 3) { partout++; continue; }
                foreach (var l in lieux)
                {
                    if (!parLieu.TryGetValue(l, out var pq)) parLieu[l] = pq = new Dictionary<string, int>();
                    pq[q.Id] = pq.TryGetValue(q.Id, out var n0) ? n0 + 1 : 1;
                }
            }
        }
        var cartes = new JsonArray();
        foreach (var kv in parLieu.OrderByDescending(kv => kv.Value.Sum(x => x.Value + v.Prios[x.Key].Score / 40.0)).ThenByDescending(kv => kv.Value.Count).Take(4))
        {
            var carte = CarteDuLieu(kv.Key);
            if (carte == null) continue;
            var qs = new JsonArray();
            foreach (var x in kv.Value.OrderByDescending(x => v.Prios[x.Key].Score)) qs.Add(new JsonObject { ["id"] = x.Key, ["nom"] = Donnees.Quetes[x.Key].Nom, ["n"] = x.Value });
            cartes.Add(new JsonObject { ["id"] = carte.Id, ["nom"] = carte.Nom, ["quetes"] = qs, ["objectifs"] = kv.Value.Sum(x => x.Value) });
        }
        o["cartes"] = cartes;
        o["partout"] = partout;
    }

    /// <summary>Clés : celles que tes quêtes en cours demandent, avec ce que tu as dit (je l'ai / je ne l'ai pas / rien).</summary>
    static JsonArray ClesDemandees(Vue v)
    {
        var cles = new JsonArray();
        foreach (var q in v.Actives)
            foreach (var ob in q.Objectifs)
            {
                if (ob.Id == null || Etat.EstCoche(ob.Id)) continue;
                for (int gi = 0; gi < ob.ClesIds.Count; gi++)
                {
                    var g = ob.ClesIds[gi];
                    var lieux = Lieux(ob);
                    var carte = lieux.Count == 1 ? CarteDuLieu(lieux.First()) : null;
                    var jc = new JsonObject
                    {
                        ["ids"] = Tableau(g), ["nom"] = gi < ob.Cles.Count ? ob.Cles[gi] : "clé", ["quete"] = q.Id, ["queteNom"] = q.Nom,
                        ["objectif"] = ob.Id, ["statut"] = Etat.StatutGroupe(g)
                    };
                    if (carte != null) { jc["carte"] = carte.Id; jc["carteNom"] = carte.Nom; }
                    cles.Add(jc);
                }
            }
        return cles;
    }

    /// <summary>Ordre des quêtes : d'abord celles à rendre, puis celles qui se finissent sans raid, puis les plus utiles.
    /// « premiere » = celle à faire en premier en raid, si une se détache.</summary>
    static void AjouterOrdre(JsonObject o, Vue v)
    {
        var prios = v.Prios;
        var ordre = v.Actives.OrderByDescending(q => prios[q.Id].Rendre).ThenByDescending(q => prios[q.Id].Planque).ThenByDescending(q => prios[q.Id].Score).ThenBy(q => q.Ordre).ToList();
        var jp = new JsonObject(); int rang = 0;
        foreach (var q in ordre)
        {
            var p = prios[q.Id];
            var e = new JsonObject { ["rang"] = ++rang, ["raisons"] = Tableau(p.Raisons) };
            if (p.Rendre) e["rendre"] = true;
            if (p.Planque) e["planque"] = true;
            jp[q.Id] = e;
        }
        o["priorites"] = jp;
        var premiere = ordre.FirstOrDefault(q => !prios[q.Id].Rendre && !prios[q.Id].Planque && prios[q.Id].Score >= 12);
        if (premiere == null) return;
        var ou = new HashSet<string>();
        foreach (var ob in Obligatoires(premiere)) if (ob.Id != null && !Etat.EstCoche(ob.Id) && !SansRaid.Contains(ob.Type)) foreach (var l in Lieux(ob)) ou.Add(l);
        var nomsCartes = ou.Select(l => CarteDuLieu(l)?.Nom).Where(n => n != null).ToList();
        o["premiere"] = new JsonObject
        {
            ["id"] = premiere.Id, ["nom"] = premiere.Nom, ["raisons"] = Tableau(prios[premiere.Id].Raisons),
            ["carte"] = nomsCartes.Count > 0 && nomsCartes.Count <= 2 ? string.Join(" et ", nomsCartes) : null
        };
    }

    /// <summary>Tout ce qu'il fallait avant cette quête est-il fait (fini, pris ou raté, selon ce que la quête demande) ?</summary>
    static bool PrerequisRemplis(QueteInfo q, Vue v)
    {
        foreach (var (rid, statuts) in q.Prerequis)
        {
            v.Statuts.TryGetValue(rid, out var rs);
            bool fini = v.Finies.Contains(rid), actif = rs != null && rs.S == "active", rate = rs != null && rs.S == "echouee";
            if (!((statuts.Contains("complete") && fini) || (statuts.Contains("active") && (actif || fini)) || (statuts.Contains("failed") && rate))) return false;
        }
        return true;
    }

    /// <summary>Quêtes à aller prendre : tout ce qu'il fallait avant est fait, et tu as le niveau. « plusTard » = il te manque encore des niveaux.</summary>
    static void AjouterAPrendre(JsonObject o, Vue v)
    {
        int niveau = Niveau(v.Statuts, v.Finies);
        var prendre = new List<QueteInfo>(); var plusTard = new List<QueteInfo>();
        foreach (var q in Donnees.Quetes.Values)
        {
            if (!Officielle(q) || v.Finies.Contains(q.Id)) continue;
            if (v.Statuts.TryGetValue(q.Id, out var st) && (st.S == "active" || st.S == "finie" || st.S == "echouee")) continue;
            // Seulement les quêtes qui viennent après une autre : pour celles sans rien avant, les données ne disent pas quand le marchand les donne.
            if (q.Prerequis.Count == 0 || !PrerequisRemplis(q, v)) continue;
            if (q.Niveau <= niveau) prendre.Add(q); else plusTard.Add(q);
        }
        JsonObject Fiche(QueteInfo q)
        {
            var j = new JsonObject { ["id"] = q.Id, ["nom"] = q.Nom, ["marchand"] = q.Marchand };
            if (q.Niveau > 1) j["niveau"] = q.Niveau;
            if (q.NiveauMarchand > 1) j["niveauMarchand"] = q.NiveauMarchand;
            return j;
        }
        var ja = new JsonArray(); foreach (var q in prendre.OrderBy(q => q.Ordre).Take(30)) ja.Add(Fiche(q));
        o["prendre"] = ja; o["prendreTotal"] = prendre.Count;
        var jt = new JsonArray(); foreach (var q in plusTard.OrderBy(q => q.Niveau).ThenBy(q => q.Ordre).Take(6)) jt.Add(Fiche(q));
        o["plusTard"] = jt;
        o["niveau"] = niveau; o["niveauRegle"] = Program.Cfg.NiveauDuMode() > 0;
    }

    /// <summary>Après un raid, la liste des quêtes du jeu n'a pas encore été relue : les compteurs (tués, trouvés) ne sont pas à jour.</summary>
    static bool ListeARelire(Vue v)
    {
        bool compte = v.Actives.Any(q => !v.Prios[q.Id].Rendre);
        return Etat.Mode != "SPT" && Etat.Mode == Etat.ModeJeu && !Etat.RaidEnCours && !Etat.Chargement && Etat.Fin != null && compte
            && (DateTime.Now - Etat.Fin.Value).TotalHours < 6 && Etat.S.DerniereListe < Etat.Fin.Value;
    }

    // ---------- Annonces ----------
    static HashSet<string> dejaARendre; static string modeARendre;

    /// <summary>Une quête vient d'avoir tous ses objectifs cochés : on le dit une fois. À appeler sous le verrou ; renvoie la phrase à dire.</summary>
    public static string NouvellesARendre()
    {
        if (Etat.Mode == "SPT") { dejaARendre = null; return null; }
        // On vient de changer de mode (PvE / PvP) : rien à annoncer, ce ne sont pas les mêmes quêtes.
        if (modeARendre != Etat.Mode) { modeARendre = Etat.Mode; dejaARendre = null; }
        var d = Etat.QuetesMode();
        var maintenant = new HashSet<string>();
        foreach (var kv in d)
        {
            if (kv.Value.S != "active" || !Donnees.Quetes.TryGetValue(kv.Key, out var q)) continue;
            var liste = Obligatoires(q);
            if (liste.Count > 0 && liste.All(ob => ob.Id != null && Etat.EstCoche(ob.Id))) maintenant.Add(q.Id);
        }
        var avant = dejaARendre; dejaARendre = maintenant;
        if (avant == null) return null;
        var neuves = maintenant.Where(id => !avant.Contains(id)).Select(id => Donnees.Quetes[id]).ToList();
        if (neuves.Count == 0) return null;
        return string.Join(" ", neuves.Select(q => "Quête prête à rendre : " + q.Nom + (q.Marchand.Length > 0 ? ", chez " + q.Marchand : "") + "."));
    }

    /// <summary>Phrase pour une quête que le jeu vient de noter comme prise ou finie (lu dans les journaux).</summary>
    public static string PhraseQuete(string id, string statut)
    {
        if (!Donnees.Quetes.TryGetValue(id, out var q)) return null;
        if (statut == "active")
        {
            var lieux = new HashSet<string>(); foreach (var ob in q.Objectifs) foreach (var l in Lieux(ob)) lieux.Add(l);
            var noms = lieux.Select(l => Donnees.Cartes.Values.FirstOrDefault(c => (c.Groupe ?? c.Id) == l)?.Nom).Where(n => n != null).ToList();
            return "Nouvelle quête : " + q.Nom + (noms.Count > 0 && noms.Count <= 2 ? ", sur " + string.Join(" et ", noms) : "") + ".";
        }
        if (statut == "finie")
        {
            List<string> suite;
            lock (Etat.Verrou)
            {
                var d = Etat.QuetesMode(); var finies = Finies(d);
                suite = q.Suite.Where(s => Donnees.Quetes.TryGetValue(s, out var sq) && Officielle(sq) && !finies.Contains(s) && !(d.TryGetValue(s, out var st) && st.S == "active")
                    && sq.Prerequis.All(pr => !pr.Statuts.Contains("complete") || pr.Id == id || finies.Contains(pr.Id))).Select(s => Donnees.Quetes[s].Nom).ToList();
            }
            return "Quête finie : " + q.Nom + "." + (suite.Count > 0 ? " Ça débloque : " + Noms(suite, 3) + "." : "");
        }
        return statut == "echouee" ? "Quête ratée : " + q.Nom + "." : null;
    }
}
