namespace BarakTracker;

/// <summary>
/// Lit les journaux que le jeu écrit lui-même (jeu officiel et SPT) : quêtes prises ou finies, carte qui charge,
/// début et fin du raid, mode de jeu. Lecture seule : rien ici n'écrit dans les dossiers du jeu.
/// </summary>
public static class JournauxJeu
{
    /// <summary>Pour les essais : dossier de journaux imposé (--journaux), à traiter comme celui de SPT si SptForce.</summary>
    public static string Force;
    public static bool SptForce;

    /// <summary>Levé après le premier passage : les autres boucles savent alors si un raid est en cours.</summary>
    public static readonly ManualResetEventSlim Lus = new(false);

    static readonly Regex ReQuete = new("\"templateId\":\\s*\"([0-9a-f]{24}) (description|successMessageText|failMessageText)\"", RegexOptions.Compiled);
    static readonly Regex ReBloc = new(@"(?m)^(?=\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)", RegexOptions.Compiled);

    /// <summary>Ce que les journaux disent du dernier raid.</summary>
    class RaidLu
    {
        public string Mode, Scene;
        public DateTime? Debut, Fin, HeureScene, HeureMode;
        public bool Charge;
    }

    // ---------- Fichiers ----------
    static string LireTout(string fichier)
    {
        using var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    static long Taille(string fichier)
    {
        try { using var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return fs.Length; }
        catch { return 0; }
    }

    static DateTime DernierEcrit(string dossier)
    {
        try { return Directory.GetFiles(dossier).Select(File.GetLastWriteTime).DefaultIfEmpty(Directory.GetCreationTime(dossier)).Max(); }
        catch { return DateTime.MinValue; }
    }

    static List<string> Fichiers(string dossier, string motif)
    {
        try { return Directory.GetFiles(dossier, motif).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(); }
        catch { return new List<string>(); }
    }

    /// <summary>Les dossiers de journaux connus : le jeu officiel (Steam ou lanceur BSG), et SPT (rangé à part).</summary>
    static List<(string chemin, bool spt)> Racines()
    {
        var l = new List<(string chemin, bool spt)>();
        void Aj(string c, bool spt)
        {
            if (string.IsNullOrWhiteSpace(c) || !Directory.Exists(c)) return;
            if (!l.Any(x => string.Equals(x.chemin, c, StringComparison.OrdinalIgnoreCase))) l.Add((c, spt));
        }
        if (!string.IsNullOrEmpty(Force)) { Aj(Force, SptForce); return l; }
        if (Installation.DisquesForce != null)
        {
            // Essai de la recherche de SPT : seulement ce qui est trouvé dans les dossiers d'essai.
            foreach (var d in Installation.DossiersSpt()) Aj(Path.Combine(d, "Logs"), true);
            return l;
        }
        Aj(Program.Cfg.DossierJournaux, false);
        foreach (var d in Installation.DossiersJeuOfficiel()) Aj(Path.Combine(d, "Logs"), false);
        Aj(Program.Cfg.DossierJournauxSpt, true);
        // SPT ne s'inscrit nulle part dans Windows : sans dossier imposé, il est cherché sur les disques.
        if (string.IsNullOrWhiteSpace(Program.Cfg.DossierJournauxSpt))
            foreach (var d in Installation.DossiersSpt()) Aj(Path.Combine(d, "Logs"), true);
        return l;
    }

    static bool Heure(string ligne, out DateTime t)
    {
        t = default;
        if (ligne.Length < 19) return false;
        if (ligne.Length >= 23 && DateTime.TryParseExact(ligne.Substring(0, 23), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return true;
        return DateTime.TryParseExact(ligne.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
    }

    // ---------- Boucle ----------
    public static void Boucle()
    {
        bool historique = false; long signature = -1;
        while (true)
        {
            Sante.Battement("journaux du jeu");
            try
            {
                var racines = Racines();
                bool change = false;
                if (racines.Count == 0) Etat.InfoJournaux = "Journaux du jeu introuvables";
                else
                {
                    // Au démarrage : tout l'historique, du plus vieux au plus récent, pour retrouver tes quêtes.
                    if (!historique)
                    {
                        foreach (var r in racines)
                            foreach (var d in Directory.GetDirectories(r.chemin).OrderBy(DernierEcrit)) change |= LireQuetes(d, r.spt);
                        historique = true;
                    }
                    var (dernier, spt) = DossierDuJeuLance(racines);
                    if (dernier != null)
                    {
                        // On ne relit que si un des fichiers qui nous servent a grossi (le jeu en écrit d'autres sans arrêt).
                        long sig = dernier.GetHashCode();
                        foreach (var f in Fichiers(dernier, "*application*.log").Concat(Fichiers(dernier, "*notifications*.log"))) sig = sig * 31 + Taille(f);
                        if (sig != signature)
                        {
                            signature = sig;
                            change |= LireQuetes(dernier, spt);
                            change |= AppliquerRaid(LireRaid(dernier, spt));
                        }
                        Etat.InfoJournaux = "Journaux lus (" + (spt ? "SPT" : "jeu officiel") + ") : " + Path.GetFileName(dernier);
                    }
                    else Etat.InfoJournaux = "Aucun journal pour l'instant";
                    change |= FermerRaidTropLong();
                }
                try { change |= ProfilSpt.Lire(); } catch (Exception ex) { Etat.InfoProfil = "Profil SPT illisible : " + ex.Message; }
                change |= AnnoncerQuetes(historique);
                if (change) { Guide.Recalculer(); Etat.Publier(true); }
            }
            catch (Exception ex) { Etat.InfoJournaux = "Erreur de lecture : " + ex.Message; Journal.Erreur("journaux du jeu", ex); }
            // Le mode du jeu est connu (ou il n'y a pas de journaux) : les quêtes et les cartes de ce mode peuvent être chargées.
            Etat.ModeConnu = true; Donnees.SuivreMode();
            Lus.Set();
            Thread.Sleep(1000);
        }
    }

    /// <summary>On suit le jeu lancé en dernier : le dossier de journaux le plus récent.</summary>
    static (string dossier, bool spt) DossierDuJeuLance(List<(string chemin, bool spt)> racines)
    {
        string dernier = null; bool spt = false; DateTime quand = DateTime.MinValue;
        foreach (var r in racines)
            foreach (var d in new DirectoryInfo(r.chemin).EnumerateDirectories())
            {
                var t = d.CreationTime;   // la date arrive avec la liste : pas une question de plus au disque par dossier
                if (t > quand) { quand = t; dernier = Path.Combine(r.chemin, d.Name); spt = r.spt; }
            }
        return (dernier, spt);
    }

    /// <summary>Quêtes que le jeu vient de noter (prise, finie) : on le dit, avec ce que ça débloque.</summary>
    static bool AnnoncerQuetes(bool historiqueLu)
    {
        List<(string id, string statut)> neuves;
        lock (Etat.Verrou) { neuves = Etat.Nouvelles.ToList(); Etat.Nouvelles.Clear(); }
        if (neuves.Count == 0 || !historiqueLu) return false;
        var phrases = neuves.Select(x => Conseil.PhraseQuete(x.id, x.statut)).Where(x => x != null).Distinct().Take(3).ToList();
        if (phrases.Count == 0) return false;
        string texte = string.Join(" ", phrases);
        lock (Etat.Verrou) { Etat.LectureT = DateTime.Now; Etat.LectureTexte = "📜 " + texte; }
        Voix.Dire(texte);
        return true;
    }

    // ---------- Quêtes ----------
    /// <summary>Le mode de jeu à chaque moment de la session (le jeu l'écrit quand on choisit PvE ou PvP).</summary>
    static List<(DateTime t, string mode)> Modes(string dossier)
    {
        var l = new List<(DateTime, string)>();
        foreach (var f in Fichiers(dossier, "*application*.log"))
        {
            string txt; try { txt = LireTout(f); } catch { continue; }
            foreach (var ligne in txt.Split('\n'))
            {
                int i = ligne.IndexOf("Session mode: ", StringComparison.Ordinal);
                if (i >= 0 && Heure(ligne, out var t)) l.Add((t, ligne.Substring(i + 14).Trim()));
            }
        }
        return l;
    }

    static bool LireQuetes(string dossier, bool spt)
    {
        bool change = false;
        var notifs = Fichiers(dossier, "*notifications*.log");
        if (notifs.Count == 0) return false;
        var modes = spt ? new List<(DateTime t, string mode)> { (DateTime.MinValue, "SPT") } : Modes(dossier);
        foreach (var f in notifs)
        {
            string txt; try { txt = LireTout(f); } catch { continue; }
            foreach (var bloc in ReBloc.Split(txt))
            {
                if (!Heure(bloc, out var t)) continue;
                var m = ReQuete.Match(bloc);
                if (!m.Success) continue;
                string statut = m.Groups[2].Value == "description" ? "active" : m.Groups[2].Value == "successMessageText" ? "finie" : "echouee";
                string mode = "Pve";
                if (modes.Count > 0) { mode = modes[0].mode; foreach (var x in modes) if (x.t <= t) mode = x.mode; }
                change |= Etat.EvenementQuete(mode, m.Groups[1].Value, statut, t);
            }
        }
        return change;
    }

    // ---------- Raid ----------
    static RaidLu LireRaid(string dossier, bool spt)
    {
        var r = new RaidLu();
        foreach (var f in Fichiers(dossier, "*application*.log"))
        {
            string txt; try { txt = LireTout(f); } catch { continue; }
            foreach (var brut in txt.Split('\n'))
            {
                string ligne = brut.TrimEnd('\r');
                int i;
                if ((i = ligne.IndexOf("Session mode: ", StringComparison.Ordinal)) >= 0) { r.Mode = ligne.Substring(i + 14).Trim(); if (Heure(ligne, out var tm)) r.HeureMode = tm; }
                else if ((i = ligne.IndexOf("scene preset path:", StringComparison.Ordinal)) >= 0)
                {
                    string s = ligne.Substring(i + 18).Trim(); int sp = s.IndexOf(' '); if (sp > 0) s = s.Substring(0, sp);
                    r.Scene = s; r.Debut = null; r.Fin = null; r.Charge = true;
                    if (Heure(ligne, out var ts)) r.HeureScene = ts;
                }
                else if (ligne.Contains("|GameStarted:")) { if (Heure(ligne, out var td)) { r.Debut = td; r.Fin = null; r.Charge = false; } }
                else if (r.Debut != null && r.Fin == null && (ligne.Contains("Init: pstrGameVersion") || ligne.Contains("PrepareSelectedProfileLocally") || ligne.Contains("SelectProfile ProfileId")))
                { if (Heure(ligne, out var tf) && tf > r.Debut.Value.AddSeconds(5)) r.Fin = tf; }
                else if (r.Charge && r.Debut == null && (ligne.Contains("matching aborted") || ligne.Contains("matching cancelled") || ligne.Contains("Init: pstrGameVersion"))) r.Charge = false;
            }
        }
        // Un chargement qui dure plus de 12 minutes n'en est plus un.
        if (r.Charge && r.HeureScene != null && (DateTime.Now - r.HeureScene.Value).TotalMinutes > 12) r.Charge = false;
        if (spt) r.Mode = "SPT";
        return r;
    }

    /// <summary>Reporte dans l'état ce que les journaux disent du raid. Renvoie true si l'écran doit changer.</summary>
    static bool AppliquerRaid(RaidLu r)
    {
        string dire = null; bool sauverCfg = false, change = false;
        DateTime? debut = r.Debut, fin = r.Fin; bool charge = r.Charge;
        lock (Etat.Verrou)
        {
            if (r.Mode != null) Etat.ModeJeu = r.Mode;
            // Mode choisi à la main : il tient tant que le jeu n'a rien fait de nouveau.
            // Un raid, ou un changement de mode dans le jeu, et c'est le jeu qui décide.
            string choisi = Program.Cfg.ModeChoisi ?? "";
            if (choisi != "")
            {
                var tc = Program.Cfg.ModeChoisiT;
                if ((r.HeureMode != null && r.HeureMode > tc) || (debut != null && debut > tc) || (charge && r.HeureScene != null && r.HeureScene > tc))
                {
                    Journal.Ecrire("mode : retour au mode du jeu (" + Etat.NomMode(Etat.ModeJeu) + "), le jeu a bougé depuis ton choix");
                    Program.Cfg.ModeChoisi = choisi = ""; sauverCfg = true;
                }
            }
            string voulu = choisi != "" ? choisi : r.Mode;
            if (voulu != null && voulu != Etat.Mode) { Etat.Mode = voulu; change = true; }
            // Le raid commence à charger : on prépare le briefing (dit une seule fois).
            bool chargeNeuf = charge && !Etat.Chargement && r.HeureScene != null && (DateTime.Now - r.HeureScene.Value).TotalMinutes < 3;
            // Raid que le programme a déjà fermé à cause de l'heure : on ne le rouvre pas.
            if (fin == null && debut != null && debut == Etat.Debut && Etat.Fin != null) fin = Etat.Fin;
            string carte = r.Scene == null ? null : Donnees.Scenes.TryGetValue(r.Scene, out var cid) ? cid : "inconnue";
            bool nouveauRaid = debut != Etat.Debut || (carte != null && carte != Etat.CarteId && (charge || debut != null));
            if (carte != null && (charge || debut != null) && carte != Etat.CarteId) { Etat.CarteId = carte; change = true; }
            if (debut != Etat.Debut || fin != Etat.Fin || charge != Etat.Chargement)
            {
                if (nouveauRaid)
                {
                    Etat.Trace.Clear(); Etat.Position = null; Etat.Cible = null; Etat.Passes.Clear(); Etat.Trajet = null; Etat.Sorties = null;
                    Etat.TraceDebut = null; Etat.TraceFin = null;
                    Etat.AlerteTexte = null; Etat.AlerteT = null;
                    Annonces.NouveauRaid();
                    if (fin == null) Etat.ReprendreRaid(debut);
                    Bilan.Debut(fin == null ? debut : null);
                }
                if (debut != Etat.Debut && debut != null) Journal.Ecrire("raid : début à " + debut.Value.ToString("HH:mm:ss") + " sur " + (Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out var cj) ? cj.Nom : Etat.CarteId ?? "?") + " (mode " + Etat.Mode + ")" + (fin != null ? ", déjà fini à " + fin.Value.ToString("HH:mm:ss") : ""));
                else if (fin != Etat.Fin && fin != null) Journal.Ecrire("raid : fin à " + fin.Value.ToString("HH:mm:ss"));
                Etat.Debut = debut; Etat.Fin = fin; Etat.Chargement = charge; change = true;
            }
            if (chargeNeuf)
                try { dire = Briefing.Calculer(Etat.CarteId, Conseil.Json())?.Phrase(Etat.Pvp && Program.Cfg.VoixCourtePvp); } catch { }
        }
        if (sauverCfg) Program.Cfg.Sauver();
        if (dire != null) Voix.Dire(dire);
        return change;
    }

    /// <summary>Le jeu n'a pas noté la fin (plantage, journal coupé) : passé le temps de la carte, le programme ferme le raid.</summary>
    static bool FermerRaidTropLong()
    {
        lock (Etat.Verrou)
        {
            if (Etat.Debut == null || Etat.Fin != null) return false;
            int duree = Etat.CarteId != null && Donnees.Durees.TryGetValue(Etat.CarteId, out var c) ? c : 50;
            if (Etat.Mode == "SPT") duree += 20;   // en SPT les raids peuvent durer plus longtemps
            var limite = Etat.Debut.Value.AddMinutes(duree);
            if (DateTime.Now > limite.AddMinutes(3)) { Etat.Fin = limite; Journal.Ecrire("raid : fermé par le programme (temps de la carte dépassé)"); return true; }
            return false;
        }
    }
}
