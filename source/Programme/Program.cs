using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace BarakTracker;

/// <summary>
/// Tarkov Sentinel : assistant de carte et de quêtes pour Escape from Tarkov.
/// Il lit seulement les journaux du jeu et les captures d'écran que le jeu enregistre.
/// Il ne lit pas la mémoire du jeu, n'ouvre pas son processus et n'envoie aucune touche.
/// </summary>
public static class Program
{
    /// <summary>Numéro de version : affiché dans les réglages, écrit dans le journal à chaque démarrage.</summary>
    public const string Version = "1.7.1";
    /// <summary>Le nom du programme, tel qu'il est montré partout.</summary>
    public const string Nom = "Tarkov Sentinel";
    public static Config Cfg = new();
    public static string DossierDonnees;
    public static int Port;
    /// <summary>Le port est imposé au lancement (--port) : le programme n'en choisit pas un autre tout seul.</summary>
    static bool portImpose;
    /// <summary>Lancé pour un essai (--sans-navigateur) : aucune fenêtre ne s'ouvre.</summary>
    public static bool Test;
    /// <summary>Change à chaque démarrage : la page ouverte se recharge toute seule après une mise à jour.</summary>
    public static readonly string Demarrage = DateTime.Now.Ticks.ToString();
    static string[] argsOrigine = Array.Empty<string>();
    static Mutex mutex;

    [STAThread]
    public static void Main(string[] args)
    {
        argsOrigine = args;
        // Contrôle d'installation, demandé par l'installateur : le programme démarre-t-il sur ce PC ? Rien d'autre n'est fait.
        if (args.Length >= 2 && args[0] == "--controle") { Environment.ExitCode = Controle(args[1]); return; }
        Test = args.Contains("--sans-navigateur");
        // Une erreur imprévue, où qu'elle arrive, est notée (journal et erreur.txt) au lieu de fermer le programme sans trace.
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (s, e) => Sante.Plantage("icône et touche", e.Exception, false);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Sante.Plantage("programme", e.ExceptionObject as Exception, e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (s, e) => { Sante.Plantage("tâche de fond", e.Exception, false); e.SetObserved(); };
        try { Demarrer(args); }
        catch (Exception ex)
        {
            Sante.Plantage("démarrage", ex, false);
            Sante.Arreter("démarrage impossible : " + ex.Message.Split('\n')[0]);
            if (!Test) System.Windows.Forms.MessageBox.Show("Tarkov Sentinel n'a pas pu démarrer :\n\n" + ex.Message, "Tarkov Sentinel");
        }
    }

    /// <summary>
    /// Contrôle d'installation (lancé par l'installateur) : est-ce que tout ce dont le programme a besoin se charge sur ce PC
    /// (les fenêtres de Windows, le petit serveur de la page) ? Le résultat est écrit dans un fichier, puis le programme s'arrête.
    /// Il ne lit ni n'écrit aucune donnée, n'ouvre aucune fenêtre et ne regarde pas le jeu.
    /// </summary>
    static int Controle(string fichier)
    {
        string r;
        try
        {
            using (var f = new System.Windows.Forms.Form()) { _ = f.Handle; }
            var b = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(new Microsoft.AspNetCore.Builder.WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
            b.Logging.ClearProviders();
            b.WebHost.UseUrls("http://127.0.0.1:0");
            var a = b.Build();
            a.StartAsync().GetAwaiter().GetResult();
            a.StopAsync().Wait(3000);
            bool web = File.Exists(Path.Combine(AppContext.BaseDirectory, "web", "index.html"));
            r = (web ? "OK " : "ERREUR la page du programme manque (dossier web) | ") + Version + " | .NET " + Environment.Version
                + " | " + Path.GetDirectoryName(typeof(object).Assembly.Location);
        }
        catch (Exception ex) { r = "ERREUR " + ex.GetType().Name + " : " + ex.Message.Split('\n')[0].Trim(); }
        try { File.WriteAllText(fichier, r); } catch { return 2; }
        return r.StartsWith("OK ") ? 0 : 1;
    }

    static void Demarrer(string[] args)
    {
        // Les données sont dans « donnees », à côté du dossier du programme (ou dedans s'il n'y en a pas à côté).
        string racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        DossierDonnees = Directory.Exists(Path.Combine(racine, "donnees")) ? Path.Combine(racine, "donnees") : Path.Combine(AppContext.BaseDirectory, "donnees");
        Directory.CreateDirectory(DossierDonnees);
        Cfg = Config.Charger();
        if (args.Contains("--test-voix"))
        {
            string r; try { r = Voix.Essai(); } catch (Exception ex) { r = "ERREUR " + ex.Message; }
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "test-voix.txt"), r);
            return;
        }
        Port = Cfg.Port;
        bool attendre = LireArguments(args);
        if (string.IsNullOrEmpty(Cfg.Cle))
        {
            // Clé de la vue téléphone : tirée au hasard une fois, sans lettres ni chiffres qui se ressemblent.
            const string alpha = "abcdefghjkmnpqrstuvwxyz23456789";
            Cfg.Cle = new string(Enumerable.Range(0, 10).Select(_ => alpha[RandomNumberGenerator.GetInt32(alpha.Length)]).ToArray());
            Cfg.Sauver();
        }

        // Un seul Tarkov Sentinel par port. Déjà lancé : on rouvre juste la carte.
        mutex = new Mutex(false, "TarkovSentinel_" + Port);
        bool libre;
        try { libre = mutex.WaitOne(attendre ? 8000 : 0); } catch (AbandonedMutexException) { libre = true; }
        if (!libre) { if (!Test) Navigateur.Ouvrir(); return; }
        // L'ancienne version (BarakTracker) tourne encore sur ces données : deux programmes ne doivent pas faire le ménage en même temps.
        if (!Test && Mutex.TryOpenExisting("BarakTracker_" + Port, out var ancienne))
        {
            ancienne.Dispose();
            System.Windows.Forms.MessageBox.Show("L'ancienne version (BarakTracker) tourne encore.\n\nQuitte-la d'abord : icône près de l'horloge, clic droit, Quitter.\nPuis relance " + Nom + ".", Nom);
            return;
        }

        Journal.Ecrire("=== Tarkov Sentinel " + Version + " démarre (port " + Port + (Test ? ", essai" : "") + ") ===");
        Sante.Demarrer();
        Donnees.Dossier = DossierDonnees;
        PremierLancement();
        Donnees.Charger();
        Sauvegardes.Faire();   // copie du jour, avant de toucher au fichier
        Etat.Charger();
        Sauvegardes.Demarrer();
        DemarrerServeur();
        Sante.Marquer();   // le port est connu pour de bon (il a pu changer tout seul s'il était pris)
        Suivi.Demarrer();
        Donnees.CompleterPvp();   // les données du PvP, si elles ne sont pas encore sur ce PC (en fond, une seule fois)
        Wiki.Prechauffer();
        // Lancé avec Windows (--au-demarrage) : le programme attend près de l'horloge, la carte ne s'ouvre pas toute seule.
        if (!Test && !attendre && !args.Contains("--au-demarrage")) Navigateur.Ouvrir();
        System.Windows.Forms.Application.Run(new Tray());
        Etat.SauverMaintenant();
        Serveur.Arreter();
        Sante.Arreter(Sante.Raison ?? "fermé par Windows ou par un autre programme");
    }

