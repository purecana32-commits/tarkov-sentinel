using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BarakTracker;

/// <summary>
/// La touche « carte devant le jeu ». Tu appuies : la fenêtre de la carte passe par-dessus ce que tu regardes
/// (ton jeu), sans lui prendre le clavier ni la souris. Tu rappuies : elle retourne où elle était.
///
/// Rien n'est envoyé au jeu et rien n'y est lu. La touche est un raccourci clavier ordinaire de Windows (comme la
/// touche « parler » d'un logiciel de discussion), et la carte reste une fenêtre normale posée devant : pas un
/// calque transparent dessiné dans le jeu.
/// </summary>
public static class Devant
{
    /// <summary>Les touches proposées : nom dans les réglages (le même que dans les commandes du jeu), nom à l'écran, code Windows.
    /// Pas F10 (la capture), F12 (Steam), F1, F5 ni F11 : elles servent ailleurs et Windows nous les donnerait partout.</summary>
    public static readonly (string Id, string Nom, uint Code)[] Touches =
    {
        ("F2", "F2", 0x71), ("F3", "F3", 0x72), ("F4", "F4", 0x73), ("F6", "F6", 0x75), ("F7", "F7", 0x76), ("F8", "F8", 0x77), ("F9", "F9", 0x78),
        ("Pause", "Pause", 0x13), ("Insert", "Inser", 0x2D), ("End", "Fin", 0x23), ("ScrollLock", "Arrêt défil", 0x91)
    };

