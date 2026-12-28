namespace BarakTracker;

/// <summary>Le conseiller : dans quel ordre faire tes quêtes (elles sont numérotées), quels raids lancer, ce que chaque quête débloque.
/// Ce ne sont que des calculs sur ce que le programme sait déjà (quêtes prises et finies, cases cochées, clés que tu as dit avoir).
/// Rien ici ne touche au jeu.</summary>
public static class Conseil
{
    /// <summary>Objectifs qui se font chez le marchand ou dans la planque : pas besoin de raid.</summary>
    internal static readonly HashSet<string> SansRaid = new() { "giveItem", "giveQuestItem", "traderLevel", "sellItem", "buildWeapon", "taskStatus", "skill", "playerLevel", "traderStanding", "experience", "globalVariable", "dialogue" };

    /// <summary>Objectifs « remets tel objet au marchand » : quand il ne reste que ça, la quête se finit sans raid.</summary>
    static readonly HashSet<string> Remise = new() { "giveItem", "giveQuestItem", "sellItem", "buildWeapon" };

    /// <summary>Ce que le programme a déduit d'une quête en cours, et sa place dans le plan (Rang : 1 = à faire en premier).</summary>
    class Prio
    {
        public double Score; public List<string> Raisons = new();
        public bool Rendre, Planque, Bloquee; public int Faits, Total, Rang, RaidNo;
        /// <summary>Ce qu'il reste à faire en raid et qui est faisable (pas derrière une porte dont tu n'as pas la clé).</summary>
        public List<ObjInfo> EnRaid = new();
        /// <summary>Ce qui reste d'autre : ni du raid faisable, ni une remise au marchand (porte fermée, niveau à atteindre…).</summary>
        public int Autres;
        /// <summary>Lieu = la carte du raid où le plan range la quête (null : aucune en particulier). CleManque = la clé que tu as dit ne pas avoir.</summary>
        public string Lieu, CleManque;
        /// <summary>Où la quête se range dans le plan, dans l'ordre : rendre, planque, raid, partout, attente, bloquee.</summary>
        public string Groupe => Rendre ? "rendre" : Planque ? "planque" : Lieu != null ? "raid" : EnRaid.Count > 0 ? "partout" : Bloquee ? "bloquee" : "attente";
    }

    /// <summary>Un raid du plan : la carte, et les quêtes qui y avancent. n = les objectifs à faire là ; finit = ce raid peut finir la quête.</summary>
    class RaidPlan { public string Lieu; public List<(QueteInfo q, int n, bool finit)> Quetes = new(); }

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

    /// <summary>Un objectif « situé » : il se fait sur une, deux ou trois cartes précises. Au-delà (ou sans carte), il se fait n'importe où.</summary>
    static bool Situe(HashSet<string> lieux) => lieux.Count >= 1 && lieux.Count <= 3;

