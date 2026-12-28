namespace BarakTracker;

/// <summary>
/// « Tout est prêt ? » : le programme contrôle lui-même ce dont il a besoin (jeu trouvé, touche de capture, voix,
/// enregistrement des quêtes, place sur le disque…) et dit en clair quoi faire quand quelque chose manque.
/// Il ne fait que lire : rien ici ne change un réglage, ni dans le programme, ni dans le jeu.
/// (La touche de capture réglée toute seule, c'est ToucheCapture.ReglerToutSeul : ici on dit seulement ce qui a été fait.)
/// </summary>
public static class Verification
{
    /// <summary>Nombre de vrais problèmes au dernier contrôle (un point rouge s'affiche sur le bouton des réglages).</summary>
    public static volatile int Problemes;

    // La voix française de Windows, cherchée une seule fois ("" = aucune, null = impossible de le savoir).
    static readonly Lazy<string> voixFr = new(() =>
    {
        try
        {
            using var s = new System.Speech.Synthesis.SpeechSynthesizer();
            var fr = s.GetInstalledVoices().FirstOrDefault(x => x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName == "fr");
            return fr == null ? "" : fr.VoiceInfo.Name;
        }
        catch { return null; }
    });

    /// <summary>Le mode d'écran réglé dans le jeu de ce mode (0 = plein écran, 1 = sans bordure, autre = fenêtré), lu dans
    /// son fichier de réglages des graphismes, jamais écrit. SPT a son propre fichier. null = pas trouvé.</summary>
    static int? ModeEcranDuJeu(string mode)
    {
        try
        {
            string dossier = ToucheCapture.DossierReglages(mode);
            if (dossier == null) return null;
            string f = Path.Combine(dossier, "Graphics.ini");
            if (!File.Exists(f)) return null;
            string texte;
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs)) texte = sr.ReadToEnd();
            var m = Regex.Match(texte, "\"FullScreenMode\"\\s*:\\s*(\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : null;
        }
        catch { return null; }
    }

    /// <summary>Refait le contrôle en tâche de fond ; les pages sont prévenues si le nombre de problèmes change.</summary>
    public static void Rafraichir()
    {
        try
        {
            int avant = Problemes;
            Calculer();
            if (Problemes != avant) Etat.Publier();
        }
        catch (Exception ex) { Journal.Erreur("vérification", ex); }
    }

    public static JsonObject Calculer()
    {
        var lignes = new JsonArray();
        int problemes = 0, attentions = 0;
        void Ligne(string niveau, string titre, string detail, string faire)
        {
            var o = new JsonObject { ["n"] = niveau, ["t"] = titre, ["d"] = detail };
            if (faire != null) o["f"] = faire;
            lignes.Add(o);
            if (niveau == "probleme") problemes++; else if (niveau == "attention") attentions++;
        }
        void Ok(string titre, string detail) => Ligne("ok", titre, detail, null);
        void Attention(string titre, string detail, string faire) => Ligne("attention", titre, detail, faire);
        void Probleme(string titre, string detail, string faire) => Ligne("probleme", titre, detail, faire);

        string mode, infoJ, infoC, touche, reprise, erreurEcriture; bool toucheDefaut; DateTime? ecrit; (double v, int n) rythme;
        int quetes, cartes, nbBalles; string dateDonnees; DateTime? dateBalles;
        lock (Etat.Verrou)
        {
            nbBalles = Donnees.Balles.Balles.Count; dateBalles = Donnees.Balles.Date;
            mode = Etat.Mode; infoJ = Etat.InfoJournaux ?? ""; infoC = Etat.InfoCaptures ?? ""; touche = Etat.ToucheNom ?? ""; toucheDefaut = Etat.ToucheDefaut;
            reprise = Etat.InfoReprise ?? ""; erreurEcriture = Etat.ErreurEcriture ?? ""; ecrit = Etat.DerniereEcriture; rythme = Rythme.Appris();
            quetes = Donnees.Quetes.Count; cartes = Donnees.Cartes.Count; dateDonnees = Donnees.DateDonnees ?? "";
        }
        bool spt = mode == "SPT"; var cfg = Program.Cfg;
        const string Quitter = "Quitte Tarkov Sentinel (icône près de l'horloge, clic droit, Quitter) puis relance-le.";

        // Le programme lui-même
        string depuis = "lancé " + (Sante.Lance.Date == DateTime.Today ? "aujourd'hui à " : "le " + Sante.Lance.ToString("dd/MM") + " à ") + Sante.Lance.ToString("HH:mm");
        if (Sante.ArretBrutal != "")
            Attention("Tarkov Sentinel " + Program.Version, "Il tourne, " + depuis + ". La fois d'avant (" + Sante.ArretBrutal + "), il s'était arrêté sans prévenir : plantage, coupure de courant ou arrêt forcé.",
                "Rien à faire : tes quêtes sont enregistrées au fur et à mesure. Si ça recommence, regarde le journal du programme.");
        else Ok("Tarkov Sentinel " + Program.Version, "Il tourne, " + depuis + ".");

        var retards = Sante.Retards();
        if (retards.Count > 0) Probleme("Surveillance du jeu", "Ne répond plus : " + string.Join(", ", retards.Select(r => r.nom + " (depuis " + Math.Round(r.secondes) + " s)")) + ".", Quitter);
        else Ok("Surveillance du jeu", "Les journaux du jeu, les captures et l'horloge du raid sont bien surveillés.");

        // Le jeu
        if (infoJ.StartsWith("Journaux du jeu introuvables")) Probleme("Le jeu", "Je ne trouve pas le dossier du jeu sur ce PC.", "Lance le jeu une fois, puis regarde ici de nouveau.");
        else if (infoJ.StartsWith("Erreur")) Probleme("Le jeu", infoJ, "Regarde le journal du programme (en bas des réglages).");
        else if (infoJ.StartsWith("Aucun journal") || infoJ.StartsWith("Recherche")) Attention("Le jeu", "Le jeu est trouvé, mais il n'a encore rien écrit.", "Lance le jeu.");
        else Ok("Le jeu", infoJ + ".");

        string dossier = Captures.Dossier();
        if (!Directory.Exists(dossier)) Attention("Dossier des captures", "Il n'existe pas encore : " + dossier, "Fais une capture dans le jeu" + (touche != "" ? " (touche " + touche + ")" : "") + " : le jeu crée le dossier tout seul.");
        else if (infoC.StartsWith("Erreur")) Probleme("Dossier des captures", infoC, "Regarde le journal du programme (en bas des réglages).");
        else Ok("Dossier des captures", dossier);

        // La touche de capture. SPT a ses propres réglages : une touche mise dans le jeu officiel n'y est pas.
        const string ReglerTouche = "Dans le jeu : Réglages, Commandes, « Capture d'écran ».";
        string regle = ToucheCapture.Regle;
        if (touche != "") Ok("Touche de capture", (spt ? "Dans SPT" : "Dans le jeu") + ", la capture est sur " + touche + "." + (regle != "" ? " " + regle + " Le fichier d'avant est gardé." : ""));
        else if (toucheDefaut && cfg.ReglerCapture && !Program.Test)
            Attention("Touche de capture", (spt ? "Dans SPT, seule" : "Seule") + " la touche d'origine (Impr. écran) est réglée : chez beaucoup de joueurs, le jeu l'ignore.",
                "Ferme le jeu : je mets F10 tout seul dans la minute, puis relance le jeu. (Ou règle-la toi-même : " + ReglerTouche + ")");
        else if (toucheDefaut)
            Attention("Touche de capture", (spt ? "Dans SPT, seule" : "Seule") + " la touche d'origine (Impr. écran) est réglée : chez beaucoup de joueurs, le jeu l'ignore.",
                (spt ? "SPT a ses propres réglages, à part du jeu officiel. " : "") + ReglerTouche + " Mets une autre touche (F10 par exemple), puis relance le jeu.");
        else if (spt) Attention("Touche de capture", "Je ne trouve pas les réglages de SPT, donc pas sa touche de capture.", "Lance SPT une fois : il crée ses réglages. La touche se règle ensuite là : " + ReglerTouche);
        else Attention("Touche de capture", "Je ne trouve pas la touche de capture dans les réglages du jeu.", ReglerTouche);

        int? ecran = ModeEcranDuJeu(mode);
        if (ecran == 0 && !string.IsNullOrEmpty(cfg.ToucheDevant)) Attention("Affichage du jeu", "Le jeu est réglé en plein écran : la carte ne peut pas passer devant lui.", "Dans le jeu : Réglages, Graphismes, Mode d'écran, « Sans bordure ».");
        else if (ecran != null) Ok("Affichage du jeu", ecran == 0 ? "Plein écran." : ecran == 1 ? "Sans bordure : la carte peut passer devant le jeu." : "Fenêtré : la carte peut passer devant le jeu.");

        // La carte devant le jeu
        string nomTouche = Devant.Touches.FirstOrDefault(t => t.Id.Equals(cfg.ToucheDevant ?? "", StringComparison.OrdinalIgnoreCase)).Nom ?? cfg.ToucheDevant;
        if (string.IsNullOrEmpty(cfg.ToucheDevant)) Ok("Carte devant le jeu", "Aucune touche choisie (elle se règle plus bas).");
        else if (Devant.Prise) Ok("Carte devant le jeu", "La touche " + nomTouche + " est réservée : elle fait passer la carte devant le jeu."
            + (Devant.Remplacee != "" ? " (" + Devant.Remplacee + " était déjà prise par un autre programme : j'ai mis " + nomTouche + " à la place.)" : ""));
        else if (Program.Test) Ok("Carte devant le jeu", "Touche " + nomTouche + " (pas réservée pendant un essai).");
        else Probleme("Carte devant le jeu", "La touche " + nomTouche + " est déjà prise par un autre programme.", "Choisis une autre touche dans les réglages, partie « Carte devant le jeu ».");

        // La voix
        if (!cfg.Voix) Ok("Voix", "Coupée (c'est ton choix dans les réglages).");
        else
        {
            string v = voixFr.Value;
            if (v == null) Attention("Voix", "Je n'arrive pas à interroger la voix de Windows.", "Si tu n'entends rien en raid : Windows, Paramètres, Heure et langue, Voix.");
            else if (v == "") Attention("Voix", "Aucune voix française n'est installée dans Windows : les phrases seraient lues avec un accent étranger.", "Windows : Paramètres, Heure et langue, Voix, Ajouter des voix, Français.");
            else Ok("Voix", "Voix française : " + v + ".");
        }

        // Les données du jeu (quêtes, cartes)
        if (quetes == 0 || cartes == 0) Probleme("Données du jeu", "Il manque les quêtes ou les cartes (" + quetes + " quêtes, " + cartes + " cartes).", "Réglages, partie Données : « Mettre à jour » (il faut Internet).");
        else if (DateTime.TryParseExact(dateDonnees, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd) && (DateTime.Today - dd).TotalDays > 45)
            Attention("Données du jeu", quetes + " quêtes et " + cartes + " cartes, du " + dateDonnees + " : elles ont plus de 45 jours.", "Après une mise à jour du jeu : Réglages, partie Données, « Mettre à jour ».");
        else Ok("Données du jeu", "Celles du " + Donnees.NomJeu(Donnees.Jeu) + " : " + quetes + " quêtes et " + cartes + " cartes, du " + dateDonnees + ".");
        // Le PvP n'a pas tout à fait les mêmes quêtes que le PvE (une trentaine en plus), ni les mêmes chances de boss.
        const string RefairePvp = "Réglages, partie Données : « Mettre à jour » (il faut Internet).";
        if (Etat.EstPvp(mode) && !Donnees.PvpLa)
            Attention("Données du PvP", "Elles ne sont pas encore sur ce PC : en PvP, je me sers de celles du PvE (il manque quelques quêtes, et les chances des boss ne sont pas les mêmes).", RefairePvp);
        else if (Etat.EstPvp(mode) && Donnees.PvpEnPanne)
            Attention("Données du PvP", "Le fichier est abîmé : en PvP, je me sers de celles du PvE en attendant (il manque quelques quêtes).", RefairePvp);

        // Les offres des marchands sur les balles (elles servent seulement à « Quelles balles acheter ? »)
        if (nbBalles == 0) Attention("Offres des marchands (balles)", "Elles ne sont pas encore sur ce PC.", "Bouton « Balles » en haut de la page, puis « Télécharger » (il faut Internet).");
        else if (dateBalles != null && (DateTime.Today - dateBalles.Value.Date).TotalDays > 45)
            Attention("Offres des marchands (balles)", nbBalles + " balles, du " + dateBalles.Value.ToString("dd/MM/yyyy") + " : elles ont plus de 45 jours, les prix ont pu changer.", "Bouton « Balles » en haut de la page, puis « Mettre à jour les prix ».");
        else Ok("Offres des marchands (balles)", nbBalles + " balles" + (dateBalles != null ? ", du " + dateBalles.Value.ToString("dd/MM/yyyy") : "") + ".");

        // L'enregistrement de tes quêtes
        if (erreurEcriture != "") Probleme("Enregistrement de tes quêtes", "La dernière écriture a raté : " + erreurEcriture, "Vérifie qu'il reste de la place sur le disque. " + Quitter);
        else if (reprise != "") Attention("Enregistrement de tes quêtes", reprise, "Regarde si tes quêtes sont justes.");
        else Ok("Enregistrement de tes quêtes", (ecrit != null ? "Dernier enregistrement à " + ecrit.Value.ToString("HH:mm:ss") + ". " : "") + Sauvegardes.Info);

        long libre = Disque.Libre(Program.DossierDonnees);
        if (libre >= 0)
        {
            string texte = Captures.TexteTaille(libre) + " libres sur le disque " + Path.GetPathRoot(Path.GetFullPath(Program.DossierDonnees)) + ".";
            if (libre < 200L * 1048576) Probleme("Place sur le disque", texte + " C'est trop peu : le programme risque de ne plus pouvoir enregistrer.", "Fais de la place sur ce disque (vide la corbeille de Windows, par exemple).");
            else if (libre < 2048L * 1048576) Attention("Place sur le disque", texte + " Ça devient juste.", "Fais de la place sur ce disque (vide la corbeille de Windows, par exemple).");
            else Ok("Place sur le disque", texte);
        }

        // La vue téléphone
        if (!cfg.Telephone) Ok("Vue téléphone", "Coupée : seul ce PC voit la carte.");
        else if (Serveur.IpLocale() == null) Attention("Vue téléphone", "Activée, mais ce PC n'est relié à aucun réseau.", "Vérifie le Wi-Fi ou le câble du PC.");
        else Ok("Vue téléphone", "Activée, pour les appareils de la maison qui ont scanné le QR code.");

        // Ton rythme
        Ok("Ton rythme en raid", rythme.n >= 3
            ? "Environ " + Math.Round(rythme.v) + " mètres par minute, appris sur tes " + rythme.n + " derniers raids. Il sert à l'alerte « pars maintenant »."
            : "Pas encore appris : il faut 3 raids d'au moins 3 minutes avec 4 captures. En attendant, je compte " + Rythme.Defaut + " mètres par minute.");

        Problemes = problemes;
        return new JsonObject
        {
            ["niveau"] = problemes > 0 ? "probleme" : attentions > 0 ? "attention" : "ok",
            ["problemes"] = problemes, ["attentions"] = attentions, ["version"] = Program.Version, ["lignes"] = lignes
        };
    }
}
