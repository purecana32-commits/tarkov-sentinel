namespace BarakTracker;

public class Pos { public double X, Y, Z, Cap = double.NaN; public DateTime T; public string Carte; }

/// <summary>Où le guide t'emmène. Auto = choisi par le guide automatique (pas par toi). Obj = texte de l'objectif.</summary>
public class CibleInfo { public string Type, Id, Nom, Obj; public double X, Y, Z; public bool AY, Auto; }

/// <summary>Tout ce que l'écran affiche. Rien ici ne touche au jeu.</summary>
public static partial class Etat
{
    public static readonly object Verrou = new();
    public static string Mode = "Pve";
    /// <summary>Le mode que disent les journaux du jeu. Mode peut être choisi à la main (hors raid) pour regarder l'autre.</summary>
    public static string ModeJeu = "Pve";
    /// <summary>Les journaux du jeu ont été regardés au moins une fois : le mode affiché est le vrai.
    /// Avant, c'est « PvE » par défaut, et on ne change pas de données du jeu là-dessus.</summary>
    public static volatile bool ModeConnu;
    public static string NomMode(string m) => m == "Pve" ? "PvE" : m == "Regular" ? "PvP" : m == "PvpSeason" ? "PvP saison" : m ?? "?";
    /// <summary>Le jeu a deux modes contre de vrais joueurs : « Regular » (PvP) et « PvpSeason » (PvP saison).</summary>
    public static bool EstPvp(string m) => m == "Regular" || m == "PvpSeason";
    public static bool Pvp => EstPvp(Mode);
    /// <summary>Alerte du moment (zone minée, heure de partir) : affichée en rouge sur la carte pendant le raid.</summary>
    public static string AlerteTexte; public static DateTime? AlerteT;
    public static string CarteId;
    public static bool Chargement;
    public static DateTime? Debut, Fin;
    public static Pos Position;
    public static List<double[]> Trace = new();
    public static CibleInfo Cible;
    public static Sauvegarde S = new();
    public static string InfoJournaux = "Recherche des journaux du jeu…", InfoCaptures = "";
    public static string DernierNomInconnu = "";
    public static int NbCaptures;
    /// <summary>Touche de capture réglée dans le jeu (lue dans son fichier de réglages, jamais modifié).
    /// ToucheDefaut = seule la touche d'origine est réglée : chez beaucoup de joueurs le jeu l'ignore.</summary>
    public static string ToucheNom = "";
    public static bool ToucheDefaut;
    /// <summary>Lu dans le profil SPT (jamais écrit) : objectifs faits, compteurs, quêtes à rendre.</summary>
    public static HashSet<string> CochesAuto = new(), ARendre = new();
    public static Dictionary<string, int> CompteursAuto = new();
    public static string InfoProfil = "", InfoNettoyage = "";
    /// <summary>Lecture de la liste des quêtes sur une capture faite dans les menus du jeu.</summary>
    public static string InfoTaches = "", LectureTexte = "";
    public static DateTime? LectureT;
    /// <summary>Endroits que tu as passés avec « Passer » pendant ce raid.</summary>
    public static HashSet<string> Passes = new();
    /// <summary>Ta liste de sorties pour ce raid (celle du jeu, touche O deux fois) : lue sur ta capture, ou dite à la main.
    /// null = pas encore connue. Jamais modifiée sur place : on la remplace par une nouvelle.</summary>
    public static ListeSorties Sorties;
    /// <summary>Trajet conseillé pendant le raid (refait par Guide.Recalculer).</summary>
    public static TrajetInfo Trajet;
    /// <summary>Quêtes que le jeu vient de noter comme prises ou finies (lu dans les journaux), à annoncer.</summary>
    public static readonly List<(string id, string statut)> Nouvelles = new();
    static long version;
    static volatile bool aSauver;
    static string Fichier => Path.Combine(Program.DossierDonnees, "etat.json");

    public static bool RaidEnCours => Debut != null && Fin == null;

