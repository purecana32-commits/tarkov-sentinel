namespace BarakTracker;

/// <summary>Une ligne de ta liste de sorties, telle qu'elle était écrite sur la capture.
/// Ids = les sorties de la carte qui portent ce nom (vide = nom pas retrouvé) ; Doute = le jeu la marque « ??? » ;
/// Etiquette = la ligne commençait par « EXFIL 01 » ; Ecart = 0 quand le nom est lu sans faute.</summary>
public class LigneSortie
{
    public string Texte, Nom; public List<string> Ids = new(); public bool Doute, Etiquette; public double Ecart;
    public double Cx, Cy;
}

/// <summary>Ce qu'une capture faite en raid montrait de ta liste de sorties.</summary>
public class SortiesVues
{
    public List<LigneSortie> Lignes = new();
    /// <summary>La liste est bien sur l'image (et pas seulement un mot qui ressemble à un nom de sortie).</summary>
    public bool Vue;
    /// <summary>Nombre de lignes qui commencent par « EXFIL ».</summary>
    public int Etiquettes;
    /// <summary>Le temps restant écrit par le jeu, s'il a pu être lu (pour le journal).</summary>
    public string Horloge;
    public List<LigneSortie> Reconnues => Lignes.Where(l => l.Ids.Count > 0).ToList();
}

/// <summary>
/// Lit ta liste de sorties sur une capture faite en raid. Dans le jeu : appuie deux fois sur O (la liste s'affiche),
/// puis sur ta touche de capture pendant qu'elle est à l'écran. Le programme y cherche les noms des sorties de la carte.
/// On ne regarde qu'une image que le jeu a enregistrée lui-même : rien ici ne touche au jeu.
/// </summary>
public static class LecteurSorties
{
    // ---------- File d'attente : une lecture à la fois, en arrière-plan, pour ne jamais retarder ta position ----------
    static readonly List<(string fichier, Pos p)> attente = new();
    static bool actif, panneDite;

    public static void Demander(string fichier, Pos p)
    {
        if (fichier == null || p == null) return;
        lock (attente)
        {
            attente.Add((fichier, p));
            // Plusieurs captures d'affilée : seules les trois dernières comptent.
            while (attente.Count > 3) attente.RemoveAt(0);
            if (actif) return;
            actif = true;
        }
        Task.Run(Travailler);
    }

    static void Travailler()
    {
        while (true)
        {
            (string fichier, Pos p) x;
            lock (attente)
            {
                if (attente.Count == 0) { actif = false; return; }
                x = attente[0]; attente.RemoveAt(0);
            }
            try { Lire(x.fichier, x.p); }
            catch (Exception ex) { Journal.Erreur("lecture de la liste des sorties", ex); }
        }
    }

    // Où lire, du plus sûr au moins sûr : le quart en haut à droite agrandi deux fois (là où le jeu affiche la liste),
    // puis la moitié haute telle quelle, puis l'image entière réduite de moitié (au cas où la liste serait ailleurs).
    const string Zones = "0.5 0 0.5 0.5 2;0 0 1 0.5 1;0 0 1 1 0.5";
    // La première zone seule (là où le jeu affiche la liste) : la lecture légère, quand la liste du raid est déjà connue.
    const string ZoneListe = "0.5 0 0.5 0.5 2";

    static bool DansCeRaid(Pos p) => Etat.RaidEnCours && Etat.Debut != null && p.T >= Etat.Debut.Value.AddSeconds(-5);

