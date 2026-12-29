namespace BarakTracker;

/// <summary>
/// Ce que la voix dit pendant le raid : où aller après chaque capture, les alertes de temps, la fin du raid.
/// Chaque alerte n'est dite qu'une fois par raid.
/// </summary>
public static class Annonces
{
    // Clés des alertes déjà dites pendant ce raid (« 10 » = il reste 10 minutes, « partir », « cle:<objectif> »).
    static readonly HashSet<string> dites = new();
    const double MetresArrive = 12, MetresZone = 5, EcartEtage = 2.5;

    /// <summary>Nouveau raid : toutes les alertes pourront être redites.</summary>
    public static void NouveauRaid() { lock (dites) dites.Clear(); }
    static bool PasEncoreDit(string cle) { lock (dites) return dites.Add(cle); }

    static string Court(string t, int n) { t = (t ?? "").Trim(); return t.Length <= n ? t : t.Substring(0, n - 1).TrimEnd() + "…"; }

    /// <summary>Après une capture : danger, objectifs validés, repère le plus proche, puis où est ta cible.</summary>
    public static void Position(Pos p, List<string> valides, List<string> butins, string danger, string aRendre = null)
    {
        var sb = new StringBuilder();
        // En PvP (réglage « voix courte ») : seulement l'essentiel, pour ne pas couvrir le son du jeu.
        bool court = Etat.Pvp && Program.Cfg.VoixCourtePvp;
        if (danger != null) sb.Append(danger).Append(' ');
        CibleInfo cible; string carteId; DateTime? debut; bool enCours; (bool Sol, int Vertical, double? Bord) zone; ListeSorties liste; bool spt;
        lock (Etat.Verrou) { cible = Etat.Cible; carteId = Etat.CarteId; debut = Etat.Debut; enCours = Etat.RaidEnCours; zone = Guide.Zone(cible, p); liste = Etat.Sorties; spt = Etat.Mode == "SPT"; }
        Donnees.Cartes.TryGetValue(carteId ?? "", out var carte);
        // Tu vas vers une sortie choisie à la main qui n'est pas dans ta liste de ce raid : on le redit à chaque capture.
        if (HorsListe(cible, liste)) sb.Append("Attention : ").Append(cible.Nom).Append(" n'est pas dans ta liste de sorties. ");
        foreach (var n in valides) sb.Append("Objectif validé : ").Append(n).Append(". ");
        if (!string.IsNullOrEmpty(aRendre)) sb.Append(aRendre).Append(' ');
        if (butins != null && butins.Count > 0) sb.Append("Butin ici : ").Append(string.Join(", ", butins.Take(2))).Append(". Fouille. ");
        if (!court && carte != null && carte.Reperes.Count > 0)
        {
            var r = carte.Reperes.OrderBy(x => Geo.Distance(x.X, x.Z, p.X, p.Z)).First();
            if (Geo.Distance(r.X, r.Z, p.X, p.Z) < 180) sb.Append("Près de ").Append(r.Nom).Append(". ");
        }
        if (cible != null) sb.Append(VersCible(p, cible, court, zone)).Append(DireSecours(cible));
        else if (enCours) sb.Append("Choisis une sortie sur la carte. ");
        sb.Append(CleObligatoire(cible));
        // En SPT la durée d'un raid n'est pas celle du jeu officiel : on ne parle pas du temps qui reste.
        if (enCours && carte != null && debut != null && !spt)
        {
            double reste = carte.Duree - (DateTime.Now - debut.Value).TotalMinutes;
            if (reste > 0 && reste < 10) sb.Append("Il reste ").Append((int)Math.Ceiling(reste)).Append(" minutes.");
        }
        // Une fois par raid, tant que ta liste de sorties n'est pas connue : le rappel du geste (en dernier, pour ne rien couvrir).
        if (enCours && liste == null && carte != null && carte.Sorties.Count > 0 && PasEncoreDit("liste"))
            sb.Append(" Pense à ta liste de sorties : appuie deux fois sur O, puis sur ").Append(string.IsNullOrEmpty(Etat.ToucheNom) ? "ta touche de capture" : Etat.ToucheNom).Append('.');
        Voix.Dire(sb.ToString());
    }

    /// <summary>La cible est une sortie choisie à la main, et elle n'est pas dans ta liste de sorties de ce raid.</summary>
    public static bool HorsListe(CibleInfo cible, ListeSorties liste) =>
        cible != null && cible.Type == "sortie" && !cible.Auto && liste != null && liste.Ids.Count > 0 && !liste.Ids.Contains(cible.Id);

