namespace BarakTracker;

/// <summary>Une étape du trajet conseillé : un objectif de quête, ou la sortie à la fin.</summary>
public class Etape { public string Type, Id, Quete, Nom, Obj; public double X, Y, Z, D; public int Autres; }

/// <summary>Le trajet conseillé pendant un raid. Laisses = quêtes mises de côté faute de temps.</summary>
public class TrajetInfo { public List<Etape> Etapes = new(); public double Total; public List<string> Laisses = new(); public string Sig = ""; }

/// <summary>Guide automatique : choisit tout seul où aller (l'objectif de quête le plus proche, puis la sortie).
/// Ce ne sont que des calculs sur ce que le programme a déjà lu. Rien ici ne touche au jeu.</summary>
public static class Guide
{
    static double D(Pos p, double x, double z) => Math.Sqrt((x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z));
    public static string Cle(ObjInfo o, PtInfo pt) => o.Id + "|" + Math.Round(pt.X) + "|" + Math.Round(pt.Z);

    /// <summary>La position est-elle dans la zone de cet endroit (contour au sol + hauteur) ?</summary>
    static bool Dedans(PtInfo pt, Pos p)
    {
        var c = pt.Contour;
        if (c == null || c.Length < 3) return false;
        if (pt.Haut > pt.Bas && (p.Y < pt.Bas - 1.5 || p.Y > pt.Haut + 1.5)) return false;
        bool d = false;
        for (int i = 0, j = c.Length - 1; i < c.Length; j = i++)
            if ((c[i][1] > p.Z) != (c[j][1] > p.Z) && p.X < (c[j][0] - c[i][0]) * (p.Z - c[i][1]) / (c[j][1] - c[i][1]) + c[i][0]) d = !d;
        return d;
    }

    /// <summary>Où tu es par rapport à la zone de ta cible, quand la cible est un objectif de quête dont la zone est connue.
    /// Sol = tu es dans le contour de la zone ; Vertical = 0 à la bonne hauteur, +1 la zone est plus haut, -1 plus bas ;
    /// Bord = mètres jusqu'au bord de la zone quand tu es dehors (null = cet objectif n'a pas de zone). À appeler sous le verrou.</summary>
    public static (bool Sol, int Vertical, double? Bord) Zone(CibleInfo c, Pos p)
    {
        if (c == null || p == null || c.Type != "quete" || !Donnees.Objectifs.TryGetValue(c.Id ?? "", out var o)) return (false, 0, null);
        PtInfo zone = null; double mieux = 1.5;
        foreach (var pt in o.Pts)
        {
            if (pt.Contour == null || pt.Contour.Length < 3 || !Donnees.MemeCarte(pt.Carte, p.Carte)) continue;
            double d = D2(pt.X, pt.Z, c.X, c.Z);
            if (d <= mieux) { mieux = d; zone = pt; }
        }
        if (zone == null) return (false, 0, null);
        if (!Geo.Dedans(zone.Contour, p.X, p.Z)) return (false, 0, Geo.PlusProche(zone.Contour, p.X, p.Z).d);
        int vertical = zone.Haut > zone.Bas ? (p.Y < zone.Bas - 1.5 ? 1 : p.Y > zone.Haut + 1.5 ? -1 : 0) : 0;
        return (true, vertical, 0);
    }

    /// <summary>Objectifs pas encore faits des quêtes en cours qui ont un endroit sur cette carte. À appeler sous le verrou.</summary>
    static List<(QueteInfo q, ObjInfo o, PtInfo pt)> Restants(string carte)
    {
        var l = new List<(QueteInfo, ObjInfo, PtInfo)>();
        foreach (var kv in Etat.QuetesMode())
        {
            if (kv.Value.S != "active" || !Donnees.Quetes.TryGetValue(kv.Key, out var q)) continue;
            foreach (var o in q.Objectifs)
            {
                if (o.Id == null || Etat.EstCoche(o.Id)) continue;
                foreach (var pt in o.Pts) if (Donnees.MemeCarte(pt.Carte, carte)) l.Add((q, o, pt));
            }
        }
        return l;
    }