    /// <summary>Un objectif qu'un seul raid peut finir : pas « tue 20 scavs », pas « sors vivant 5 fois », pas « trouve 5 objets ».</summary>
    static bool Leger(ObjInfo o)
    {
        if (o.Nb <= 1) return true;
        double reste = o.Nb * (1 - Part(o));
        return reste <= (o.Type == "shoot" ? 4 : o.Type == "extract" ? 1 : o.Type == "findItem" || o.Type == "giveItem" ? 2 : 99);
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
        // « Remets tel objet trouvé en raid », sans objectif « trouve-le » à côté : il faut d'abord le trouver en raid, sur la carte que tu veux.
        bool sansTrouver = !liste.Any(o => o.Type == "findItem");
        bool ATrouver(ObjInfo o) => sansTrouver && o.Type == "giveItem" && o.Fir && o.Id != null;
        bool aTrouver = !p.Rendre && restants.Any(ATrouver);
        p.Planque = !p.Rendre && restants.Count > 0 && restants.All(o => Remise.Contains(o.Type)) && !aTrouver;

        // Ce qu'il reste à faire en raid. Une porte dont tu as dit ne pas avoir la clé : cet objectif attend.
        bool porteFermee = false;
        if (!p.Rendre)
        {
            var enRaid = restants.Where(o => o.Id != null && (!SansRaid.Contains(o.Type) || ATrouver(o))).ToList();
            foreach (var o in enRaid)
            {
                if (Etat.StatutCles(o) >= 0) { p.EnRaid.Add(o); continue; }
                porteFermee = true;
                for (int gi = 0; gi < o.ClesIds.Count && p.CleManque == null; gi++)
                    if (Etat.StatutGroupe(o.ClesIds[gi]) < 0) p.CleManque = gi < o.Cles.Count ? o.Cles[gi] : "clé";
            }
            p.Autres = restants.Count - p.EnRaid.Count - restants.Count(o => Remise.Contains(o.Type) && !ATrouver(o));
            p.Bloquee = enRaid.Count > 0 && p.EnRaid.Count == 0;
        }
        // Combien de cartes différentes il lui faut encore (un objectif qui se fait sur deux ou trois cartes n'en ajoute qu'une).
        var seules = new HashSet<string>(); int uneAutre = 0;
        var lieuxRestants = p.EnRaid.Select(Lieux).Where(Situe).ToList();
        foreach (var l in lieuxRestants) if (l.Count == 1) seules.Add(l.First());
        foreach (var l in lieuxRestants) if (l.Count > 1 && !l.Overlaps(seules)) uneAutre = 1;
        int cartes = seules.Count + uneAutre;
        bool presque = !p.Rendre && !p.Planque && p.Autres == 0 && p.EnRaid.Count == 1 && Leger(p.EnRaid[0]);

        // Ce qu'elle débloque : les quêtes suivantes pas encore prises.
        var suite = q.Suite.Where(id => Donnees.Quetes.TryGetValue(id, out var s) && Officielle(s) && !finies.Contains(id) && !(d.TryGetValue(id, out var st) && st.S == "active")).ToList();
        int loin = 0; var vus = new HashSet<string>(suite); var file = new Queue<string>(suite);
        while (file.Count > 0 && loin < 30)
        {
            if (!Donnees.Quetes.TryGetValue(file.Dequeue(), out var s)) continue;
            foreach (var id in s.Suite) if (vus.Add(id)) { loin++; file.Enqueue(id); }
        }
        // L'utilité : ce qu'elle ouvre (quêtes, marchand, achats), ce qu'elle rapporte, où elle en est ; moins l'effort (plusieurs cartes).
        p.Score = 40 * Math.Min(suite.Count, 3) + 4 * Math.Min(loin, 15) + (q.Kappa ? 12 : 0) + 25 * avance
            + (q.Ouvre.Count > 0 ? 60 : 0) + 3 * Math.Min(q.Offres, 4) + Math.Min(12, q.Xp / 2500.0)
            + (presque ? 10 : 0) - 6 * Math.Clamp(cartes - 1, 0, 3);
        if (p.Rendre) p.Raisons.Add("tout est fait : il reste à la rendre" + (q.Marchand.Length > 0 ? " à " + q.Marchand : ""));
        else if (p.Planque) p.Raisons.Add("se finit sans raid : il reste à remettre les objets" + (q.Marchand.Length > 0 ? " à " + q.Marchand : ""));
        else if (p.Bloquee) p.Raisons.Add("il te manque la clé : " + (p.CleManque ?? "clé"));
        else if (aTrouver) p.Raisons.Add("objets à trouver en raid, puis à remettre" + (q.Marchand.Length > 0 ? " à " + q.Marchand : ""));
        if (q.Ouvre.Count > 0) p.Raisons.Add("ouvre le marchand " + string.Join(" et ", q.Ouvre));
        if (suite.Count > 0) p.Raisons.Add("débloque " + suite.Count + " quête" + (suite.Count > 1 ? "s" : "") + " : " + Noms(suite.Select(id => Donnees.Quetes[id].Nom), 2)
            + (loin >= 4 ? " (et " + (loin >= 30 ? "plus de 30" : loin.ToString()) + " autres derrière)" : ""));
        if (q.Offres > 0) p.Raisons.Add("ouvre " + (q.Offres > 1 ? q.Offres + " achats" : "un achat") + " chez les marchands" + (q.Achats.Count > 0 ? " : " + Noms(q.Achats, 2) : ""));
        if (q.Kappa) p.Raisons.Add("compte pour le Kappa");
        if (presque) p.Raisons.Add("presque finie : il reste un objectif");
        else if (!p.Rendre && avance >= 0.5) p.Raisons.Add("déjà bien avancée");
        if (q.Xp >= 25000) p.Raisons.Add("rapporte beaucoup d'expérience");
        if (cartes >= 3) p.Raisons.Add("demande " + cartes + " cartes différentes");
        if (porteFermee && !p.Bloquee) p.Raisons.Add("une partie est derrière une porte dont tu n'as pas la clé");
        foreach (var autre in q.Echec)
            if (d.TryGetValue(autre, out var sa) && sa.S == "active" && Donnees.Quetes.TryGetValue(autre, out var qa)) { p.Raisons.Add("un choix à faire : elle échoue si tu finis « " + qa.Nom + " »"); break; }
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
        // Le plan : d'abord les raids (quelle carte, puis laquelle), ensuite le numéro de chaque quête, qui suit ce plan.
        var raids = Planifier(v, out int partout);
        var ordre = Ordonner(v);
        AjouterCartes(o, v, raids, partout);
        o["cles"] = ClesDemandees(v);
        AjouterOrdre(o, v, ordre);
        AjouterAPrendre(o, v);
        o["relire"] = ListeARelire(v);
        // balles = la balle à acheter pour ton arme (une ligne ; le détail est dans « Quelles balles acheter ? »).
        try { o["balles"] = ConseilBalles.Resume(finies); }
        catch (Exception ex) { Journal.Erreur("conseil de balles", ex); }
        return o;
    }

