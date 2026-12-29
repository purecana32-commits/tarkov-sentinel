namespace BarakTracker;

/// <summary>
/// Le dossier où le jeu enregistre ses captures d'écran. Le programme y lit ta position (le jeu l'écrit dans le nom
/// du fichier), puis fait le ménage. Il ne touche qu'aux fichiers nommés par le jeu, jamais aux autres images.
/// </summary>
public static class Captures
{
    /// <summary>Pour les essais : dossier imposé (--captures).</summary>
    public static string Force;

    // Les noms que le jeu donne à ses captures.
    //   En raid :        2026-12-25[14-32]_123.45, 1.23, -45.67_0.0, 0.7, 0.0, 0.7_4.8 (0).png
    //   Dans les menus : 2026-12-25[13-19] (0).png   (pas de position)
    static readonly Regex RePosition = new(@"^\d{4}-\d{2}-\d{2}\[\d{2}-\d{2}\]_.*\(\d+\)\.png$", RegexOptions.Compiled);
    static readonly Regex ReMenu = new(@"^\d{4}-\d{2}-\d{2}\[\d{2}-\d{2}\]\s*\(\d+\)\.png$", RegexOptions.Compiled);
    static readonly Regex ReNombre = new(@"-?\d+(?:\.\d+)?(?:[eE]-?\d+)?", RegexOptions.Compiled);
    static readonly Regex ReNumero = new(@"\s*\(\d+\)\s*$", RegexOptions.Compiled);

    /// <summary>Une capture de menu déjà regardée reste une heure (pour « Relire »), une jamais lue douze heures.</summary>
    const double HeuresMenuLu = 1, HeuresMenuPasLu = 12;

    public static string Dossier()
    {
        if (!string.IsNullOrEmpty(Force)) return Force;
        if (!string.IsNullOrWhiteSpace(Program.Cfg.DossierCaptures)) return Program.Cfg.DossierCaptures;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escape from Tarkov", "Screenshots");
    }

    /// <summary>Capture faite dans les menus : le jeu ne met pas de position dans son nom. Pareil quand le jeu nomme
    /// une capture sans position complète (vu pour de vrai : « 2026-12-28[06-35]_2.01 (0).png »).</summary>
    public static bool EstMenu(string fichier)
    {
        string nom = Path.GetFileName(fichier);
        return ReMenu.IsMatch(nom) || (RePosition.IsMatch(nom) && NbNombres(nom) < 3);
    }

    /// <summary>Combien de nombres le jeu a écrits après l'heure dans le nom d'une capture. Il en faut trois pour une position.</summary>
    static int NbNombres(string nom)
    {
        nom = Path.GetFileNameWithoutExtension(nom);
        int c = nom.IndexOf(']');
        return c < 0 ? 0 : ReNombre.Matches(ReNumero.Replace(nom.Substring(c + 1), "")).Count;
    }

    /// <summary>Lit la position et la direction du regard écrites dans le nom du fichier. null si le nom n'en contient pas.</summary>
    public static Pos Analyser(string chemin)
    {
        string nom = Path.GetFileNameWithoutExtension(chemin);
        int c = nom.IndexOf(']');
        if (c < 0) return null;
        var ms = ReNombre.Matches(ReNumero.Replace(nom.Substring(c + 1), ""));
        if (ms.Count < 3) return null;
        var v = ms.Take(7).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
        var p = new Pos { X = v[0], Y = v[1], Z = v[2] };
        if (v.Length >= 7)
        {
            // Direction du regard : vecteur « devant » tiré du quaternion (x, y, z, w), projeté au sol.
            double rx = v[3], ry = v[4], rz = v[5], rw = v[6];
            double fx = 2 * (rx * rz + rw * ry), fz = 1 - 2 * (rx * rx + ry * ry);
            if (Math.Abs(fx) + Math.Abs(fz) > 1e-6) p.Cap = Math.Atan2(fx, fz) * 180 / Math.PI;
        }
        try { p.T = File.GetCreationTime(chemin); } catch { p.T = DateTime.Now; }
        if (p.T > DateTime.Now || p.T.Year < 2020) p.T = DateTime.Now;
        return p;
    }

    // ---------- Ce qu'il y a dans le dossier ----------
    static IEnumerable<FileInfo> Images()
    {
        string dir = Dossier();
        return Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*.png") : Enumerable.Empty<FileInfo>();
    }

    /// <summary>Les captures de position du jeu, faites depuis une date (null = toutes).</summary>
    static List<FileInfo> Positions(DateTime? depuis = null) =>
        Images().Where(f => RePosition.IsMatch(f.Name) && Analyser(f.FullName) != null && (depuis == null || f.CreationTime >= depuis.Value)).ToList();

    /// <summary>Les captures faites dans les menus, de la plus récente à la plus vieille.</summary>
    public static List<FileInfo> Menus() => Images().Where(f => EstMenu(f.Name)).OrderByDescending(f => f.CreationTime).ToList();