    /// <summary>Objectifs « va à tel endroit » : si la capture te place dans la zone, c'est fait.
    /// Renvoie le nom des quêtes concernées (pour l'annonce).</summary>
    public static List<string> ValiderVisites(Pos p)
    {
        var faits = new List<string>();
        lock (Etat.Verrou)
        {
            if (!Etat.RaidEnCours || p == null || p.Carte == null) return faits;
            foreach (var (q, o, pt) in Restants(p.Carte))
            {
                if (o.Type != "visit" || !Dedans(pt, p)) continue;
                if (!Etat.CochesDuMode().Add(o.Id)) continue;
                faits.Add(q.Nom); Etat.OublierAvancee(o.Id);
                // C'était la cible choisie à la main : elle est faite, le guide reprend la suite (comme quand tu la coches toi-même).
                var c = Etat.Cible;
                if (c != null && !c.Auto && c.Type == "quete" && c.Id == o.Id) Etat.Cible = null;
            }
        }
        return faits;
    }

    static double D2(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>Les clés que tu as dit ne pas avoir, et qu'un objectif pas encore fait de tes quêtes en cours demande.
    /// À appeler sous le verrou.</summary>
    public static List<CleInfo> ClesManquantes()
    {
        var l = new List<CleInfo>(); var d = Etat.ClesDuMode();
        if (d.Count == 0) return l;
        foreach (var kv in Etat.QuetesMode())
        {
            if (kv.Value.S != "active" || !Donnees.Quetes.TryGetValue(kv.Key, out var q)) continue;
            foreach (var o in q.Objectifs)
            {
                if (o.Id == null || Etat.EstCoche(o.Id)) continue;
                foreach (var g in o.ClesIds)
                    if (Etat.StatutGroupe(g) < 0)
                        foreach (var k in g) if (Donnees.Cles.TryGetValue(k, out var ci) && !l.Contains(ci)) l.Add(ci);
            }
        }
        return l;
    }

    /// <summary>Ce qu'on dit en arrivant à un endroit où une clé peut apparaître.</summary>
    static string TexteCle(CleInfo k, string carte)
    {
        string g = Donnees.Cartes.TryGetValue(carte ?? "", out var c) ? (c.Groupe ?? c.Id) : carte;
        if (g != null && k.Textes.TryGetValue(g, out var tx) && tx.Count == 1) return tx[0];
        return "La clé peut être ici, pas à chaque raid. Regarde bien autour.";
    }

    /// <summary>Les sorties que le guide propose. Si ta liste de ce raid est connue (capture de la liste du jeu, ou dite à la main),
    /// seulement celles de ta liste : d'abord celles sans condition et sans « ??? ». Sinon : d'abord les simples, puis celles sans condition spéciale.</summary>
    internal static List<SortieInfo> SortiesUtiles(CarteInfo carte)
    {
        if (carte == null) return new List<SortieInfo>();
        bool scav = Program.Cfg.Camp == "scav";
        var l = carte.Sorties.Where(s => scav ? s.Faction != "pmc" : s.Faction != "scav").ToList();
        var liste = Etat.Sorties;
        if (liste != null && liste.Ids.Count > 0)
        {
            var dans = l.Where(s => liste.Ids.Contains(s.Id)).ToList();
            if (dans.Count > 0)
            {
                var sures = dans.Where(s => !s.Spec && !liste.Doute.Contains(s.Id)).ToList();
                if (sures.Count > 0) return sures;
                var sansCondition = dans.Where(s => !s.Spec).ToList();
                return sansCondition.Count > 0 ? sansCondition : dans;
            }
        }
        var choix = l.Where(s => s.Simple).ToList();
        if (choix.Count == 0) choix = l.Where(s => !s.Spec).ToList();
        return choix.Count == 0 ? l : choix;
    }

    /// <summary>La sortie de secours : si la sortie où tu vas est fermée ou gardée, l'autre sortie utilisable la plus proche d'elle.
    /// « Où tu vas » = ta cible si c'est une sortie, sinon la sortie au bout du trajet conseillé. Jamais une sortie à condition spéciale.
    /// Renvoie null s'il n'y en a pas. À appeler sous le verrou.</summary>
    public static (string De, SortieInfo Secours, double Metres)? Secours()
    {
        if (!Etat.RaidEnCours || !Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out var carte)) return null;
        string de = Etat.Cible != null && Etat.Cible.Type == "sortie" ? Etat.Cible.Id : null;
        if (de == null)
        {
            var fin = Etat.Trajet != null && Etat.Trajet.Etapes.Count > 0 ? Etat.Trajet.Etapes[Etat.Trajet.Etapes.Count - 1] : null;
            if (fin != null && fin.Type == "sortie") de = fin.Id;
        }
        var principale = de == null ? null : carte.Sorties.FirstOrDefault(s => s.Id == de);
        if (principale == null) return null;
        var autres = SortiesUtiles(carte).Where(s => s.Id != principale.Id).ToList();
        if (autres.Count == 0)
        {
            // Une seule sortie « sûre » : on élargit aux autres sorties de ton camp sans condition spéciale (celles de ta liste, si elle est connue).
            bool scav = Program.Cfg.Camp == "scav";
            var liste = Etat.Sorties;
            bool listeConnue = liste != null && liste.Ids.Count > 0 && carte.Sorties.Any(s => liste.Ids.Contains(s.Id));
            autres = carte.Sorties.Where(s => s.Id != principale.Id && !s.Spec && (scav ? s.Faction != "pmc" : s.Faction != "scav") && (!listeConnue || liste.Ids.Contains(s.Id))).ToList();
        }
        if (autres.Count == 0) return null;
        double Loin(SortieInfo s) => D2(principale.X, principale.Z, s.X, s.Z);
        // Deux sorties collées (moins de 40 mètres) ne font pas un vrai plan B : on préfère la suivante, s'il y en a une.
        var triees = autres.OrderBy(Loin).ToList();
        var choix = triees.FirstOrDefault(s => Loin(s) >= 40) ?? triees[0];
        return (principale.Id, choix, Loin(choix));
    }