    static void Lire(string fichier, Pos p)
    {
        CarteInfo carte; ListeSorties connue;
        lock (Etat.Verrou)
        {
            if (!DansCeRaid(p)) return;
            Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out carte);
            // Ta liste de ce raid est-elle déjà lue sur une capture, sans doute ni ligne inconnue ?
            var ls = Etat.Sorties;
            connue = ls != null && !ls.Main && ls.Ids.Count > 0 && (ls.Doute?.Count ?? 0) == 0 && (ls.PasReconnues?.Count ?? 0) == 0 ? ls : null;
        }
        if (carte == null || carte.Sorties.Count == 0) return;
        if (!File.Exists(fichier) || !Lecteur.Attendre(fichier)) return;
        if (connue != null)
        {
            // Oui : chaque capture de position ne mérite plus les trois lectures de l'image. On ne regarde que l'endroit où
            // le jeu affiche la liste. Rien, ou la même liste : terminé. Une liste différente : on relit tout, comme avant.
            var vite = Lecteur.OcrZones(fichier, ZoneListe, out int w1, out int h1, out _);
            if (vite == null) return;
            var ids = Reperer(vite, w1, h1, carte).Reconnues.SelectMany(l => l.Ids).ToHashSet();
            if (ids.Count == 0 || ids.SetEquals(connue.Ids)) return;
        }
        var lignes = Lecteur.OcrZones(fichier, Zones, out int w, out int h, out string erreur);
        if (lignes == null)
        {
            // La capture a pu partir entre-temps (fin du raid, ménage) : ce n'est pas une panne.
            // Une vraie panne de lecture est notée une seule fois, pour ne pas remplir le journal à chaque capture.
            if (File.Exists(fichier) && !panneDite) { panneDite = true; Journal.Ecrire("liste des sorties : capture de " + p.T.ToString("HH:mm:ss") + " pas lue (" + erreur + "). Je ne le redirai pas."); }
            return;
        }
        panneDite = false;
        Appliquer(Reperer(lignes, w, h, carte), lignes, h, p, carte);
    }

    // ---------- Reconnaître les noms ----------
    /// <summary>Forme de comparaison : sans accents ni signes, en minuscules, et les caractères que le lecteur de texte confond
    /// ramenés au même (o et 0 ; i, l et 1). Le zéro du jeu est barré : le lecteur de Windows le rend parfois « @ »
    /// (vu pour de vrai sur Douanes : « ZB-1@13 », « ZB-I@II »), on le remet donc en zéro.</summary>
    internal static string Canon(string s) => Lecteur.Norm((s ?? "").Replace('@', '0')).Replace('o', '0').Replace('i', '1').Replace('l', '1');
    static string Chiffres(string s) => new string((s ?? "").Replace('@', '0').Where(char.IsDigit).ToArray());
    static string Court(string t) { t = (t ?? "").Trim(); return t.Length <= 60 ? t : t.Substring(0, 59) + "…"; }

    /// <summary>Les façons dont le jeu peut écrire le nom d'une sortie : en français, en anglais quand les données le donnent, sans la parenthèse
    /// (« Voie ferrée (fusée détresse) » → « Voie ferrée »), ou seulement le code entre parenthèses (« … (ZB-1012) » → « ZB-1012 »).</summary>
    static List<(string c, string ch)> Variantes(SortieInfo s)
    {
        var l = new List<(string c, string ch)>();
        void Ajouter(string t)
        {
            string c = Canon(t);
            if (c.Length >= 2 && !l.Any(x => x.c == c)) l.Add((c, Chiffres(t)));
        }
        foreach (string t in new[] { s.Nom, s.NomDonnees })
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            // Le nom des données n'est gardé que s'il ressemble à un vrai nom (« RUAF Roadblock »), pas à un code (« ex_customs_pmc_zb1011 », « Exit2 »).
            if (!ReferenceEquals(t, s.Nom) && !Regex.IsMatch(t, @"^[A-Za-z0-9'.]+([ -][A-Za-z0-9'.]+)+$")) continue;
            Ajouter(t);
            string sans = Regex.Replace(t, @"\s*\([^)]*\)", "").Trim();
            if (sans != t) Ajouter(sans);
            foreach (Match m in Regex.Matches(t, @"\(([^)]*\d[^)]*)\)")) Ajouter(m.Groups[1].Value);
        }
        return l;
    }

    /// <summary>À quel point ce texte ressemble à ce nom : 0 = pareil, plus = moins sûr, null = ce n'est pas lui.</summary>
    static double? Ressemble(string canon, string chiffres, (string c, string ch) v)
    {
        if (canon == v.c) return 0;
        // Le nom est écrit dans la ligne, avec autre chose autour (une icône lue comme une lettre, un mot en plus).
        if (v.c.Length >= 6 && canon.Contains(v.c)) return 0.5 + (canon.Length - v.c.Length) * 0.01;
        // Une ou deux lettres mal lues. Jamais sur un chiffre : « ZB-1011 » et « ZB-1012 » sont deux sorties différentes.
        if (v.c.Length < 5 || chiffres != v.ch) return null;
        int max = Math.Max(1, v.c.Length / 7);
        if (Math.Abs(canon.Length - v.c.Length) > max) return null;
        int e = Lecteur.Ecart(canon, v.c);
        return e <= max ? e : null;
    }

    // « EXFIL01 Carrefour » : l'étiquette que le jeu met devant chaque sortie (lue parfois « EXFILO1 », « EXF1L 01 »…).
    // Après « EXFIL » : rien, un signe, ou le numéro (dont les chiffres sont parfois lus comme des lettres : « OI » pour « 01 »).
    static readonly Regex ReEtiquette = new(@"^\W{0,3}(?i:E[XK]F[I1L\|!][L1I\|!])(?:(?![A-Za-z])|(?=[OoIlDQ]{1,2}(?:\s|$)))\W{0,2}(?:([0-9OoIlDQ\|]{1,2})(?=\s|$))?\W*(.*)$", RegexOptions.Compiled);
    // Une étiquette écrite autrement (un mot, puis deux chiffres) : « SORTIE 02 Tunnel ». On ne s'en sert que si le nom qui suit est connu.
    static readonly Regex ReAutreEtiquette = new(@"^\W*\p{L}{3,14}\W{0,2}[0-9OoIl]{2}\s+(.{2,})$", RegexOptions.Compiled);

    /// <summary>Le numéro d'une étiquette (« 01 », lu parfois « O1 » ou « Ol »). 0 = pas de numéro lisible.</summary>
    static int Numero(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        string c = s.Replace('O', '0').Replace('o', '0').Replace('D', '0').Replace('Q', '0').Replace('I', '1').Replace('l', '1').Replace('|', '1');
        return int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
    }
    // Ce que le jeu écrit après le nom : « ??? » (pas sûre d'être ouverte), un minuteur, des tirets.
    static readonly Regex ReFin = new(@"[\s\|\[\(]*(?:(?:\?\s*)+(?:[:.]\s*(?:\?\s*)+)*|\d{1,2}\s*[:.]\s*\d{2}(?:\s*[:.]\s*\d{2})?|[-–—]{1,3}\s*:\s*[-–—]{1,3}(?:\s*:\s*[-–—]{1,3})?)[\s\|\]\)]*$", RegexOptions.Compiled);
    static readonly Regex ReHorloge = new(@"(?<!\d)(\d{1,2})\s*:\s*(\d{2})\s*:\s*(\d{2})(?!\d)", RegexOptions.Compiled);

    /// <summary>Enlève ce qui suit le nom (« ??? », minuteur). Renvoie true si le jeu avait mis des points d'interrogation.</summary>
    static bool Nettoyer(ref string texte)
    {
        bool doute = false;
        for (int i = 0; i < 3; i++)
        {
            var m = ReFin.Match(texte);
            if (!m.Success || m.Length == 0) break;
            if (m.Value.Contains('?')) doute = true;
            texte = texte.Substring(0, m.Index);
        }
        texte = texte.Trim(' ', '|', '-', '–', ':', '.', '[', ']');
        return doute;
    }

    /// <summary>Cherche la liste des sorties dans le texte lu sur l'image. Rien n'est changé ici : on dit seulement ce qu'on voit.</summary>
    public static SortiesVues Reperer(List<LigneOcr> lignes, int w, int h, CarteInfo carte)
    {
        var vues = new SortiesVues();
        if (lignes == null || carte == null) return vues;
        bool scav = Program.Cfg.Camp == "scav";
        var sorties = carte.Sorties.Select(s => (s, v: Variantes(s))).ToList();
        var prises = new HashSet<LigneOcr>();

        // 1. Les lignes qui commencent par l'étiquette « EXFIL 01 ». Si le nom a été lu à part, on le reprend sur la même hauteur.
        var brutes = new List<(LigneOcr l, string texte, bool etiquette, int numero)>();
        foreach (var l in lignes)
        {
            var m = ReEtiquette.Match(l.T ?? "");
            if (!m.Success) continue;
            prises.Add(l);
            string reste = m.Groups[2].Value.Trim();
            if (Lecteur.Norm(reste).Length < 2)
            {
                double haut = Math.Max(8, l.Y2 - l.Y1);
                var suite = lignes.Where(o => o != l && !prises.Contains(o) && !ReEtiquette.IsMatch(o.T ?? "") && Math.Abs(o.Cy - l.Cy) <= haut * 0.6 && o.X1 >= l.X1).OrderBy(o => o.X1).ToList();
                foreach (var o in suite) prises.Add(o);
                reste = string.Join(" ", suite.Select(o => o.T));
            }
            brutes.Add((l, reste, true, Numero(m.Groups[1].Value)));
            vues.Etiquettes++;
        }
        // 2. Les autres lignes : le nom d'une sortie peut y être seul (étiquette pas lue, ou écrite autrement).
        foreach (var l in lignes) if (!prises.Contains(l)) brutes.Add((l, l.T ?? "", false, 0));

        // Quelle sortie de la carte porte ce nom ? (aucune : la liste rendue est vide)
        (List<SortieInfo> qui, double ecart) Chercher(string texte)
        {
            string canon = Canon(texte), chiffres = Chiffres(texte);
            var personne = (new List<SortieInfo>(), 0.0);
            if (canon.Length < 2) return personne;
            var notes = new List<(SortieInfo s, double e)>();
            foreach (var (s, v) in sorties)
            {
                double? mieux = null;
                foreach (var x in v) { var r = Ressemble(canon, chiffres, x); if (r != null && (mieux == null || r < mieux)) mieux = r; }
                if (mieux != null) notes.Add((s, mieux.Value));
            }
            if (notes.Count == 0) return personne;
            double min = notes.Min(x => x.e);
            var egaux = notes.Where(x => x.e <= min + 1e-9).Select(x => x.s).ToList();
            // Même nom pour le PMC et pour le scav : les deux. Deux noms différents aussi proches : celui de ton camp, sinon on ne tranche pas.
            if (egaux.Select(s => Canon(s.Nom)).Distinct().Count() > 1)
            {
                var camp = egaux.Where(s => scav ? s.Faction != "pmc" : s.Faction != "scav").ToList();
                egaux = camp.Select(s => Canon(s.Nom)).Distinct().Count() == 1 ? camp : new List<SortieInfo>();
            }
            return (egaux, min);
        }

        var numeros = new HashSet<int>();
        foreach (var (l, texte0, etiquette0, numero) in brutes)
        {
            string texte = texte0; bool etiquette = etiquette0;
            bool doute = Nettoyer(ref texte);
            var (qui, ecart) = Chercher(texte);
            if (qui.Count == 0 && !etiquette)
            {
                // Une étiquette écrite autrement (« SORTIE 02 Tunnel ») : on réessaie avec ce qui suit le numéro.
                var ma = ReAutreEtiquette.Match(texte);
                if (ma.Success) { (qui, ecart) = Chercher(ma.Groups[1].Value); if (qui.Count > 0) { etiquette = true; vues.Etiquettes++; } }
            }
            var ligne = new LigneSortie { Texte = texte0.Trim(), Etiquette = etiquette, Doute = doute, Cx = l.Cx, Cy = l.Cy, Ecart = ecart };
            if (qui.Count > 0) { ligne.Ids = qui.Select(s => s.Id).ToList(); ligne.Nom = qui[0].Nom; }
            if (etiquette || ligne.Ids.Count > 0) vues.Lignes.Add(ligne);
            if (numero > 0) numeros.Add(numero);
            if (vues.Horloge == null && l.Cy < h * 0.5) { var mh = ReHorloge.Match(l.T ?? ""); if (mh.Success) vues.Horloge = mh.Groups[1].Value.PadLeft(2, '0') + ":" + mh.Groups[2].Value + ":" + mh.Groups[3].Value; }
        }
        // Les étiquettes sont numérotées (01, 02, 03…) : un numéro qui manque, c'est une ligne de la liste que je n'ai pas lue.
        if (numeros.Count > 0 && numeros.Max() <= 12)
            for (int n = 1; n < numeros.Max(); n++)
                if (!numeros.Contains(n)) vues.Lignes.Add(new LigneSortie { Texte = "ligne n° " + n + " (pas lue)", Etiquette = true });

        // 3. Est-ce bien la liste ? Oui avec une étiquette « EXFIL » et un nom, ou deux noms de sorties différents,
        //    ou un seul nom lu sans faute dans le coin en haut à droite (là où le jeu affiche la liste).
        var noms = vues.Reconnues.Select(x => Canon(x.Nom)).Distinct().Count();
        var seule = vues.Reconnues.FirstOrDefault();
        vues.Vue = (vues.Etiquettes >= 1 && noms >= 1) || noms >= 2
            || (noms == 1 && seule.Ecart == 0 && Canon(seule.Nom).Length >= 6 && seule.Cx > w * 0.45 && seule.Cy < h * 0.6);
        return vues;
    }

    // ---------- Ranger ce qu'on a lu ----------
    static void Appliquer(SortiesVues vues, List<LigneOcr> lignes, int h, Pos p, CarteInfo carte)
    {
        string heure = p.T.ToString("HH:mm:ss");
        if (!vues.Vue)
        {
            // Une trace dans le journal seulement s'il y avait du texte en haut de l'image : pour comprendre une lecture ratée.
            var haut = lignes.Where(l => l.Cy < h * 0.6 && (l.T ?? "").Trim().Length >= 4).Select(l => "« " + Court(l.T) + " »").Take(8).ToList();
            if (vues.Etiquettes > 0 || haut.Count >= 3)
                Journal.Ecrire("liste des sorties : pas reconnue sur la capture de " + heure + (vues.Etiquettes > 0 ? " (" + vues.Etiquettes + " ligne(s) EXFIL, aucun nom retrouvé)" : "") + " | texte lu : " + string.Join(" ; ", haut));
            if (vues.Etiquettes > 0)
            {
                lock (Etat.Verrou)
                {
                    if (!DansCeRaid(p)) return;
                    Etat.LectureT = DateTime.Now;
                    Etat.LectureTexte = "🚪 J'ai vu ta liste de sorties, mais je n'arrive pas à lire les noms. Refais la capture, ou coche tes sorties dans l'onglet Sorties.";
                }
                Etat.Publier();
                Voix.Dire("Je n'arrive pas à lire ta liste de sorties. Refais la capture.");
            }
            return;
        }

        var ids = new List<string>(); var doute = new List<string>(); var noms = new List<string>(); var nomsDoute = new List<string>();
        foreach (var l in vues.Reconnues)
        {
            if (!noms.Contains(l.Nom)) { noms.Add(l.Nom); if (l.Doute) nomsDoute.Add(l.Nom); }
            foreach (var id in l.Ids) if (!ids.Contains(id)) { ids.Add(id); if (l.Doute) doute.Add(id); }
        }
        // Une ligne de la liste dont je n'ai pas retrouvé la sortie : on le dit, pour que tu la coches toi-même.
        var pasReconnues = vues.Lignes.Where(l => l.Etiquette && l.Ids.Count == 0).Select(l => Lecteur.Norm(l.Texte).Length >= 2 ? Court(l.Texte) : "une ligne (nom pas lu)").ToList();
        var liste = new ListeSorties { T = p.T, Ids = ids, Doute = doute, PasReconnues = pasReconnues };
        bool change;
        lock (Etat.Verrou)
        {
            if (!DansCeRaid(p) || !Donnees.MemeCarte(carte.Id, Etat.CarteId)) return;
            var avant = Etat.Sorties;
            // Une capture plus récente a déjà été lue, ou tu as coché ta liste à la main après cette capture : on n'y touche pas.
            if (avant != null && avant.T > p.T) return;
            change = avant == null || avant.Main || !avant.Ids.ToHashSet().SetEquals(ids) || !avant.Doute.ToHashSet().SetEquals(doute);
            Etat.Sorties = liste;
            Etat.LectureT = DateTime.Now;
            Etat.LectureTexte = "🚪 J'ai lu " + (noms.Count > 1 ? noms.Count + " sorties" : "une sortie") + " dans ta liste : " + string.Join(", ", noms) + "."
                + (pasReconnues.Count > 0 ? " Une ligne pas reconnue : regarde l'onglet Sorties." : " S'il en manque une, coche-la dans l'onglet Sorties.");
        }
        Journal.Ecrire("liste des sorties lue sur la capture de " + heure + " : " + string.Join(", ", noms)
            + (nomsDoute.Count > 0 ? " ; marquées ??? : " + string.Join(", ", nomsDoute) : "")
            + (pasReconnues.Count > 0 ? " ; lignes pas reconnues : " + string.Join(" ; ", pasReconnues.Select(t => "« " + t + " »")) : "")
            + (vues.Etiquettes > 0 ? " ; " + vues.Etiquettes + " ligne(s) EXFIL" : " ; sans étiquette EXFIL")
            + (vues.Horloge != null ? " ; horloge du jeu : " + vues.Horloge : ""));
        Guide.Recalculer();
        Etat.Publier(true);
        if (change) Annonces.Sorties(noms, nomsDoute, pasReconnues.Count);
    }
}