    public static (int positions, int menus, long octets) Compter()
    {
        var p = Positions(); var m = Menus();
        return (p.Count, m.Count, p.Sum(f => f.Length) + m.Sum(f => f.Length));
    }

    // ---------- Ménage ----------
    static bool sansCorbeilleDit;

    /// <summary>Ce dossier est-il sur un disque dur de ce PC (qui a une corbeille) ? Un partage réseau ou un disque amovible : non.</summary>
    static bool AUneCorbeille(string dossier)
    {
        try
        {
            string racine = Path.GetPathRoot(Path.GetFullPath(dossier));
            if (string.IsNullOrEmpty(racine) || racine.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            return new DriveInfo(racine).DriveType == DriveType.Fixed;
        }
        catch { return false; }
    }

    /// <summary>Retire des captures du dossier : à la corbeille de Windows, ou effacées pour de bon si tu l'as choisi dans
    /// les réglages. Aucune fenêtre ne s'ouvre. Renvoie ce qui est vraiment parti.</summary>
    static (int n, long octets) Jeter(List<FileInfo> l, string raison)
    {
        if (l.Count == 0) return (0, 0);
        // Les tailles se notent avant : une fois le fichier parti, on ne peut plus les demander.
        var tailles = l.ToDictionary(f => f.FullName, f => { try { return f.Length; } catch { return 0L; } }, StringComparer.OrdinalIgnoreCase);
        bool pourDeBon = Program.Cfg.CapturesDefinitif;
        // Un dossier sur le réseau ou sur une clé USB n'a pas toujours de corbeille : Windows y efface alors pour de bon,
        // sans rien dire. Tant que tu n'as pas choisi « pour de bon », on n'enlève donc rien à cet endroit.
        if (!pourDeBon && !AUneCorbeille(Dossier()))
        {
            if (!sansCorbeilleDit)
            {
                sansCorbeilleDit = true;
                Journal.Ecrire("ménage : le dossier des captures est sur un disque sans corbeille sûre (réseau ou amovible) : je n'enlève rien. Pour les enlever quand même, choisis dans les réglages d'effacer les captures pour de bon.");
            }
            return (0, 0);
        }
        try
        {
            if (pourDeBon) foreach (var f in l) { try { File.Delete(f.FullName); } catch { } }
            else Corbeille.Envoyer(l.Select(f => f.FullName).ToList());
        }
        catch { }
        var partis = l.Where(f => !File.Exists(f.FullName)).ToList();
        int n = partis.Count; long octets = partis.Sum(f => tailles[f.FullName]);
        string s = n > 1 ? "s" : "", ou = pourDeBon ? "effacée" + s + " pour de bon" : "mise" + s + " à la corbeille";
        if (n > 0) Etat.InfoNettoyage = "Dernier ménage (" + raison + ") : " + n + " capture" + s + " " + ou + " à " + DateTime.Now.ToString("HH:mm");
        Journal.Ecrire("ménage (" + raison + ") : " + n + " capture(s) sur " + l.Count + (pourDeBon ? " effacée(s) pour de bon" : " mise(s) à la corbeille de Windows") + ", " + Math.Round(octets / 1048576.0, 1) + " Mo");
        return (n, octets);
    }

    /// <summary>Une capture de menu vient d'être lue : elle a servi, elle part tout de suite (si le ménage automatique est activé).</summary>
    public static void JeterLue(string fichier)
    {
        if (!Program.Cfg.Nettoyer) return;
        try { Jeter(new List<FileInfo> { new FileInfo(fichier) }, "capture lue"); } catch { }
    }

    /// <summary>À ta demande (bouton des réglages) : toutes les captures du jeu qui sont dans le dossier.</summary>
    public static (int n, long octets) ToutJeter() => Jeter(Positions().Concat(Menus().Where(f => !Lecteur.EnCours(f.FullName))).ToList(), "à ta demande");

    /// <summary>Ménage automatique (réglage « Effacer les captures toutes seules ») : une capture ne sert qu'à te placer
    /// sur la carte ou à lire tes quêtes. Hors raid, toutes les captures de position partent ; en raid, seulement celles
    /// d'avant ce raid. Les captures de menu partent une fois lues (après un délai, pour pouvoir les relire).</summary>
    public static (int n, long octets) Menage()
    {
        if (!Program.Cfg.Nettoyer) return (0, 0);
        bool enRaid; DateTime? debut; DateTime lue;
        lock (Etat.Verrou) { enRaid = Etat.RaidEnCours; debut = Etat.Debut; lue = Etat.S.DerniereLecture; }
        var l = Positions();
        if (enRaid && debut != null) l = l.Where(f => f.CreationTime < debut.Value.AddSeconds(-30)).ToList();
        var maintenant = DateTime.Now;
        l.AddRange(Menus().Where(f =>
        {
            double age = (maintenant - f.CreationTime).TotalHours;
            return !Lecteur.EnCours(f.FullName) && (age >= HeuresMenuPasLu || (f.CreationTime <= lue && age >= HeuresMenuLu));
        }));
        return Jeter(l, "automatique");
    }

    /// <summary>Limite de place (réglage, 0 = pas de limite) : si les captures du jeu pèsent plus, les plus vieilles
    /// partent jusqu'à repasser sous la limite. La plus récente reste toujours : c'est elle qui dit où tu es.</summary>
    public static (int n, long octets) Limiter()
    {
        long max = Program.Cfg.CapturesMaxMo * 1048576L;
        if (max <= 0) return (0, 0);
        var tout = Positions().Concat(Menus()).OrderBy(f => f.CreationTime).ToList();
        long total = tout.Sum(f => f.Length);
        if (total <= max) return (0, 0);
        var trop = new List<FileInfo>();
        foreach (var f in tout.Take(tout.Count - 1))
        {
            if (total <= max) break;
            if (Lecteur.EnCours(f.FullName)) continue;
            trop.Add(f); total -= f.Length;
        }
        return Jeter(trop, "limite de " + TexteTaille(max));
    }

    public static string TexteTaille(long octets) =>
        octets >= 1073741824 ? Math.Round(octets / 1073741824.0, 1).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")) + " Go" : Math.Round(octets / 1048576.0) + " Mo";

    // ---------- Surveillance du dossier ----------
    static bool raidVu; static DateTime? finVue;

    public static void Boucle()
    {
        var connus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool premier = true; string dossierPrec = null; int tour = 0;
        JournauxJeu.Lus.Wait(8000);   // d'abord savoir si un raid est en cours
        while (true)
        {
            Sante.Battement("captures");
            try { if (ToucheCapture.Lire()) Etat.Publier(); } catch (Exception ex) { Journal.Erreur("lecture de la touche de capture", ex); }
            try { if (FinDeRaidVue()) { Suivi.FinDeRaid(); Entretenir(); } } catch (Exception ex) { Journal.Erreur("fin de raid", ex); }
            try
            {
                string dir = Dossier();
                if (dir != dossierPrec) { connus.Clear(); premier = true; dossierPrec = dir; }
                if (!Directory.Exists(dir)) Etat.InfoCaptures = "Dossier de captures pas encore créé (fais une capture en jeu)";
                else
                {
                    // Un fichier parti est oublié : le jeu peut redonner le même nom à une nouvelle capture.
                    var presents = Directory.EnumerateFiles(dir, "*.png").ToList();
                    connus.IntersectWith(presents);
                    var nouveaux = presents.Where(connus.Add).ToList();
                    Etat.InfoCaptures = "Captures surveillées : " + dir;
                    if (premier) { premier = false; Reprendre(nouveaux); Entretenir(); }
                    else
                    {
                        foreach (var f in nouveaux.OrderBy(File.GetCreationTime)) Suivi.NouvelleCapture(f, true);
                        if (nouveaux.Count > 0 && Limiter().n > 0) Etat.Publier();
                        // Toutes les dix minutes environ : ce qui traîne (captures faites hors raid, vieilles captures de menu).
                        if (++tour % 1000 == 0) Entretenir();
                    }
                }
            }
            catch (Exception ex) { Etat.InfoCaptures = "Erreur captures : " + ex.Message; Journal.Erreur("dossier des captures", ex); }
            Thread.Sleep(600);
        }
    }

    /// <summary>Vrai une seule fois, huit secondes après la fin d'un raid : le temps de lire la dernière capture.</summary>
    static bool FinDeRaidVue()
    {
        bool enRaid; lock (Etat.Verrou) enRaid = Etat.RaidEnCours && Etat.Debut != null;
        if (enRaid) { raidVu = true; finVue = null; return false; }
        if (!raidVu) return false;
        finVue ??= DateTime.Now;
        if ((DateTime.Now - finVue.Value).TotalSeconds < 8) return false;
        raidVu = false; finVue = null;
        return true;
    }

    /// <summary>Le programme démarre : si un raid est en cours on rejoue ses captures (pour te replacer), et on lit
    /// les captures de menu pas encore regardées.</summary>
    static void Reprendre(List<string> fichiers)
    {
        DateTime? debut; DateTime vue;
        lock (Etat.Verrou) { debut = Etat.RaidEnCours ? Etat.Debut : null; vue = Etat.S.DerniereLecture; }
        if (debut != null)
        {
            var recent = fichiers.Select(f => (f, t: File.GetCreationTime(f))).Where(x => x.t >= debut.Value).OrderBy(x => x.t).Select(x => x.f).ToList();
            foreach (var f in recent) Suivi.NouvelleCapture(f, f == recent.Last());
        }
        Lecteur.DemanderDansLOrdre(fichiers.Where(EstMenu).Select(f => (f, t: File.GetCreationTime(f)))
            .Where(x => x.t > vue && (DateTime.Now - x.t).TotalHours < HeuresMenuPasLu).OrderBy(x => x.t).Select(x => x.f).ToList());
    }

    static void Entretenir()
    {
        int n = Menage().n + Limiter().n;
        if (n > 0) Etat.Publier();
    }
}