    public static Dictionary<string, QStat> QuetesMode()
    {
        if (!S.Quetes.TryGetValue(Mode, out var d)) S.Quetes[Mode] = d = new Dictionary<string, QStat>();
        return d;
    }

    /// <summary>Dit à l'écran si le fichier de quêtes a dû être repris d'une copie (il était abîmé au démarrage). Vide = non.</summary>
    public static string InfoReprise = "";
    /// <summary>Dernière écriture réussie de etat.json, et l'erreur de la dernière écriture ratée (vide = tout va bien).</summary>
    public static DateTime? DerniereEcriture;
    public static string ErreurEcriture = "";
    /// <summary>Heures de la première et de la dernière capture de ce raid : elles servent à mesurer ton rythme.</summary>
    public static DateTime? TraceDebut, TraceFin;

    public static void Charger()
    {
        try
        {
            S = Disque.Lire<Sauvegarde>(Fichier);
            // Pas de fichier mais une copie d'avant : le fichier a disparu en route, on reprend la copie. (Rien du tout : première fois.)
            if (S == null && File.Exists(Fichier + ".bak")) throw new FileNotFoundException("le fichier manque");
            S ??= new Sauvegarde();
        }
        catch (Exception ex) { S = Reprendre(ex); }
        S.Raids ??= new();
        S.Quetes ??= new(); S.Coches ??= new(); S.CochesMode ??= new(); S.Remises ??= new(); S.CompteursMode ??= new(); S.AvanceeMode ??= new(); S.HistoireMode ??= new(); S.RaidPasses ??= new();
        if (S.Coches.Count > 0)
        {
            if (!S.CochesMode.TryGetValue("Pve", out var anciennes)) S.CochesMode["Pve"] = anciennes = new HashSet<string>();
            anciennes.UnionWith(S.Coches); S.Coches.Clear(); aSauver = true;
        }
        // Repris d'une copie : on réécrit tout de suite un bon fichier, sans attendre.
        if (InfoReprise != "") Ecrire();
        // Ce qui change est écrit sur le disque au plus toutes les deux secondes.
        new Thread(() => { while (true) { Thread.Sleep(2000); if (aSauver) Ecrire(); } }) { IsBackground = true, Name = "sauvegarde" }.Start();
    }

    /// <summary>
    /// etat.json est abîmé (coupure de courant, disque plein…). On le met de côté sans l'effacer, puis on reprend la copie
    /// la plus récente qui se lit bien : celle de quelques secondes avant (etat.json.bak), sinon les copies des jours d'avant.
    /// </summary>
    static Sauvegarde Reprendre(Exception pourquoi)
    {
        string cote = "etat.illisible-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".json";
        // Le fichier abîmé est déplacé (pas effacé) : ainsi la prochaine écriture ne le range pas à la place de la bonne copie.
        try { if (File.Exists(Fichier)) File.Move(Fichier, Path.Combine(Program.DossierDonnees, cote), true); }
        catch { try { File.Copy(Fichier, Path.Combine(Program.DossierDonnees, cote), true); } catch { } }
        var candidats = new List<string> { Fichier + ".bak" };
        try { candidats.AddRange(Directory.GetFiles(Path.Combine(Program.DossierDonnees, "sauvegardes"), "etat-????-??-??.json").OrderByDescending(f => f)); } catch { }
        string quandAbime = DateTime.Now.ToString("dd/MM à HH:mm");
        foreach (var c in candidats)
        {
            try
            {
                var s = Disque.Lire<Sauvegarde>(c);
                if (s == null) continue;
                var date = File.GetLastWriteTime(c);
                InfoReprise = "Ton fichier de quêtes était abîmé au démarrage du " + quandAbime + ". Je l'ai repris depuis la copie du " + date.ToString("dd/MM à HH:mm")
                    + ". Si une quête manque, refais une capture de la liste des quêtes dans le jeu.";
                Journal.Ecrire("ATTENTION : etat.json illisible (" + pourquoi.Message + "). Repris depuis " + Path.GetFileName(c) + " du " + date.ToString("dd/MM/yyyy HH:mm:ss")
                    + ". Le fichier abîmé est gardé sous le nom " + cote + ".");
                aSauver = true;
                return s;
            }
            catch { /* cette copie-là ne se lit pas non plus : on essaie la suivante */ }
        }
        InfoReprise = "Ton fichier de quêtes était abîmé au démarrage du " + quandAbime + " et aucune copie ne se lisait : je suis reparti de zéro. Le fichier abîmé est gardé : donnees\\" + cote + ".";
        Journal.Ecrire("ATTENTION : etat.json illisible (" + pourquoi.Message + ") et aucune copie lisible : départ de zéro. Le fichier abîmé est gardé sous le nom " + cote + ".");
        return new Sauvegarde();
    }

