namespace BarakTracker;

/// <summary>
/// Le chef d'orchestre : lance les trois boucles qui regardent ce que le jeu écrit (journaux, captures, horloge du raid)
/// et décide quoi faire quand une capture arrive ou quand le raid finit.
/// </summary>
public static class Suivi
{
    public static void Demarrer()
    {
        new Thread(JournauxJeu.Boucle) { IsBackground = true, Name = "journaux" }.Start();
        new Thread(Captures.Boucle) { IsBackground = true, Name = "captures" }.Start();
        new Thread(Annonces.Horloge) { IsBackground = true, Name = "horloge" }.Start();
    }

    /// <summary>Le jeu vient d'enregistrer une capture. Avec une position : on te place, on valide ce que ta position
    /// valide, le guide choisit la suite et la voix l'annonce. Sans position (menus) : on essaie d'y lire tes quêtes.</summary>
    public static void NouvelleCapture(string fichier, bool annoncer)
    {
        var p = Captures.Analyser(fichier);
        if (p == null && Captures.EstMenu(fichier)) { OublierNomInconnu(); Lecteur.Demander(fichier); return; }
        if (p == null)
        {
            // Un nom que le jeu ne donne pas d'habitude : on le dit (page et journal), une seule fois par nom.
            string nom = Path.GetFileName(fichier);
            if (Etat.DernierNomInconnu != nom) Journal.Ecrire("capture : nom pas compris : " + nom);
            Etat.DernierNomInconnu = nom; Etat.Publier(); return;
        }
        OublierNomInconnu();
        if (p.X == 0 && p.Y == 0 && p.Z == 0) return;
        lock (Etat.Verrou)
        {
            p.Carte = Etat.CarteId;
            Etat.Position = p;
            Etat.Trace.Add(new[] { p.X, p.Z });
            if (Etat.Trace.Count > 400) Etat.Trace.RemoveAt(0);
            // heures de la première et de la dernière capture du raid (pour mesurer ton rythme), quel que soit l'ordre d'arrivée
            if (Etat.TraceDebut == null || p.T < Etat.TraceDebut) Etat.TraceDebut = p.T;
            if (Etat.TraceFin == null || p.T > Etat.TraceFin) Etat.TraceFin = p.T;
            Etat.NbCaptures++;
        }
        // Ta position suffit à valider un objectif « va à tel endroit » ; puis le guide choisit la suite.
        var valides = Guide.ValiderVisites(p);
        var butins = Guide.ValiderButin(p);
        // « Quête prête à rendre » est dite dans la même annonce que la position : dite à part, la phrase suivante la coupait.
        Guide.Recalculer(out string aRendre, parler: false);
        string danger = AlerteDanger(p);
        Etat.Publier(valides.Count > 0 || butins.Count > 0);
        NoterCapture(p, valides, butins, danger);
        if (annoncer) Annonces.Position(p, valides, butins, danger, aRendre);
        else if (aRendre != null) Voix.Dire(aRendre);
        // Ta liste de sorties est peut-être sur cette image (touche O deux fois, puis capture) : on y regarde en arrière-plan.
        if (annoncer) LecteurSorties.Demander(fichier, p);
    }

    /// <summary>Une capture vient d'être comprise : l'avertissement « je ne comprends pas son nom » n'a plus lieu d'être.</summary>
    static void OublierNomInconnu()
    {
        if (Etat.DernierNomInconnu == "") return;
        Etat.DernierNomInconnu = ""; Etat.Publier();
    }

    /// <summary>Zone minée : dedans, tout près, ou sur le trait droit vers la cible.</summary>
    static string AlerteDanger(Pos p)
    {
        try
        {
            CibleInfo cible; lock (Etat.Verrou) cible = Etat.Cible;
            Donnees.Cartes.TryGetValue(p.Carte ?? "", out var carte);
            string danger = Dangers.Phrase(p, cible, carte);
            lock (Etat.Verrou) { Etat.AlerteTexte = danger == null ? null : "⚠️ " + danger; Etat.AlerteT = danger == null ? null : DateTime.Now; }
            return danger;
        }
        catch (Exception ex) { Journal.Erreur("alerte zone minée", ex); return null; }
    }

    /// <summary>Une ligne dans le journal du programme : où tu étais, et ce que le guide en a fait.</summary>
    static void NoterCapture(Pos p, List<string> valides, List<string> butins, string danger)
    {
        try
        {
            string suite;
            lock (Etat.Verrou)
            {
                var c = Etat.Cible; var tj = Etat.Trajet;
                suite = (c != null ? " ; cible : " + c.Nom + (c.Auto ? " (auto)" : " (choisie)") + " à " + Math.Round(Geo.Distance(c.X, c.Z, p.X, p.Z)) + " m" : " ; pas de cible")
                    + (tj != null ? " ; trajet : " + string.Join(" > ", tj.Etapes.Select(e => e.Nom)) + " (" + Math.Round(tj.Total) + " m)" + (tj.Laisses.Count > 0 ? " ; laissés : " + string.Join(", ", tj.Laisses) : "") : "");
            }
            Journal.Ecrire("capture : position (" + Math.Round(p.X, 1) + " ; " + Math.Round(p.Y, 1) + " ; " + Math.Round(p.Z, 1) + ")" + suite
                + (valides.Count > 0 ? " ; validé par la position : " + string.Join(", ", valides) : "")
                + (butins.Count > 0 ? " ; butin atteint : " + string.Join(", ", butins) : "")
                + (danger != null ? " ; alerte : " + danger : ""));
        }
        catch (Exception ex) { Journal.Erreur("note de capture", ex); }
    }

    /// <summary>Le raid vient de finir : on compte la sortie si ta dernière capture te plaçait à une sortie,
    /// puis on rappelle le seul geste qui met tout le reste à jour (une capture de la liste des quêtes).</summary>
    public static void FinDeRaid()
    {
        try
        {
            string mode; bool actives;
            lock (Etat.Verrou) { mode = Etat.Mode; actives = Etat.QuetesMode().Any(kv => kv.Value.S == "active"); }
            // En SPT le profil du jeu dit déjà tout : rien à deviner.
            if (mode == "SPT") { Bilan.Fin(null); Etat.Publier(true); return; }
            var sorties = Guide.ValiderSortie().Distinct().ToList();
            Bilan.Fin(Guide.SortieObjs);
            Journal.Ecrire("fin de raid : " + (sorties.Count > 0 ? "sortie comptée pour " + string.Join(", ", sorties) : "aucune sortie comptée"));
            // La sortie comptée peut finir une quête : les deux messages restent à l'écran, et la voix dit tout en une seule annonce.
            Guide.Recalculer(out string aRendre, parler: false);
            if (sorties.Count > 0)
                lock (Etat.Verrou) { Etat.LectureT = DateTime.Now; Etat.LectureTexte = "🚪 Sortie comptée pour " + string.Join(", ", sorties) + ". Si tu es mort avant de sortir, décoche-la." + (aRendre != null ? " 🎁 " + aRendre : ""); }
            Etat.Publier(true);
            if (actives || sorties.Count > 0) Annonces.FinDeRaid(sorties, actives, aRendre);
            else if (aRendre != null) Voix.Dire(aRendre);
        }
        catch (Exception ex) { Journal.Erreur("bilan de fin de raid", ex); }
    }
}