    public static bool Connue(string id) => Touches.Any(t => t.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase));

    /// <summary>Windows nous a bien réservé la touche (faux : aucune touche choisie, ou un autre programme l'a déjà).</summary>
    public static volatile bool Prise;

    /// <summary>Pour les essais (--ecran) : numéro de l'écran où montrer la fenêtre (0 = le plus à gauche), au lieu de celui que tu regardes.</summary>
    public static int EcranForce = -1;

    const int IdTouche = 0x4254, WM_HOTKEY = 0x0312, MSG_REGLER = 0x8001, MSG_BASCULER = 0x8002;
    const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modificateurs, uint touche);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    static Recepteur recepteur;
    static string dernierMot;
    static readonly object verrou = new();
    static IntPtr fenetreNotee; static Fenetres.Place place;
    static int ouverture;   // 1 pendant qu'on rouvre la fenêtre de la carte

    /// <summary>Fenêtre invisible qui reçoit l'appui sur la touche. Windows exige qu'elle vive sur le fil qui a réservé
    /// la touche : tout ce qui touche à la réservation passe donc par elle.</summary>
    sealed class Recepteur : NativeWindow
    {
        public Recepteur() => CreateHandle(new CreateParams { Caption = "TarkovSentinel touches " + Program.Port, Parent = new IntPtr(-3) });

        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == WM_HOTKEY && m.WParam == (IntPtr)IdTouche) || m.Msg == MSG_BASCULER) Basculer();
            else if (m.Msg == MSG_REGLER) Reserver();
            base.WndProc(ref m);
        }
    }

    // ---------- La touche ----------
    /// <summary>À appeler une fois, sur le fil de l'icône (celui qui reçoit les messages de Windows).</summary>
    public static void Demarrer()
    {
        try { recepteur = new Recepteur(); Reserver(); if (!Prise) PrendreUneAutre(); }
        catch (Exception ex) { Journal.Erreur("touche « carte devant le jeu »", ex); }
    }

    /// <summary>La touche d'avant, quand le programme a dû en prendre une autre tout seul au démarrage ("" sinon).</summary>
    public static volatile string Remplacee = "";

    /// <summary>
    /// Au démarrage seulement : la touche voulue est déjà prise par un autre programme. Plutôt que de laisser le joueur
    /// sans touche, on en réserve une autre de la liste, on la retient et on le dit. (Dans les réglages, c'est toi qui
    /// choisis : là, rien n'est changé tout seul.)
    /// </summary>
    static void PrendreUneAutre()
    {
        var voulue = Touches.FirstOrDefault(x => x.Id.Equals(Program.Cfg.ToucheDevant ?? "", StringComparison.OrdinalIgnoreCase));
        if (voulue.Id == null || (Program.Test && !(Fenetres.ToutesClasses && ToucheCapture.EnEssai))) return;
        foreach (var id in new[] { "F8", "F7", "F6", "F4", "F3", "F2", "Pause", "ScrollLock", "Insert", "End" })
        {
            if (id.Equals(voulue.Id, StringComparison.OrdinalIgnoreCase) || ToucheCapture.Prises.Contains(id)) continue;
            var t = Touches.First(x => x.Id == id);
            if (!RegisterHotKey(recepteur.Handle, IdTouche, MOD_NOREPEAT, t.Code)) continue;
            Prise = true; Remplacee = voulue.Nom; dernierMot = t.Nom;
            Program.Cfg.ToucheDevant = t.Id; Program.Cfg.Sauver();
            Journal.Ecrire("touche « carte devant le jeu » : " + voulue.Nom + " est déjà prise par un autre programme, j'ai mis " + t.Nom + " à la place (à changer dans les réglages si tu veux)");
            Etat.Publier();
            return;
        }
    }

    public static void Arreter()
    {
        try { if (recepteur != null && Prise) UnregisterHotKey(recepteur.Handle, IdTouche); } catch { }
        Prise = false;
    }

    /// <summary>La touche a changé dans les réglages : on la réserve à nouveau.</summary>
    public static void Regler() => Poster(MSG_REGLER);

    /// <summary>Même effet qu'un appui sur la touche (bouton « Essayer », menu de l'icône).</summary>
    public static void Demander() => Poster(MSG_BASCULER);

    static void Poster(int message)
    {
        var r = recepteur;
        if (r != null) PostMessage(r.Handle, message, IntPtr.Zero, IntPtr.Zero);
    }

    static void Reserver()
    {
        if (Prise) { UnregisterHotKey(recepteur.Handle, IdTouche); Prise = false; }
        var t = Touches.FirstOrDefault(x => x.Id.Equals(Program.Cfg.ToucheDevant ?? "", StringComparison.OrdinalIgnoreCase));
        // Pendant un essai, la touche n'est réservée que si l'essai porte sur une fenêtre à lui (--fenetre) :
        // sinon un appui déplacerait ta vraie carte.
        bool essaiSansFenetre = Program.Test && !Fenetres.ToutesClasses;
        if (t.Id != null && !essaiSansFenetre) Prise = RegisterHotKey(recepteur.Handle, IdTouche, MOD_NOREPEAT, t.Code);
        string mot = t.Id == null ? "aucune" : Prise ? t.Nom : t.Nom + ", déjà prise par un autre programme (à changer dans les réglages)";
        if (!essaiSansFenetre && mot != dernierMot) { dernierMot = mot; Journal.Ecrire("touche « carte devant le jeu » : " + mot); }
        Etat.Publier();
    }

    // ---------- La fenêtre ----------
    static void Basculer()
    {
        try
        {
            IntPtr h = Fenetres.Trouver();
            if (h == IntPtr.Zero) Rouvrir();
            else if (Fenetres.EstDevant(h)) Ranger(h);
            else Montrer(h);
        }
        catch (Exception ex) { Journal.Erreur("carte devant le jeu", ex); }
    }

    static void Montrer(IntPtr h)
    {
        lock (verrou)
        {
            var ecran = EcranRegarde(h);
            place = Fenetres.Noter(h); fenetreNotee = h;
            Fenetres.MettreDevant(h, Zone(ecran.Bounds, Program.Cfg.DevantTaille));
        }
    }

    static void Ranger(IntPtr h)
    {
        lock (verrou)
        {
            Fenetres.Remettre(h, fenetreNotee == h ? place : null, Screen.FromHandle(h).Bounds);
            fenetreNotee = IntPtr.Zero; place = null;
        }
    }

    /// <summary>La fenêtre de la carte est fermée : on la rouvre, on la laisse prendre sa place habituelle
    /// (c'est là qu'elle retournera), puis on la montre.</summary>
    static void Rouvrir()
    {
        if (Program.Test || Interlocked.Exchange(ref ouverture, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                Navigateur.Ouvrir();
                IntPtr h = IntPtr.Zero;
                for (int i = 0; i < 30 && h == IntPtr.Zero; i++) { Thread.Sleep(500); h = Fenetres.Trouver(); }
                if (h == IntPtr.Zero) return;
                Thread.Sleep(1500);
                Montrer(h);
            }
            catch (Exception ex) { Journal.Erreur("carte devant le jeu", ex); }
            finally { Interlocked.Exchange(ref ouverture, 0); }
        });
    }

    /// <summary>L'écran que tu regardes : celui de la fenêtre que tu as devant toi au moment de l'appui (ton jeu, quand
    /// tu joues). On ne demande rien à cette fenêtre : Windows dit seulement sur quel écran elle se trouve.</summary>
    static Screen EcranRegarde(IntPtr carte)
    {
        if (EcranForce >= 0)
        {
            // Essai : les écrans comptés de gauche à droite, pour que le numéro veuille toujours dire la même chose.
            var ecrans = Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray();
            if (EcranForce < ecrans.Length) return ecrans[EcranForce];
        }
        IntPtr devant = GetForegroundWindow();
        return devant != IntPtr.Zero && devant != carte ? Screen.FromHandle(devant) : Screen.PrimaryScreen;
    }

    /// <summary>La place de la carte sur l'écran, selon la taille choisie dans les réglages.</summary>
    public static Rectangle Zone(Rectangle ecran, string taille)
    {
        // largeur, hauteur, bord gauche, bord haut : en parts de l'écran
        (double l, double h, double x, double y) = taille switch
        {
            "petit" => (0.30, 0.45, 0.69, 0.02),   // en haut à droite
            "moyen" => (0.45, 0.72, 0.54, 0.14),   // à droite
            _ => (0.70, 0.82, 0.15, 0.09)          // au milieu
        };
        return new Rectangle(ecran.X + (int)(ecran.Width * x), ecran.Y + (int)(ecran.Height * y), (int)(ecran.Width * l), (int)(ecran.Height * h));
    }
}