    static readonly JsonSerializerOptions Lisible = new() { WriteIndented = true };
    static readonly object ecriture = new();

    /// <summary>Écrit etat.json : à côté d'abord, puis remplace, pour ne jamais laisser un fichier à moitié écrit ;
    /// la version d'avant reste dans etat.json.bak. Si l'écriture rate, elle sera retentée au tour suivant.</summary>
    static void Ecrire()
    {
        lock (ecriture)
        {
            aSauver = false;
            try
            {
                string j; lock (Verrou) j = JsonSerializer.Serialize(S, Lisible);
                Disque.Ecrire(Fichier, j);
                DerniereEcriture = DateTime.Now; ErreurEcriture = "";
            }
            catch (Exception ex) { aSauver = true; ErreurEcriture = ex.Message; Journal.Erreur("écriture de etat.json", ex); }
        }
    }

    /// <summary>Le programme va se fermer : on écrit tout de suite ce qui attendait.</summary>
    public static void SauverMaintenant() { if (aSauver) Ecrire(); }

    /// <summary>Pendant un raid : garde la cible choisie à la main et les endroits passés dans le fichier d'état. À appeler sous le verrou.</summary>
    static bool MemoriserRaid()
    {
        if (!RaidEnCours) return false;
        var c = Cible != null && !Cible.Auto ? Cible : null;
        var s = S.RaidCible;
        bool pareil = S.RaidDebut == Debut && (S.RaidPasses ?? new()).Count == Passes.Count && Passes.All(S.RaidPasses.Contains)
            && (c == null) == (s == null) && (c == null || (c.Type == s.Type && c.Id == s.Id && c.X == s.X && c.Z == s.Z))
            && ReferenceEquals(S.RaidSorties, Sorties);
        if (pareil) return false;
        S.RaidDebut = Debut; S.RaidPasses = Passes.ToList(); S.RaidSorties = Sorties;
        S.RaidCible = c == null ? null : new CibleSauvee { Type = c.Type, Id = c.Id, Nom = c.Nom, Obj = c.Obj, X = c.X, Y = c.Y, Z = c.Z, AY = c.AY };
        return true;
    }

    /// <summary>Le programme redémarre en plein raid : on reprend la cible choisie à la main, les endroits passés et ta liste de sorties. À appeler sous le verrou.</summary>
    public static void ReprendreRaid(DateTime? debut)
    {
        if (debut == null || S.RaidDebut == null || Math.Abs((S.RaidDebut.Value - debut.Value).TotalSeconds) > 1) return;
        Passes = new HashSet<string>(S.RaidPasses ?? new());
        var ls = S.RaidSorties;
        if (ls != null && ls.Ids != null && ls.Ids.Count > 0) { ls.Doute ??= new(); ls.PasReconnues ??= new(); Sorties = ls; }
        var s = S.RaidCible;
        if (s != null && s.Id != null) Cible = new CibleInfo { Type = s.Type, Id = s.Id, Nom = s.Nom, Obj = s.Obj, X = s.X, Y = s.Y, Z = s.Z, AY = s.AY };
    }