    /// <summary>
    /// Le plan des raids. On prend la carte où un raid rapporte le plus (objectifs à faire, utilité des quêtes, quêtes qu'il finit),
    /// on retire ce que ce raid fait, et on recommence avec ce qui reste : raid 1, raid 2… Chaque quête est rangée dans son premier raid.
    /// Un objectif derrière une porte dont tu n'as pas la clé ne compte pas. partout = les objectifs à faire sur la carte que tu veux.
    /// </summary>
    static List<RaidPlan> Planifier(Vue v, out int partout)
    {
        var reste = new Dictionary<string, List<(ObjInfo o, HashSet<string> lieux)>>();
        partout = 0;
        foreach (var q in v.Actives)
        {
            var p = v.Prios[q.Id];
            if (p.Rendre || p.EnRaid.Count == 0) continue;
            var l = p.EnRaid.Select(ob => (o: ob, lieux: Lieux(ob))).ToList();
            partout += l.Count(x => !Situe(x.lieux));
            reste[q.Id] = l;
        }
        var raids = new List<RaidPlan>();
        while (true)
        {
            RaidPlan meilleur = null; double valeurMax = 0;
            var lieux = reste.Values.SelectMany(l => l).Where(x => Situe(x.lieux)).SelectMany(x => x.lieux).Distinct().OrderBy(l => l, StringComparer.Ordinal).ToList();
            foreach (var lieu in lieux)
            {
                var r = new RaidPlan { Lieu = lieu }; double valeur = 0;
                foreach (var q in v.Actives)
                {
                    if (!reste.TryGetValue(q.Id, out var l)) continue;
                    int n = l.Count(x => Situe(x.lieux) && x.lieux.Contains(lieu));
                    if (n == 0) continue;
                    var p = v.Prios[q.Id];
                    // Ce raid peut finir la quête : tout ce qui lui reste se fait ici (ou n'importe où), en une fois.
                    bool finit = p.Autres == 0 && l.All(x => Leger(x.o) && (!Situe(x.lieux) || x.lieux.Contains(lieu)));
                    r.Quetes.Add((q, n, finit));
                    valeur += n + p.Score / 40.0 + (finit ? 1 : 0);
                }
                if (meilleur == null || valeur > valeurMax + 1e-9 || (Math.Abs(valeur - valeurMax) <= 1e-9 && r.Quetes.Count > meilleur.Quetes.Count)) { meilleur = r; valeurMax = valeur; }
            }
            if (meilleur == null) break;
            raids.Add(meilleur);
            foreach (var x in meilleur.Quetes)
            {
                var p = v.Prios[x.q.Id];
                if (p.Lieu == null) { p.Lieu = meilleur.Lieu; p.RaidNo = raids.Count; }
                reste[x.q.Id].RemoveAll(y => Situe(y.lieux) && y.lieux.Contains(meilleur.Lieu));
            }
        }
        return raids;
    }

    /// <summary>
    /// L'ordre des quêtes, et leur numéro (1 = à faire en premier) : d'abord celles à rendre, puis celles qui se finissent sans raid,
    /// puis celles du raid 1 (les plus utiles d'abord), du raid 2…, puis celles qui se font en passant sur n'importe quelle carte,
    /// puis celles où il n'y a rien à faire en raid pour l'instant, et en dernier celles qu'une clé manquante bloque.
    /// </summary>
    static List<QueteInfo> Ordonner(Vue v)
    {
        static int Place(Prio p) => p.Groupe switch { "rendre" => 0, "planque" => 1, "raid" => 2, "partout" => 3, "attente" => 4, _ => 5 };
        var ordre = v.Actives.OrderBy(q => Place(v.Prios[q.Id])).ThenBy(q => v.Prios[q.Id].Lieu != null ? v.Prios[q.Id].RaidNo : 0)
            .ThenByDescending(q => v.Prios[q.Id].Score).ThenBy(q => q.Ordre).ThenBy(q => q.Id, StringComparer.Ordinal).ToList();
        for (int i = 0; i < ordre.Count; i++) v.Prios[ordre[i].Id].Rang = i + 1;
        return ordre;
    }

