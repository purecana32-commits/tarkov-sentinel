using System.Diagnostics;

namespace BarakTracker;

/// <summary>
/// Sur quelle touche est réglée la capture d'écran dans le jeu. Le programme lit le fichier de réglages des commandes
/// du jeu pour te dire sur quelle touche appuyer.
/// SPT garde ses propres réglages, à part de ceux du jeu officiel : une touche réglée dans l'un ne l'est pas dans l'autre.
///
/// C'est aussi le SEUL endroit où le programme écrit dans un fichier de réglages du jeu, et pour une seule chose :
/// si la capture d'écran n'a pas de touche qui marche (seulement « Impr. écran », que le jeu ignore souvent), il met F10
/// à la place. Jamais pendant que le jeu est ouvert, toujours avec une copie du fichier d'avant gardée dans les données
/// du programme, et seulement si le réglage « régler la touche de capture tout seul » est resté activé.
/// Le programme n'appuie jamais sur cette touche : c'est toujours toi qui fais la capture.
/// </summary>
public static class ToucheCapture
{
    public static string ForceSpt;        // pour les essais : dossier des réglages de SPT
    public static string ForceOfficiel;   // pour les essais : dossier des réglages du jeu officiel
    /// <summary>Pour les essais : le jeu est considéré comme ouvert tant que ce fichier existe.</summary>
    public static string JeuOuvertSi;
    static DateTime fichierVu; static string modeVu;

    /// <summary>Toutes les touches déjà utilisées par une commande du jeu (pour ne pas en choisir une pour autre chose).</summary>
    public static volatile HashSet<string> Prises = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Ce que le programme a réglé lui-même depuis son démarrage ("" = rien) : dit dans « Tout est prêt ? ».</summary>
    public static volatile string Regle = "";