    /// <summary>Une capture vient du jeu : si tu avais choisi un autre mode à la main avant elle, on revient au mode du jeu,
    /// pour ne pas ranger tes quêtes PvE dans le PvP (ou l'inverse).</summary>
    public static void RevenirAuModeDuJeu(DateTime tCapture)
    {
        lock (Verrou)
        {
            string choisi = Program.Cfg.ModeChoisi ?? "";
            if (choisi == "" || choisi == ModeJeu || tCapture <= Program.Cfg.ModeChoisiT) return;
            Program.Cfg.ModeChoisi = ""; Mode = ModeJeu;
            Journal.Ecrire("mode : retour au mode du jeu (" + NomMode(ModeJeu) + "), une capture du jeu est arrivée après ton choix");
        }
        Program.Cfg.Sauver(); Guide.Recalculer(); Publier(true);
    }

    /// <summary>Quelque chose a changé : toutes les pages ouvertes reçoivent le nouvel état (sauver = l'écrire aussi sur le disque).
    /// Sous le verrou du début à la fin, pour que deux changements à la suite arrivent dans le bon ordre.
    /// Si aucune page n'est ouverte, on ne calcule rien : la prochaine qui s'ouvre demandera l'état.</summary>
    public static void Publier(bool sauver = false)
    {
        // Passé du PvE au PvP (ou l'inverse) : les quêtes et les cartes de l'autre mode sont chargées à part, sans rien bloquer.
        Donnees.SuivreMode();
        lock (Verrou)
        {
            version++;
            if (MemoriserRaid() || sauver) aSauver = true;
            if (!Flux.Personne) Flux.Diffuser(Json());
        }
    }

    public static bool EvenementQuete(string mode, string id, string statut, DateTime t)
    {
        lock (Verrou)
        {
            if (S.Remises.TryGetValue(mode, out var depuis) && t < depuis) return false;
            if (!S.Quetes.TryGetValue(mode, out var d)) S.Quetes[mode] = d = new Dictionary<string, QStat>();
            if (d.TryGetValue(id, out var st) && (st.T > t || (st.T == t && st.S == statut))) return false;
            // Une quête déjà finie qui recommence : le personnage a été remis à zéro (nouveau wipe).
            // (Seulement si c'est le jeu qui l'avait notée finie : une quête que tu as marquée finie à la main ne remet rien à zéro.)
            if (st != null && st.S == "finie" && !st.M && statut == "active")
            {
                string nomQ = Donnees.Quetes.TryGetValue(id, out var qw) ? qw.Nom : id;
                // Vieux wipe retrouvé en relisant d'anciens journaux : on ne touche ni à tes clés ni à ton niveau d'aujourd'hui.
                RemiseAZero(mode, t.AddSeconds(-1), complet: (DateTime.Now - t).TotalHours < 48, "vu dans le jeu : la quête « " + nomQ + " », déjà finie, recommence");
                if (!S.Quetes.TryGetValue(mode, out d)) S.Quetes[mode] = d = new Dictionary<string, QStat>();
            }
            d[id] = new QStat { S = statut, T = t };
            // Ça vient d'arriver dans le jeu (pas une vieille ligne relue au démarrage) : on l'annoncera.
            if (mode == Mode && (DateTime.Now - t).TotalMinutes < 3 && t <= DateTime.Now.AddMinutes(1))
            {
                Nouvelles.Add((id, statut));
                Journal.Ecrire("journal du jeu : quête " + (Donnees.Quetes.TryGetValue(id, out var qn) ? qn.Nom : id) + " -> " + statut);
            }
            return true;
        }
    }

    public static HashSet<string> CochesDuMode()
    {
        if (!S.CochesMode.TryGetValue(Mode, out var d)) S.CochesMode[Mode] = d = new HashSet<string>();
        return d;
    }

    public static Dictionary<string, int> CompteursDuMode()
    {
        if (!S.CompteursMode.TryGetValue(Mode, out var d)) S.CompteursMode[Mode] = d = new Dictionary<string, int>();
        return d;
    }

    public static Dictionary<string, bool> ClesDuMode()
    {
        S.ClesMode ??= new();
        if (!S.ClesMode.TryGetValue(Mode, out var d)) S.ClesMode[Mode] = d = new Dictionary<string, bool>();
        return d;
    }

