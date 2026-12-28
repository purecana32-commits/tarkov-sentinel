using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace BarakTracker;

/// <summary>Petite icône près de l'heure : ouvrir la carte, la faire passer devant le jeu, voir le journal, ou quitter.</summary>
public class Tray : ApplicationContext
{
    static Tray instance;
    readonly NotifyIcon icone;

    public Tray()
    {
        instance = this;
        Icon ic;
        try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { ic = SystemIcons.Application; }
        // Pendant un essai, pas d'icône près de l'horloge : une deuxième icône « Tarkov Sentinel » ferait croire au joueur
        // que son programme tourne en double (et il pourrait la fermer en plein essai).
        icone = new NotifyIcon { Icon = ic, Text = "Tarkov Sentinel " + Program.Version, Visible = !Program.Test };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Ouvrir Tarkov Sentinel", null, (s, e) => Navigateur.Ouvrir());
        menu.Items.Add("Carte devant le jeu / à sa place", null, (s, e) => Devant.Demander());
        menu.Items.Add("Voir le journal du programme", null, (s, e) => OuvrirJournal());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quitter", null, (s, e) => Fermer());
        icone.ContextMenuStrip = menu;
        icone.DoubleClick += (s, e) => Navigateur.Ouvrir();
        Devant.Demarrer();   // ici : c'est ce fil qui reçoit les messages de Windows, donc l'appui sur la touche
    }

    /// <summary>Ouvre journal.txt avec le programme que Windows utilise pour les fichiers texte.</summary>
    static void OuvrirJournal()
    {
        try { Process.Start(new ProcessStartInfo(Journal.Chemin) { UseShellExecute = true }); }
        catch (Exception ex) { Journal.Erreur("ouverture du journal", ex); }
    }

    void Fermer()
    {
        Sante.Raison = "tu as choisi « Quitter » dans le menu de l'icône";
        Devant.Arreter();
        icone.Visible = false;
        icone.Dispose();
        ExitThread();
    }

    public static void Quitter()
    {
        try { if (instance != null) { instance.icone.Visible = false; } } catch { }
        Application.Exit();
    }
}