    /// <summary>
    /// Premier lancement sur ce PC : pas encore de données du jeu (cartes, quêtes). On les télécharge une fois,
    /// avec une petite fenêtre pour dire d'attendre. Sans Internet, on le dit en clair au lieu de planter.
    /// </summary>
    static void PremierLancement()
    {
        if (!Donnees.Manquent()) return;
        Journal.Ecrire("premier lancement : pas encore de données du jeu, je les télécharge (tarkov.dev)");
        System.Windows.Forms.Form f = null;
        if (!Test)
        {
            f = new System.Windows.Forms.Form
            {
                Text = "Tarkov Sentinel", Width = 540, Height = 180, StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen,
                FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ControlBox = false
            };
            f.Controls.Add(new System.Windows.Forms.Label
            {
                Dock = System.Windows.Forms.DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleCenter, Font = new System.Drawing.Font("Segoe UI", 11f),
                Text = "Premier lancement : je télécharge les données du jeu\n(cartes et quêtes, sur tarkov.dev).\n\nUne minute au plus…"
            });
            f.Show(); f.Refresh();
        }
        try
        {
            // Sur un autre fil que celui de la fenêtre : elle reste vivante pendant le téléchargement.
            var t = Task.Run(() => Donnees.MettreAJour());
            while (!t.Wait(50)) if (f != null) System.Windows.Forms.Application.DoEvents();
            Journal.Ecrire("premier lancement : données du jeu téléchargées (" + Donnees.DateDonnees + ")");
        }
        catch (Exception ex)
        {
            var cause = ex is AggregateException a && a.InnerException != null ? a.InnerException : ex;
            throw new InvalidOperationException("Premier lancement : je n'ai pas pu télécharger les données du jeu (cartes et quêtes).\n\n"
                + "Il faut Internet cette première fois. Vérifie ta connexion, puis relance Tarkov Sentinel.\n\nDétail : " + cause.Message.Split('\n')[0], cause);
        }
        finally { if (f != null) { f.Close(); f.Dispose(); } }
    }