    /// <summary>Les clés qu'un objectif demande : 1 = tu les as (ou il n'en faut pas), -1 = tu as dit qu'il t'en manque une, 0 = tu ne l'as pas dit.
    /// À appeler sous le verrou.</summary>
    /// <summary>Un groupe de clés (« une de celles-ci suffit ») : 1 = tu as dit en avoir une, -1 = tu as dit n'en avoir aucune, 0 = tu n'as pas tout dit.</summary>
    public static int StatutGroupe(string[] groupe)
    {
        var d = ClesDuMode();
        return groupe.Any(k => d.TryGetValue(k, out var a) && a) ? 1 : groupe.All(k => d.TryGetValue(k, out var a) && !a) ? -1 : 0;
    }

    public static int StatutCles(ObjInfo o)
    {
        if (o == null || o.ClesIds.Count == 0) return 1;
        int r = 1;
        foreach (var g in o.ClesIds)
        {
            int sg = StatutGroupe(g);
            if (sg < 0) return -1;
            if (sg == 0) r = 0;
        }
        return r;
    }

    /// <summary>Tu viens de changer un objectif à la main (ou une capture l'a validé) : le pourcentage lu
    /// avant sur la liste du jeu ne vaut plus pour cette quête. À appeler sous le verrou.</summary>
    public static void OublierAvancee(string objectif)
    {
        if (!S.AvanceeMode.TryGetValue(Mode, out var am) || am.Count == 0) return;
        foreach (var id in am.Keys.ToList())
            if (Donnees.Quetes.TryGetValue(id, out var q) && q.Objectifs.Any(o => o.Id == objectif)) am.Remove(id);
    }

    /// <summary>Objectif fait : coché par toi, ou validé par le jeu (profil SPT).</summary>
    public static bool EstCoche(string id) => CochesDuMode().Contains(id) || (Mode == "SPT" && CochesAuto.Contains(id));

    /// <summary>Nouveau wipe : on oublie les quêtes et les cases cochées de ce mode d'avant cette date.</summary>
    /// <summary>
    /// Nouveau wipe pour un mode de jeu : ses quêtes, cases cochées, compteurs, avancée et chapitres repartent de zéro.
    /// « complet » : aussi les clés que tu as dit avoir, et ton niveau (retour au niveau 1).
    /// Une copie de secours de etat.json est rangée dans donnees\sauvegardes juste avant.
    /// </summary>
    public static bool RemiseAZero(string mode, DateTime t, bool complet, string pourquoi)
    {
        lock (Verrou)
        {
            if (S.Remises.TryGetValue(mode, out var r) && r >= t) return false;
            Sauvegardes.CopieAvant("wipe", JsonSerializer.Serialize(S, Lisible));
            Journal.Ecrire("nouveau wipe, mode " + NomMode(mode) + " (" + pourquoi + ") : quêtes, cases et compteurs remis à zéro"
                + (complet ? ", clés oubliées, niveau 1, marchands au niveau 1" : "") + ". Copie de secours dans donnees\\sauvegardes.");
            if (complet)
            {
                S.ClesMode.Remove(mode);
                Program.Cfg.Niveaux ??= new(); Program.Cfg.Niveaux[mode] = 1;
                // Nouveau personnage : ses marchands repartent du niveau 1, et il n'a plus son arme.
                Program.Cfg.Marchands?.Remove(mode); Program.Cfg.Armes?.Remove(mode);
                Program.Cfg.Sauver();
            }
            S.Remises[mode] = t;
            if (S.Quetes.TryGetValue(mode, out var d))
                foreach (var k in d.Where(kv => kv.Value.T < t).Select(kv => kv.Key).ToList()) d.Remove(k);
            S.CochesMode.Remove(mode);
            S.CompteursMode.Remove(mode);
            S.AvanceeMode.Remove(mode);
            S.HistoireMode.Remove(mode);
            return true;
        }
    }
}