    /// <summary>Cartes : les raids du plan, dans l'ordre (no = 1 pour le premier). Chaque quête porte son numéro ; finit = ce raid peut la finir.</summary>
    static void AjouterCartes(JsonObject o, Vue v, List<RaidPlan> raids, int partout)
    {
        var cartes = new JsonArray(); int no = 0;
        foreach (var r in raids)
        {
            no++;
            var carte = CarteDuLieu(r.Lieu);
            if (carte == null) continue;
            var qs = new JsonArray();
            foreach (var x in r.Quetes.OrderBy(x => v.Prios[x.q.Id].Rang))
            {
                var jq = new JsonObject { ["id"] = x.q.Id, ["nom"] = x.q.Nom, ["n"] = x.n, ["no"] = v.Prios[x.q.Id].Rang };
                if (x.finit) jq["finit"] = true;
                qs.Add(jq);
            }
            cartes.Add(new JsonObject { ["id"] = carte.Id, ["nom"] = carte.Nom, ["no"] = no, ["quetes"] = qs, ["objectifs"] = r.Quetes.Sum(x => x.n) });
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

    /// <summary>Pour chaque quête en cours : son numéro (rang), son groupe dans le plan, pourquoi elle est là.
    /// raid / carte = le raid du plan où elle se fait ; cle = la clé qui la bloque.</summary>
    static void AjouterOrdre(JsonObject o, Vue v, List<QueteInfo> ordre)
    {
        var jp = new JsonObject();
        foreach (var q in ordre)
        {
            var p = v.Prios[q.Id];
            var e = new JsonObject { ["rang"] = p.Rang, ["groupe"] = p.Groupe, ["raisons"] = Tableau(p.Raisons) };
            if (p.Rendre) e["rendre"] = true;
            if (p.Planque) e["planque"] = true;
            if (p.Groupe == "raid") { e["raid"] = p.RaidNo; e["carte"] = CarteDuLieu(p.Lieu)?.Nom; }
            if (p.Bloquee && p.CleManque != null) e["cle"] = p.CleManque;
            jp[q.Id] = e;
        }
        o["priorites"] = jp;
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

    /// <summary>L'intérêt d'une quête pas encore prise : ce qu'elle ouvre et ce qu'elle rapporte.</summary>
    static double Interet(QueteInfo q) => (q.Ouvre.Count > 0 ? 60 : 0) + 10 * Math.Min(q.Suite.Count, 3) + (q.Kappa ? 12 : 0) + 3 * Math.Min(q.Offres, 4) + Math.Min(12, q.Xp / 2500.0);

    /// <summary>Quêtes à aller prendre : tout ce qu'il fallait avant est fait, et tu as le niveau (les plus intéressantes d'abord).
    /// prendreMarchands = chez qui aller, et combien. « plusTard » = il te manque encore des niveaux.</summary>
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
            string pourquoi = q.Ouvre.Count > 0 ? "ouvre le marchand " + string.Join(" et ", q.Ouvre)
                : q.Suite.Count > 0 ? "débloque " + q.Suite.Count + " quête" + (q.Suite.Count > 1 ? "s" : "")
                : q.Kappa ? "compte pour le Kappa" : null;
            if (pourquoi != null) j["pourquoi"] = pourquoi;
            return j;
        }
        var ja = new JsonArray(); foreach (var q in prendre.OrderByDescending(Interet).ThenBy(q => q.Ordre).ThenBy(q => q.Id, StringComparer.Ordinal).Take(30)) ja.Add(Fiche(q));
        o["prendre"] = ja; o["prendreTotal"] = prendre.Count;
        var jm = new JsonArray();
        foreach (var g in prendre.GroupBy(q => q.Marchand).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            jm.Add(new JsonObject { ["nom"] = g.Key.Length > 0 ? g.Key : "un marchand", ["n"] = g.Count() });
        o["prendreMarchands"] = jm;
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