    /// <summary>Dans quel ordre passer par ces endroits pour marcher le moins possible, en partant de (px, pz)
    /// et en finissant près d'une sortie. Jusqu'à 9 endroits, c'est l'ordre le plus court exact ; au-delà, un bon ordre.</summary>
    static (List<int> ordre, double total) Ordonner(double px, double pz, List<(double x, double z)> pts, List<SortieInfo> sorties)
    {
        int n = pts.Count;
        double Fin(int i) => sorties.Count == 0 ? 0 : sorties.Min(s => D2(pts[i].x, pts[i].z, s.X, s.Z));
        if (n == 0) return (new List<int>(), sorties.Count == 0 ? 0 : sorties.Min(s => D2(px, pz, s.X, s.Z)));
        var dist = new double[n, n];
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) dist[i, j] = D2(pts[i].x, pts[i].z, pts[j].x, pts[j].z);
        var depart = new double[n]; for (int i = 0; i < n; i++) depart[i] = D2(px, pz, pts[i].x, pts[i].z);
        var fin = new double[n]; for (int i = 0; i < n; i++) fin[i] = Fin(i);
        var ordre = new List<int>();
        if (n <= 9)
        {
            int tout = (1 << n) - 1;
            var dp = new double[tout + 1, n]; var prec = new int[tout + 1, n];
            for (int m = 0; m <= tout; m++) for (int j = 0; j < n; j++) { dp[m, j] = double.MaxValue; prec[m, j] = -1; }
            for (int j = 0; j < n; j++) dp[1 << j, j] = depart[j];
            for (int m = 1; m <= tout; m++)
                for (int j = 0; j < n; j++)
                {
                    if ((m & (1 << j)) == 0 || dp[m, j] == double.MaxValue) continue;
                    for (int k = 0; k < n; k++)
                    {
                        if ((m & (1 << k)) != 0) continue;
                        int m2 = m | (1 << k); double v = dp[m, j] + dist[j, k];
                        if (v < dp[m2, k]) { dp[m2, k] = v; prec[m2, k] = j; }
                    }
                }
            int dernier = 0; double mieux = double.MaxValue;
            for (int j = 0; j < n; j++) if (dp[tout, j] + fin[j] < mieux) { mieux = dp[tout, j] + fin[j]; dernier = j; }
            for (int m = tout, j = dernier; j >= 0;) { ordre.Add(j); int pj = prec[m, j]; m &= ~(1 << j); j = pj; }
            ordre.Reverse();
            return (ordre, mieux);
        }
        // Beaucoup d'endroits : le plus proche d'abord, puis on retourne des morceaux tant que ça raccourcit.
        var reste = Enumerable.Range(0, n).ToList(); double cx = px, cz = pz;
        while (reste.Count > 0)
        {
            int b = reste.OrderBy(i => D2(cx, cz, pts[i].x, pts[i].z)).First();
            ordre.Add(b); reste.Remove(b); cx = pts[b].x; cz = pts[b].z;
        }
        double Longueur(List<int> o)
        {
            double t = depart[o[0]];
            for (int i = 1; i < o.Count; i++) t += dist[o[i - 1], o[i]];
            return t + fin[o[o.Count - 1]];
        }
        double total = Longueur(ordre); bool gagne = true; int tours = 0;
        while (gagne && tours++ < 40)
        {
            gagne = false;
            for (int a = 0; a < n - 1; a++)
                for (int b = a + 1; b < n; b++)
                {
                    var essai = new List<int>(ordre); essai.Reverse(a, b - a + 1);
                    double t = Longueur(essai);
                    if (t < total - 0.01) { ordre = essai; total = t; gagne = true; }
                }
        }
        return (ordre, total);
    }

    /// <summary>Le trajet conseillé depuis ta position : les objectifs de quête dans l'ordre le plus court, puis la sortie.
    /// Jeu officiel : s'il ne reste pas assez de temps pour tout, on laisse les objectifs qui font le plus de détour.
    /// À appeler sous le verrou.</summary>
    static TrajetInfo Calculer(Pos p)
    {
        var t = new TrajetInfo();
        Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out var carte);
        double reste = double.MaxValue;
        if (Etat.Mode != "SPT" && carte != null && Etat.Debut != null) reste = carte.Duree - (DateTime.Now - Etat.Debut.Value).TotalMinutes;
        var sorties = SortiesUtiles(carte);

        // Un arrêt par objectif : son endroit le plus proche de toi (les autres endroits possibles sont comptés à part).
        var arrets = new List<(QueteInfo q, ObjInfo o, PtInfo pt, int autres, ButinInfo b, CleInfo k)>();
        if (reste >= 10)   // moins de 10 minutes : on ne propose plus que la sortie
        {
            // Mode farm (option) : on ajoute les meilleurs endroits à fouiller près de toi, pas encore visités.
            if (Program.Cfg.Farm && carte != null)
            {
                var libres = carte.Butin.Where(x => x.Cat != "soins" && x.Score >= 2 && !Etat.Passes.Contains(x.Id)).ToList();
                double fx = p.X, fz = p.Z;
                for (int k = 0; k < 6 && libres.Count > 0; k++)
                {
                    var m = libres.OrderByDescending(x => x.Score / (D2(fx, fz, x.X, x.Z) + 50)).First();
                    libres.Remove(m); fx = m.X; fz = m.Z;
                    arrets.Add((null, null, new PtInfo { Carte = p.Carte, X = m.X, Y = m.Y, Z = m.Z }, 0, m, null));
                }
            }
            // Une clé que tu as dit ne pas avoir : si elle peut apparaître sur cette carte, on passe la chercher
            // (l'endroit réservé à cette clé d'abord, sinon le plus proche). Trois clés au plus.
            int nbCles = 0;
            foreach (var k in ClesManquantes())
            {
                var pk = k.Sol.Where(s => Donnees.MemeCarte(s.Carte, p.Carte) && !Etat.Passes.Contains(s.Id)).OrderBy(s => s.N > 2 ? 1 : 0).ThenBy(s => D(p, s.X, s.Z)).FirstOrDefault();
                if (pk == null || nbCles++ >= 3) continue;
                arrets.Add((null, null, new PtInfo { Carte = p.Carte, X = pk.X, Y = pk.Y, Z = pk.Z }, 0, null, k));
            }
            var parObj = new Dictionary<string, (QueteInfo q, ObjInfo o, List<PtInfo> pts)>();
            foreach (var (q, o, pt) in Restants(p.Carte))
            {
                if (Etat.Passes.Contains(Cle(o, pt))) continue;
                if (Etat.StatutCles(o) < 0) continue;   // porte fermée et tu n'as pas la clé : inutile d'y aller
                if (!parObj.TryGetValue(o.Id, out var g)) parObj[o.Id] = g = (q, o, new List<PtInfo>());
                g.pts.Add(pt);
            }
            foreach (var g in parObj.Values)
            {
                var pt = g.pts.OrderBy(x => D(p, x.X, x.Z)).First();
                arrets.Add((g.q, g.o, pt, g.pts.Select(x => Math.Round(x.X) + "|" + Math.Round(x.Z)).Distinct().Count() - 1, null, null));
            }
        }
        List<(double, double)> Points() => arrets.Select(a => (a.pt.X, a.pt.Z)).ToList();
        var (ordre, total) = Ordonner(p.X, p.Z, Points(), sorties);
        if (reste != double.MaxValue && sorties.Count > 0)
        {
            // Ton rythme appris sur tes raids (au départ : 120 mètres par minute à vol d'oiseau, détours et fouilles compris),
            // en gardant 4 minutes de marge.
            double budget = Math.Max(0, (reste - 4) * Rythme.Appris().mParMin);
            while (arrets.Count > 0 && total > budget)
            {
                int pire = 0; double mieux = double.MaxValue;
                for (int i = 0; i < arrets.Count; i++)
                {
                    var sans = Points(); sans.RemoveAt(i);
                    // Le butin part d'abord, puis la recherche d'une clé, puis les objectifs facultatifs.
                    double tt = Ordonner(p.X, p.Z, sans, sorties).total - (arrets[i].b != null ? 200000 : arrets[i].k != null ? 150000 : arrets[i].o.Opt ? 100000 : 0);
                    if (tt < mieux) { mieux = tt; pire = i; }
                }
                if (arrets[pire].b == null && arrets[pire].k == null)
                {
                    string quoi = (arrets[pire].o.Texte ?? "").Trim();
                    if (quoi.Length > 46) quoi = quoi.Substring(0, 45).TrimEnd() + "…";
                    t.Laisses.Add(arrets[pire].q.Nom + (quoi.Length > 0 ? " (" + quoi + ")" : ""));
                }
                arrets.RemoveAt(pire);
                (ordre, total) = Ordonner(p.X, p.Z, Points(), sorties);
            }
        }
        double cx = p.X, cz = p.Z;
        foreach (int i in ordre)
        {
            var a = arrets[i];
            if (a.b != null) t.Etapes.Add(new Etape { Type = "butin", Id = a.b.Id, Nom = a.b.Nom, Obj = "Fouille ici, puis touche « Fouillé ».", X = a.pt.X, Y = a.pt.Y, Z = a.pt.Z, D = D2(cx, cz, a.pt.X, a.pt.Z) });
            else if (a.k != null) t.Etapes.Add(new Etape { Type = "cle", Id = "k|" + a.k.Id + "|" + Math.Round(a.pt.X) + "|" + Math.Round(a.pt.Z), Nom = a.k.Nom, Obj = TexteCle(a.k, p.Carte), X = a.pt.X, Y = a.pt.Y, Z = a.pt.Z, D = D2(cx, cz, a.pt.X, a.pt.Z) });
            else t.Etapes.Add(new Etape { Type = "quete", Id = a.o.Id, Quete = a.q.Id, Nom = a.q.Nom, Obj = a.o.Texte, X = a.pt.X, Y = a.pt.Y, Z = a.pt.Z, D = D2(cx, cz, a.pt.X, a.pt.Z), Autres = a.autres });
            cx = a.pt.X; cz = a.pt.Z;
        }
        var sx = sorties.OrderBy(s => D2(cx, cz, s.X, s.Z)).FirstOrDefault();
        if (sx != null) t.Etapes.Add(new Etape { Type = "sortie", Id = sx.Id, Nom = sx.Nom, X = sx.X, Y = sx.Y, Z = sx.Z, D = D2(cx, cz, sx.X, sx.Z) });
        t.Total = t.Etapes.Sum(e => e.D);
        t.Sig = string.Join(";", t.Etapes.Select(e => e.Type + ":" + e.Id + ":" + Math.Round(e.X) + ":" + Math.Round(e.Z))) + "|" + string.Join(",", t.Laisses);
        return t;
    }

    /// <summary>Fin de raid : si ta dernière capture te plaçait à une sortie juste avant, on compte la sortie pour les objectifs
    /// « survis et sors de cette carte » dont tout ce qui vient avant est déjà fait. Renvoie le nom des quêtes concernées.</summary>
    public static List<string> ValiderSortie()
    {
        var faits = new List<string>();
        lock (Etat.Verrou)
        {
            SortieObjs = new List<string>();
            var p = Etat.Position;
            if (Etat.Mode == "SPT" || p == null || Etat.Debut == null || Etat.Fin == null || p.T < Etat.Debut.Value) return faits;
            double avant = (Etat.Fin.Value - p.T).TotalSeconds;
            if (avant < -5 || avant > 150 || !Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out var carte)) return faits;
            bool scav = Program.Cfg.Camp == "scav";
            if (!carte.Sorties.Any(s => (scav ? s.Faction != "pmc" : s.Faction != "scav") && D(p, s.X, s.Z) <= 22)) return faits;
            foreach (var kv in Etat.QuetesMode())
            {
                if (kv.Value.S != "active" || !Donnees.Quetes.TryGetValue(kv.Key, out var q)) continue;
                bool avantFait = true;
                foreach (var o in q.Objectifs)
                {
                    if (o.Id == null) continue;
                    bool coche = Etat.EstCoche(o.Id);
                    if (o.Type == "extract" && !coche && avantFait && !o.Sortie && (o.Cartes.Count == 0 || o.Cartes.Any(c => Donnees.MemeCarte(c, carte.Id))))
                    {
                        if (o.Nb > 1)
                        {
                            var cp = Etat.CompteursDuMode(); int n = (cp.TryGetValue(o.Id, out var n0) ? n0 : 0) + 1;
                            cp[o.Id] = Math.Min(n, o.Nb);
                            if (n >= o.Nb) Etat.CochesDuMode().Add(o.Id);
                        }
                        else Etat.CochesDuMode().Add(o.Id);
                        Etat.OublierAvancee(o.Id);
                        faits.Add(q.Nom);
                        SortieObjs.Add(o.Id);
                        coche = Etat.EstCoche(o.Id);
                    }
                    if (!o.Opt && !coche) avantFait = false;
                }
            }
        }
        return faits;
    }

    /// <summary>Objectifs « sors vivant » comptés par le dernier appel de ValiderSortie (pour le bilan du raid).</summary>
    public static List<string> SortieObjs = new();

    /// <summary>Mode farm : ta capture te place à un endroit à fouiller. On le note comme visité pour ce raid
    /// (le guide passe au suivant) et on renvoie son nom, pour l'annonce.</summary>
    public static List<string> ValiderButin(Pos p)
    {
        var ici = new List<string>();
        lock (Etat.Verrou)
        {
            if (!Program.Cfg.Farm || !Etat.RaidEnCours || p == null || !Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out var carte)) return ici;
            foreach (var b in carte.Butin)
            {
                if (b.Cat == "soins" || Math.Abs(b.Y - p.Y) > 4 || D(p, b.X, b.Z) > 12) continue;
                if (Etat.Passes.Add(b.Id)) ici.Add(b.Nom);
            }
            // Tu y es : la cible « butin » choisie à la main n'a plus lieu d'être.
            var c = Etat.Cible;
            if (c != null && !c.Auto && c.Type == "butin" && Etat.Passes.Contains(c.Id)) Etat.Cible = null;
        }
        return ici;
    }

    static bool Pareil(CibleInfo a, CibleInfo b)
    {
        if (a == null || b == null) return a == b;
        return a.Type == b.Type && a.Id == b.Id && Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Z - b.Z) < 0.01 && a.Auto == b.Auto;
    }

    /// <summary>Refait le trajet conseillé, et le choix du guide automatique (la première étape du trajet).
    /// Une cible choisie à la main n'est jamais remplacée. Renvoie true si quelque chose a changé.</summary>
    public static bool Recalculer() => Recalculer(out _, true);

    /// <summary>Le même calcul. Avec parler = false, la phrase « Quête prête à rendre » n'est pas dite ici : elle est rendue
    /// à l'appelant, qui la met dans sa propre annonce. Deux phrases dites coup sur coup se coupent : la première n'était jamais entendue.</summary>
    public static bool Recalculer(out string aRendre, bool parler)
    {
        string dire;
        bool change;
        lock (Etat.Verrou)
        {
            dire = Conseil.NouvellesARendre();
            var p = Etat.Position;
            bool place = Etat.RaidEnCours && p != null && p.Carte != null && Etat.Debut != null && p.T >= Etat.Debut.Value.AddSeconds(-5) && Donnees.MemeCarte(p.Carte, Etat.CarteId);
            var tr = place ? Calculer(p) : null;
            change = (Etat.Trajet?.Sig ?? "") != (tr?.Sig ?? "");
            Etat.Trajet = tr;
            var c = Etat.Cible;
            if (c == null || c.Auto)
            {
                CibleInfo n = null;
                if (Program.Cfg.Guide && tr != null && tr.Etapes.Count > 0)
                {
                    var e = tr.Etapes[0];
                    n = new CibleInfo { Type = e.Type, Id = e.Id, Nom = e.Nom, Obj = e.Obj, X = e.X, Y = e.Y, Z = e.Z, AY = true, Auto = true };
                }
                if (!Pareil(c, n)) { Etat.Cible = n; change = true; }
            }
        }
        aRendre = dire;
        if (dire != null) { if (parler) Voix.Dire(dire); lock (Etat.Verrou) { Etat.LectureT = DateTime.Now; Etat.LectureTexte = "🎁 " + dire; } change = true; }
        return change;
    }
}
