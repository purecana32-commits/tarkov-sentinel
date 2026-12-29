using System.Diagnostics;

namespace BarakTracker;

/// <summary>
/// La santé du programme. Il note quand et pourquoi il s'arrête, garde la trace d'une erreur imprévue (journal et
/// erreur.txt) au lieu de se fermer sans rien dire, et sait dire au démarrage suivant si le dernier arrêt n'était pas propre.
/// </summary>
public static class Sante
{
    public static readonly DateTime Lance = DateTime.Now;
    /// <summary>Pourquoi le programme se ferme, dit par celui qui le ferme. Vide = fermé de l'extérieur.</summary>
    public static string Raison;
    /// <summary>Le lancement d'avant ne s'est pas arrêté proprement (plantage, coupure de courant, arrêt forcé) : quand il avait démarré.</summary>
    public static string ArretBrutal = "";

    static int demarre, arrete, plantages;
    static string Marqueur => Path.Combine(Program.DossierDonnees, "en-marche.txt");

    /// <summary>À appeler une fois, quand on est sûr d'être le seul Tarkov Sentinel sur ces données.</summary>
    public static void Demarrer()
    {
        if (Interlocked.Exchange(ref demarre, 1) == 1) return;
        try
        {
            // Le fichier « en-marche » est posé au démarrage et retiré à l'arrêt : s'il est encore là, l'arrêt d'avant n'était pas propre.
            if (File.Exists(Marqueur))
            {
                var m = File.ReadAllText(Marqueur).Split('|');
                bool encoreLa = false;
                // On regarde seulement dans la liste des programmes en marche que Windows donne à tout le monde, et seulement
                // ceux qui portent notre nom : aucun autre programme n'est ouvert, même si Windows lui a redonné ce numéro.
                if (m.Length >= 2 && int.TryParse(m[0], out int pid) && pid != Environment.ProcessId)
                    try
                    {
                        var l = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath));
                        encoreLa = l.Any(p => p.Id == pid);
                        foreach (var p in l) p.Dispose();
                    }
                    catch { }
                if (!encoreLa)
                {
                    ArretBrutal = m.Length >= 2 ? "lancé le " + m[1] : "date inconnue";
                    Journal.Ecrire("ATTENTION : le lancement d'avant (" + ArretBrutal + ") ne s'est pas arrêté proprement : plantage, coupure de courant ou arrêt forcé. Tes quêtes étaient enregistrées au fur et à mesure.");
                }
            }
            Marquer();
        }
        catch (Exception ex) { Journal.Erreur("fichier en-marche", ex); }

        // Dernier filet : quelle que soit la façon dont le programme se ferme, on enregistre et on le note.
        AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { Etat.SauverMaintenant(); } catch { } Arreter(Raison ?? "fermé par Windows ou par un autre programme"); };
        try
        {
            Microsoft.Win32.SystemEvents.SessionEnded += (s, e) =>
            {
                try { Etat.SauverMaintenant(); } catch { }
                Arreter(e.Reason == Microsoft.Win32.SessionEndReasons.Logoff ? "la session Windows se ferme" : "Windows s'éteint ou redémarre");
            };
        }
        catch { }
        new Thread(() =>
        {
            // Peu après le démarrage puis toutes les 20 secondes : la touche de capture, réglée toute seule si besoin (jeu fermé).
            // Le contrôle « Tout est prêt ? », lui, se refait toutes les 20 secondes.
            void Touche() { try { ToucheCapture.ReglerToutSeul(); } catch (Exception ex) { Journal.Erreur("réglage de la touche de capture", ex); } }
            Thread.Sleep(4000); Touche();
            Thread.Sleep(16000);
            while (true) { Verification.Rafraichir(); Thread.Sleep(20000); Touche(); }
        }) { IsBackground = true, Name = "vérification" }.Start();
    }

    /// <summary>Le fichier « en-marche » : le numéro du programme, quand il a démarré, et le port de sa page (c'est par là que
    /// l'installateur lui demande de se fermer avant une mise à jour, à lui et à personne d'autre).</summary>
    public static void Marquer()
    {
        try { File.WriteAllText(Marqueur, Environment.ProcessId + "|" + Lance.ToString("dd/MM/yyyy à HH:mm:ss") + "|" + Program.Port); }
        catch (Exception ex) { Journal.Erreur("fichier en-marche", ex); }
    }

    /// <summary>Note l'arrêt dans le journal, une seule fois, et retire le fichier « en-marche ».</summary>
    public static void Arreter(string raison)
    {
        if (demarre == 0 || Interlocked.Exchange(ref arrete, 1) == 1) return;
        try { Journal.Ecrire("=== Tarkov Sentinel s'arrête : " + raison + " ==="); } catch { }
        try { File.Delete(Marqueur); } catch { }
    }

    /// <summary>Une erreur que personne n'attendait : on la garde (journal, et le détail complet dans erreur.txt à côté du programme).</summary>
    public static void Plantage(string ou, Exception ex, bool fatal)
    {
        if (Interlocked.Increment(ref plantages) > 25 && !fatal) return;   // la même erreur en boucle ne remplit pas le disque
        try { Journal.Ecrire("ERREUR IMPRÉVUE (" + ou + ")" + (fatal ? ", le programme s'arrête" : "") + " : " + (ex == null ? "inconnue" : ex.GetType().Name + " : " + ex.Message)); } catch { }
        try
        {
            string f = Path.Combine(AppContext.BaseDirectory, "erreur.txt");
            if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now + " (" + ou + ")\r\n" + ex + "\r\n\r\n");
        }
        catch { }
        if (fatal) { try { Etat.SauverMaintenant(); } catch { } Raison = "erreur imprévue (" + ou + ")"; }
    }

    // ---------- Les boucles de surveillance donnent signe de vie ----------
    static readonly Dictionary<string, DateTime> battements = new();

    /// <summary>Une boucle de surveillance (journaux, captures, horloge) dit qu'elle tourne.</summary>
    public static void Battement(string boucle) { lock (battements) battements[boucle] = DateTime.Now; }

    /// <summary>Les boucles qui n'ont plus donné signe de vie depuis un moment (aucune dans les premières minutes : le démarrage relit tout l'historique).</summary>
    public static List<(string nom, double secondes)> Retards(double seuil = 90)
    {
        var l = new List<(string, double)>();
        if ((DateTime.Now - Lance).TotalMinutes < 3) return l;
        lock (battements)
            foreach (var kv in battements)
            {
                double s = (DateTime.Now - kv.Value).TotalSeconds;
                if (s > seuil) l.Add((kv.Key, s));
            }
        return l;
    }
}