    /// <summary>Ta liste de sorties vient d'être lue sur ta capture : on la dit, puis on redit où aller
    /// (la sortie conseillée a pu changer, et cette phrase coupe celle d'avant).</summary>
    public static void Sorties(List<string> noms, List<string> pasSures, int pasReconnues)
    {
        var sb = new StringBuilder();
        bool court = Etat.Pvp && Program.Cfg.VoixCourtePvp;
        // Le nombre d'abord : tu viens de voir ta liste dans le jeu, tu entends tout de suite s'il en manque une.
        sb.Append(noms.Count > 1 ? "J'ai lu " + noms.Count + " sorties : " : "J'ai lu une sortie : ").Append(string.Join(", ", noms.Take(6))).Append(". ");
        if (pasSures.Count > 0 && !court) sb.Append(pasSures.Count > 1 ? "Pas sûres d'être ouvertes : " : "Pas sûre d'être ouverte : ").Append(string.Join(", ", pasSures.Take(3))).Append(". ");
        if (pasReconnues > 0) sb.Append(pasReconnues > 1 ? pasReconnues + " lignes pas reconnues. " : "Une ligne pas reconnue. ");
        Pos p; CibleInfo cible; ListeSorties liste; (bool Sol, int Vertical, double? Bord) zone;
        lock (Etat.Verrou) { p = Etat.Position; cible = Etat.Cible; liste = Etat.Sorties; zone = Guide.Zone(cible, p); }
        if (HorsListe(cible, liste)) sb.Append("Attention : ").Append(cible.Nom).Append(" n'est pas dans ta liste. ");
        if (p != null && cible != null) sb.Append(VersCible(p, cible, court, zone)).Append(DireSecours(cible));
        Voix.Dire(sb.ToString());
    }

    /// <summary>Tu vas vers une sortie : on dit laquelle est la sortie de secours (où aller si la tienne est fermée ou gardée).
    /// Une seule fois par raid pour chaque couple sortie + secours, pas à chaque capture.</summary>
    static string DireSecours(CibleInfo cible)
    {
        if (cible == null || cible.Type != "sortie") return "";
        (string De, SortieInfo Secours, double Metres)? sec;
        lock (Etat.Verrou) sec = Guide.Secours();
        if (sec == null || sec.Value.De != cible.Id || !PasEncoreDit("secours:" + cible.Id + ">" + sec.Value.Secours.Id)) return "";
        return "Sortie de secours : " + sec.Value.Secours.Nom + ". ";
    }

    /// <summary>« Objectif X, 60 mètres, devant à gauche », ou « tu es arrivé », ou « c'est juste au-dessus ».
    /// Quand l'objectif a une zone connue, c'est elle qui compte : la distance va jusqu'à son bord, et dedans on est arrivé.</summary>
    static string VersCible(Pos p, CibleInfo cible, bool court, (bool Sol, int Vertical, double? Bord) zone)
    {
        var sb = new StringBuilder();
        double dPoint = Geo.Distance(cible.X, cible.Z, p.X, p.Z), d = dPoint;
        if (zone.Bord != null) d = Math.Min(d, zone.Bord.Value);
        // Sans zone connue, on est « arrivé » à moins de 12 mètres du point. Avec une zone, on est plus exigeant :
        // il faut être dedans, ou à moins de 5 mètres de son bord (sinon on dit « arrivé » derrière un mur, deux pièces trop tôt).
        bool arrive = zone.Sol || d < (zone.Bord != null ? MetresZone : MetresArrive);
        bool autreEtage = zone.Sol ? zone.Vertical != 0 : cible.AY && Math.Abs(cible.Y - p.Y) > EcartEtage;
        bool plusHaut = zone.Sol ? zone.Vertical > 0 : cible.Y > p.Y;
        if (arrive && autreEtage)
            sb.Append(cible.Nom).Append(plusHaut ? " : c'est juste au-dessus de toi. Monte. " : " : c'est juste en dessous de toi. Descends. ");
        else if (arrive && cible.Type == "cle")
            sb.Append("Tu es à l'endroit où peut être : ").Append(cible.Nom).Append(". ").Append(court ? "" : Court(cible.Obj, 170) + " ");
        else if (arrive)
        {
            sb.Append(zone.Sol && dPoint >= MetresArrive ? "Tu es dans la zone : " : "Tu es arrivé : ").Append(cible.Nom).Append(". ");
            if (!court && cible.Type == "quete" && !string.IsNullOrEmpty(cible.Obj)) sb.Append(Court(cible.Obj, 120)).Append(". ");
        }
        else
        {
            int m = d < 100 ? (int)(Math.Round(d / 5) * 5) : (int)(Math.Round(d / 10) * 10);
            string dir = Geo.Direction(p, cible.X, cible.Z);
            sb.Append(cible.Type == "quete" ? "Objectif " : cible.Type == "butin" ? "Butin : " : cible.Type == "cle" ? "Pour chercher : " : cible.Type == "sortie" && cible.Auto ? "Sortie " : "").Append(cible.Nom).Append(", ").Append(m).Append(" mètres");
            if (dir.Length > 0) sb.Append(", ").Append(dir);
            sb.Append(". ");
            if (autreEtage && d < 60) sb.Append(plusHaut ? "C'est plus haut. " : "C'est plus bas. ");
        }
        return sb.ToString();
    }