    static readonly Dictionary<string, string> Noms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SysReq"] = "Impr. écran", ["Print"] = "Impr. écran", ["ScrollLock"] = "Arrêt défil", ["Insert"] = "Inser", ["Delete"] = "Suppr",
        ["Home"] = "Début", ["End"] = "Fin", ["PageUp"] = "Page haut", ["PageDown"] = "Page bas", ["BackQuote"] = "²", ["Space"] = "Espace",
        ["LeftShift"] = "Maj gauche", ["RightShift"] = "Maj droite", ["LeftControl"] = "Ctrl gauche", ["RightControl"] = "Ctrl droite",
        ["LeftAlt"] = "Alt gauche", ["RightAlt"] = "Alt Gr", ["Mouse2"] = "clic molette", ["Mouse3"] = "bouton de côté de la souris (4)",
        ["Mouse4"] = "bouton de côté de la souris (5)", ["Mouse Scroll"] = "molette de la souris", ["CapsLock"] = "Verr. maj", ["Return"] = "Entrée", ["Backspace"] = "Retour arrière"
    };

    static string Nom(string code)
    {
        if (Noms.TryGetValue(code, out var n)) return n;
        var m = Regex.Match(code, @"^Keypad(\d)$"); if (m.Success) return "pavé numérique " + m.Groups[1].Value;
        m = Regex.Match(code, @"^Alpha(\d)$"); if (m.Success) return m.Groups[1].Value;
        return code;
    }

    /// <summary>Le dossier où le jeu de ce mode range ses réglages (commandes, graphismes). null = pas trouvé.
    /// Jeu officiel : dans AppData. SPT : dans son propre dossier.</summary>
    public static string DossierReglages(string mode)
    {
        if (mode != "SPT")
            return !string.IsNullOrEmpty(ForceOfficiel) ? ForceOfficiel
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Battlestate Games", "Escape from Tarkov", "Settings");
        if (!string.IsNullOrEmpty(ForceSpt)) return ForceSpt;
        return Installation.DansSpt(@"SPT_Runtime\user\sptSettings", @"user\sptSettings", @"SPT\user\sptSettings");
    }

    static string LireTexte(string fichier)
    {
        using var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        return sr.ReadToEnd();
    }

    /// <summary>Les touches de la commande « capture d'écran » dans ce texte (une liste par variante). null = commande absente.</summary>
    static List<List<string>> Variantes(string texte)
    {
        var bloc = Regex.Match(texte, "\"keyName\"\\s*:\\s*\"MakeScreenshot\"[\\s\\S]{0,800}?\"pressType\"");
        if (!bloc.Success) return null;
        var variantes = new List<List<string>>();
        // Chaque variante est un petit bloc { … }. La molette de la souris n'est pas rangée avec les touches (« isAxis »,
        // « axisName ») : on la compte comme une touche. Sinon une capture réglée sur la molette passerait pour « pas de
        // touche », et le réglage automatique écrirait par-dessus le choix du joueur.
        foreach (Match v in Regex.Matches(bloc.Value, "\\{[^{}]*\\}"))
        {
            var k = Regex.Match(v.Value, "\"keyCode\"\\s*:\\s*\\[([^\\]]*)\\]");
            bool molette = Regex.IsMatch(v.Value, "\"isAxis\"\\s*:\\s*true") || Regex.IsMatch(v.Value, "\"axisName\"\\s*:\\s*\"[^\"]+\"");
            if (!k.Success && !molette) continue;
            var touches = Regex.Matches(k.Groups[1].Value, "\"([^\"]+)\"").Select(x => x.Groups[1].Value).ToList();
            if (molette) touches.Add(Molette);
            variantes.Add(touches);
        }
        return variantes;
    }

    /// <summary>Le nom que le jeu donne à la molette de la souris dans son fichier de commandes.</summary>
    const string Molette = "Mouse Scroll";

    /// <summary>Une variante qui marche : elle a une touche, et ce n'est pas « Impr. écran » toute seule (le jeu l'ignore chez beaucoup de joueurs).</summary>
    static bool Bonne(List<string> v) => v.Count > 0 && !(v.Count == 1 && v[0].Equals("SysReq", StringComparison.OrdinalIgnoreCase));

    static HashSet<string> ToutesLesTouches(string texte) =>
        Regex.Matches(texte, "\"keyCode\"\\s*:\\s*\\[([^\\]]*)\\]")
            .SelectMany(v => Regex.Matches(v.Groups[1].Value, "\"([^\"]+)\"").Select(x => x.Groups[1].Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Relit le fichier s'il a changé. Renvoie true si l'affichage doit changer.</summary>
    public static bool Lire()
    {
        string mode; lock (Etat.Verrou) mode = Etat.Mode;
        string dossier = DossierReglages(mode);
        string nom = "", f = dossier == null ? null : Path.Combine(dossier, "Control.ini"); bool defaut = false;
        if (f != null && File.Exists(f))
        {
            var t = File.GetLastWriteTime(f);
            if (t == fichierVu && mode == modeVu) return false;
            string texte = LireTexte(f);
            Prises = ToutesLesTouches(texte);
            var variantes = Variantes(texte);
            if (variantes != null)
            {
                var bonnes = variantes.Where(Bonne).ToList();
                defaut = bonnes.Count == 0;
                if (bonnes.Count > 0) nom = string.Join(" + ", bonnes[0].Select(Nom));
            }
            fichierVu = t;
        }
        else if (mode == modeVu && fichierVu == default) return false;
        else fichierVu = default;
        modeVu = mode;
        lock (Etat.Verrou)
        {
            if (Etat.ToucheNom == nom && Etat.ToucheDefaut == defaut) return false;
            Etat.ToucheNom = nom; Etat.ToucheDefaut = defaut;
        }
        return true;
    }

    // ---------- Régler la touche tout seul ----------
    /// <summary>Pour les essais : le réglage automatique ne se fait pendant un essai que si on le demande (--regler-tout-seul),
    /// et jamais ailleurs que dans des dossiers d'essai.</summary>
    public static bool EnEssai;

    /// <summary>Les fichiers déjà refusés (protégés en écriture, forme inconnue…) : on ne réessaie pas tant qu'ils n'ont pas changé.</summary>
    static readonly Dictionary<string, DateTime> refuses = new(StringComparer.OrdinalIgnoreCase);
    static readonly object unReglage = new();

    /// <summary>Le jeu (officiel ou SPT) est-il ouvert ? On regarde seulement la liste des programmes lancés que Windows donne
    /// à tout le monde : le processus du jeu n'est jamais ouvert.</summary>
    public static bool JeuOuvert()
    {
        if (JeuOuvertSi != null) return File.Exists(JeuOuvertSi);
        try
        {
            var l = Process.GetProcessesByName("EscapeFromTarkov");
            foreach (var p in l) p.Dispose();
            return l.Length > 0;
        }
        catch { return true; }   // dans le doute, on ne touche à rien
    }

    /// <summary>Les fichiers de commandes connus sur ce PC : celui du jeu officiel et celui de chaque SPT.</summary>
    static List<(string ou, string fichier)> FichiersCommandes()
    {
        var l = new List<(string, string)>();
        void Aj(string ou, string dossier)
        {
            if (string.IsNullOrEmpty(dossier)) return;
            string f = Path.Combine(dossier, "Control.ini");
            if (File.Exists(f) && !l.Any(x => x.Item2.Equals(f, StringComparison.OrdinalIgnoreCase))) l.Add((ou, f));
        }
        // Pendant un essai : seulement les dossiers d'essai, jamais les vrais réglages du jeu.
        if (!Program.Test || !string.IsNullOrEmpty(ForceOfficiel)) Aj("le jeu officiel", DossierReglages("Pve"));
        if (!string.IsNullOrEmpty(ForceSpt)) Aj("SPT", ForceSpt);
        else if (!Program.Test || Installation.DisquesForce != null)
            foreach (var racine in Installation.DossiersSpt())
                Aj("SPT", new[] { @"SPT_Runtime\user\sptSettings", @"user\sptSettings", @"SPT\user\sptSettings" }.Select(c => Path.Combine(racine, c)).FirstOrDefault(Directory.Exists));
        return l;
    }

    /// <summary>
    /// Si le réglage est activé et que le jeu est fermé : met F10 sur la capture d'écran dans chaque fichier de commandes
    /// où elle n'a pas de touche qui marche. Renvoie true si un fichier a été réglé.
    /// </summary>
    public static bool ReglerToutSeul()
    {
        if (!Program.Cfg.ReglerCapture || (Program.Test && !EnEssai)) return false;
        // Un seul réglage à la fois : la demande de la page et le passage régulier peuvent tomber au même instant.
        if (!Monitor.TryEnter(unReglage)) return false;
        bool fait = false;
        try
        {
            var fichiers = FichiersCommandes();
            if (fichiers.Count == 0 || JeuOuvert()) return false;
            foreach (var (ou, fichier) in fichiers)
                try { fait |= Regler(ou, fichier); }
                catch (Exception ex) { Refuser(fichier, "touche de capture : je n'ai pas pu régler " + ou + " (" + ex.Message.Split('\n')[0].Trim() + "). À faire à la main dans le jeu : Paramètres, Commandes, « Capture d'écran »."); }
        }
        catch (Exception ex) { Journal.Erreur("réglage de la touche de capture", ex); }
        finally { Monitor.Exit(unReglage); }
        if (fait) { fichierVu = default; Lire(); Etat.Publier(); }
        return fait;
    }

    static void Refuser(string fichier, string pourquoi)
    {
        DateTime t; try { t = File.GetLastWriteTime(fichier); } catch { t = default; }
        lock (refuses) { if (refuses.TryGetValue(fichier, out var vu) && vu == t) return; refuses[fichier] = t; }
        Journal.Ecrire(pourquoi);
    }

    static bool Regler(string ou, string fichier)
    {
        var ecrit = File.GetLastWriteTime(fichier);
        lock (refuses) if (refuses.TryGetValue(fichier, out var vu) && vu == ecrit) return false;

        byte[] brut;
        using (var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        { brut = new byte[fs.Length]; fs.ReadExactly(brut); }
        bool marque = brut.Length >= 3 && brut[0] == 0xEF && brut[1] == 0xBB && brut[2] == 0xBF;
        string texte;
        // Un fichier qu'on ne comprend pas entièrement, on n'y touche pas.
        try { texte = new UTF8Encoding(false, true).GetString(brut, marque ? 3 : 0, brut.Length - (marque ? 3 : 0)); using var doc = JsonDocument.Parse(texte); }
        catch { Refuser(fichier, "touche de capture : le fichier de commandes de " + ou + " n'a pas la forme attendue, je n'y touche pas."); return false; }

        var variantes = Variantes(texte);
        if (variantes == null || variantes.Count == 0) { Refuser(fichier, "touche de capture : la commande « capture d'écran » n'est pas dans le fichier de " + ou + ", je n'y touche pas."); return false; }
        if (variantes.Any(Bonne)) return false;   // déjà une touche qui marche : rien à faire

        var prises = ToutesLesTouches(texte);
        string touche = new[] { "F10", "F11" }.FirstOrDefault(k => !prises.Contains(k));
        if (touche == null) { Refuser(fichier, "touche de capture : F10 et F11 servent déjà à autre chose dans " + ou + ", je te laisse choisir la touche dans le jeu."); return false; }

        // On ne change que la première variante de cette commande : tout le reste du fichier reste tel quel, à l'octet près.
        var m = Regex.Match(texte, "(\"keyName\"\\s*:\\s*\"MakeScreenshot\"[\\s\\S]{0,200}?\"keyCode\"\\s*:\\s*\\[)([^\\]]*)(\\])");
        if (!m.Success) { Refuser(fichier, "touche de capture : je ne retrouve pas la touche dans le fichier de " + ou + ", je n'y touche pas."); return false; }
        string dedans = m.Groups[2].Value;
        string neuf = Regex.IsMatch(dedans, "\"[^\"]+\"")
            ? Regex.Replace(dedans, "\"[^\"]+\"(\\s*,\\s*\"[^\"]+\")*", "\"" + touche + "\"")   // « Impr. écran » remplacée, la mise en page gardée
            : " \"" + touche + "\" ";
        string resultat = texte.Substring(0, m.Groups[2].Index) + neuf + texte.Substring(m.Groups[2].Index + m.Groups[2].Length);

        // Vérifié avant d'écrire : le fichier reste lisible, la capture est sur la nouvelle touche, et rien d'autre n'a bougé.
        try { using var doc = JsonDocument.Parse(resultat); } catch { Refuser(fichier, "touche de capture : le réglage de " + ou + " ne se vérifie pas, je n'y touche pas."); return false; }
        var apres = Variantes(resultat);
        if (apres == null || apres.Count != variantes.Count || apres[0].Count != 1 || apres[0][0] != touche) { Refuser(fichier, "touche de capture : le réglage de " + ou + " ne se vérifie pas, je n'y touche pas."); return false; }

        // La copie du fichier d'avant, dans les données du programme (rien de plus n'est posé dans les dossiers du jeu).
        string dossierCopie = Path.Combine(Program.DossierDonnees, "sauvegardes", "reglages-du-jeu");
        Directory.CreateDirectory(dossierCopie);
        string nomCopie = "Control-" + (ou == "SPT" ? "spt" : "officiel") + "-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss");
        string copie = Path.Combine(dossierCopie, nomCopie + ".ini");
        for (int n = 2; File.Exists(copie); n++) copie = Path.Combine(dossierCopie, nomCopie + "-" + n + ".ini");   // deux SPT réglés dans la même seconde
        File.WriteAllBytes(copie, brut);

        // Le jeu a pu être lancé entre-temps : on regarde une dernière fois, puis on remplace le fichier d'un seul coup.
        if (JeuOuvert() || File.GetLastWriteTime(fichier) != ecrit) { try { File.Delete(copie); } catch { } return false; }
        byte[] sortie = new UTF8Encoding(false).GetBytes(resultat);
        if (marque) sortie = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(sortie).ToArray();
        string provisoire = fichier + ".sentinel-tmp";
        try
        {
            File.WriteAllBytes(provisoire, sortie);
            File.Move(provisoire, fichier, true);
        }
        catch { try { File.Delete(provisoire); } catch { } try { File.Delete(copie); } catch { } throw; }

        string nom = Nom(touche);
        Regle = (Regle == "" ? "" : Regle + " ") + "J'ai mis " + nom + " sur la capture d'écran dans " + ou + " le " + DateTime.Now.ToString("dd/MM à HH:mm") + ".";
        Journal.Ecrire("touche de capture : " + ou + " n'avait pas de touche qui marche pour la capture d'écran, j'ai mis " + nom
            + " (jeu fermé) dans " + fichier + ". Le fichier d'avant est gardé : " + copie);
        return true;
    }
}