    /// <summary>Le serveur de la page. Si un autre programme occupe déjà son port, on le dit en clair, avec quoi faire.</summary>
    static void DemarrerServeur()
    {
        // Le port de la page est déjà pris par un autre programme : on prend le suivant qui est libre, tout seul, et on le retient.
        // (Sauf si le port est imposé au lancement : là, on le dit et on s'arrête.)
        int voulu = Port;
        for (int essai = 0; ; essai++)
        {
            try { Serveur.Demarrer(); break; }
            catch (Exception ex) when (PortPris(ex) && !portImpose && essai < 40)
            {
                Serveur.Arreter();
                try { mutex?.ReleaseMutex(); } catch { }
                mutex?.Dispose(); mutex = null;
                // Le port suivant, en sautant ceux qu'un autre Tarkov Sentinel (lancé depuis un autre dossier) tient déjà.
                for (int k = 0; k < 40 && mutex == null; k++)
                {
                    Port = Port >= 65000 ? 7420 : Port + 1;
                    var m = new Mutex(false, "TarkovSentinel_" + Port);
                    bool aNous; try { aNous = m.WaitOne(0); } catch (AbandonedMutexException) { aNous = true; }
                    if (aNous) mutex = m; else m.Dispose();
                }
            }
            catch (Exception ex) when (PortPris(ex))
            {
                throw PortRefuse(ex);
            }
        }
        if (Port != voulu)
        {
            Cfg.Port = Port; Cfg.Sauver();
            Journal.Ecrire("port : le " + voulu + " est déjà pris par un autre programme de ce PC, je passe sur le " + Port + " (retenu pour les prochaines fois)");
        }
    }

    static bool PortPris(Exception ex) => ex is IOException && (ex.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException
        || ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase)) || ex is System.Net.Sockets.SocketException;

    static Exception PortRefuse(Exception ex)
    {
        {
            return new InvalidOperationException("Le port " + Port + " de ce PC est déjà utilisé par un autre programme.\n\n"
                + "Ferme cet autre programme, ou bien ouvre le fichier donnees\\config.json, change le nombre après \"Port\" (7421 par exemple), puis relance Tarkov Sentinel.", ex);
        }
    }

    /// <summary>Options de lancement (surtout pour les essais). Renvoie true si on doit attendre qu'un ancien Tarkov Sentinel se ferme.</summary>
    static bool LireArguments(string[] args)
    {
        bool attendre = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--muet": Voix.Muet = true; break;
                case "--attendre": attendre = true; break;
                case "--captures": Captures.Force = args[++i]; break;
                case "--journaux": JournauxJeu.Force = args[++i]; break;
                case "--spt": JournauxJeu.SptForce = true; break;
                case "--profil": ProfilSpt.Force = args[++i]; break;
                case "--reglages-spt": ToucheCapture.ForceSpt = args[++i]; break;
                case "--port": Port = int.Parse(args[++i]); portImpose = true; break;
                // Essais des réglages automatiques : faux disques à fouiller, faux réglages du jeu officiel, jeu « ouvert » tant qu'un fichier existe.
                case "--disques": Installation.DisquesForce = args[++i]; break;
                case "--reglages-jeu": ToucheCapture.ForceOfficiel = args[++i]; break;
                case "--jeu-ouvert-si": ToucheCapture.JeuOuvertSi = args[++i]; break;
                case "--regler-tout-seul": ToucheCapture.EnEssai = true; break;
                // Essai du conseiller de balles : les fichiers des marchands sont lus dans ce dossier, pas sur Internet.
                case "--balles-brut": ChargeurBalles.Force = args[++i]; break;
                // Essai de la carte satellite gardée sur le PC : les images sont lues dans ce dossier, pas sur Internet.
                case "--sat-source": ImagesSat.Force = args[++i]; break;
                case "--donnees-source": Donnees.Source = args[++i]; break;
                // Essai de la touche « carte devant le jeu » : sur une fenêtre à part, et sur l'écran qu'on choisit.
                case "--fenetre": Fenetres.Titre = args[++i]; Fenetres.ToutesClasses = true; break;
                case "--ecran": Devant.EcranForce = int.Parse(args[++i]); break;
            }
        }
        return attendre;
    }

    /// <summary>Relance le programme avec les mêmes options (après un changement qui demande un redémarrage, comme la vue téléphone).</summary>
    public static void Redemarrer()
    {
        try
        {
            var a = argsOrigine.Where(x => x != "--attendre").Append("--attendre").Select(x => x.Contains(' ') ? "\"" + x + "\"" : x);
            Process.Start(new ProcessStartInfo(Environment.ProcessPath, string.Join(" ", a)) { UseShellExecute = false });
        }
        catch (Exception ex) { Journal.Erreur("redémarrage", ex); }
        Etat.SauverMaintenant();
        Sante.Raison = "redémarrage après un changement de réglage";
        Tray.Quitter();
    }
}