    /// <summary>L'objectif est derrière une porte à clé et tu n'as pas dit si tu l'as : on le dit une fois par raid, pas à chaque capture.</summary>
    static string CleObligatoire(CibleInfo cible)
    {
        if (cible == null || cible.Type != "quete" || !Donnees.Objectifs.TryGetValue(cible.Id ?? "", out var obj) || obj.ClesIds.Count == 0) return "";
        int statut; lock (Etat.Verrou) statut = Etat.StatutCles(obj);
        if (statut != 0 || !PasEncoreDit("cle:" + obj.Id)) return "";
        return "Attention, clé obligatoire : " + string.Join(" et ", obj.Cles) + ". Si tu ne l'as pas, dis-le sur l'écran. ";
    }

    public static void FinDeRaid(List<string> sorties, bool quetesActives, string aRendre = null)
    {
        var sb = new StringBuilder("Raid fini. ");
        foreach (var n in sorties) sb.Append("Sortie comptée pour ").Append(n).Append(". ");
        if (!string.IsNullOrEmpty(aRendre)) sb.Append(aRendre).Append(' ');
        if (quetesActives) sb.Append("Pour mettre tes quêtes à jour : ouvre Personnage, puis Quêtes, et appuie sur ").Append(string.IsNullOrEmpty(Etat.ToucheNom) ? "ta touche de capture" : Etat.ToucheNom).Append('.');
        Voix.Dire(sb.ToString());
    }

    // ---------- Horloge du raid (une fois par seconde) ----------
    public static void Horloge()
    {
        DateTime dernierBip = DateTime.MinValue;
        while (true)
        {
            Thread.Sleep(1000);
            Sante.Battement("horloge du raid");
            try
            {
                DateTime? debut, derniere; string carteId; bool enCours, spt;
                lock (Etat.Verrou) { enCours = Etat.RaidEnCours; debut = Etat.Debut; derniere = Etat.Position?.T; carteId = Etat.CarteId; spt = Etat.Mode == "SPT"; }
                if (!enCours || debut == null) continue;
                var now = DateTime.Now;
                // Rappel : pas de capture depuis un moment, donc la carte ne sait plus où tu es.
                var reference = derniere != null && derniere > debut ? derniere.Value : debut.Value;
                int sec = Math.Max(20, Program.Cfg.BipSecondes);
                if ((now - reference).TotalSeconds >= sec && (now - dernierBip).TotalSeconds >= sec) { dernierBip = now; Voix.Bip(); }
                if (Donnees.Cartes.TryGetValue(carteId ?? "", out var carte))
                {
                    double reste = carte.Duree - (now - debut.Value).TotalMinutes;
                    // En SPT la durée d'un raid n'est pas celle du jeu officiel : pas d'annonce « il reste N minutes ».
                    foreach (int seuil in new[] { 10, 5, 2 })
                        if (!spt && reste <= seuil && reste > seuil - 1 && PasEncoreDit(seuil.ToString()))
                            Voix.Dire("Attention, il reste " + seuil + " minutes. Va vers ta sortie.");
                    AlerteDepart(carte, debut.Value, reste, now);
                }
                // Quand il reste peu de temps, le guide automatique passe de lui-même à la sortie.
                if (now.Second % 5 == 0 && Guide.Recalculer()) Etat.Publier();
            }
            catch (Exception ex) { Journal.Erreur("horloge du raid", ex); }
        }
    }

    /// <summary>Alerte de départ : ta sortie est loin et le temps file (d'après ta dernière capture).
    /// On compte ton rythme appris sur tes raids (au départ : 120 mètres par minute à vol d'oiseau), plus 2 minutes de marge.</summary>
    static void AlerteDepart(CarteInfo carte, DateTime debut, double reste, DateTime now)
    {
        Pos pos; CibleInfo cible; string mode; bool dejaDit; double vitesse;
        lock (Etat.Verrou) { pos = Etat.Position; cible = Etat.Cible; mode = Etat.Mode; vitesse = Rythme.VersLaSortie(); }
        lock (dites) dejaDit = dites.Contains("partir");
        if (mode == "SPT" || pos == null || pos.T <= debut || reste <= 0 || dejaDit) return;
        var sortie = cible != null && cible.Type == "sortie" ? carte.Sorties.FirstOrDefault(s => s.Id == cible.Id) : null;
        sortie ??= Guide.SortiesUtiles(carte).OrderBy(s => Geo.Distance(s.X, s.Z, pos.X, pos.Z)).FirstOrDefault();
        if (sortie == null) return;
        double d = Geo.Distance(sortie.X, sortie.Z, pos.X, pos.Z);
        if (d <= 150 || reste > d / vitesse + 2 || !PasEncoreDit("partir")) return;
        string texte = "Attention : ta sortie " + sortie.Nom + " est à " + (int)(Math.Round(d / 10) * 10) + " mètres et il reste " + (int)Math.Ceiling(reste) + " minutes. Pars maintenant.";
        lock (Etat.Verrou) { Etat.AlerteTexte = "⏱ " + texte; Etat.AlerteT = now; }
        Voix.Dire(texte); Etat.Publier();
    }
}
