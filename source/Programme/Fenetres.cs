using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BarakTracker;

/// <summary>
/// La fenêtre de la carte (celle du navigateur, jamais celle du jeu) : la trouver, la poser sur un écran,
/// la faire passer devant puis la remettre à sa place. Toujours sans lui donner la main : le clavier et la
/// souris restent à ce que tu avais devant toi.
/// </summary>
public static class Fenetres
{
    /// <summary>Le début du titre de la fenêtre de la carte. Pour les essais, --fenetre en impose un autre.</summary>
    public static string Titre = "Tarkov Sentinel";
    /// <summary>Pour les essais (--fenetre) : la fenêtre cherchée n'est pas forcément celle d'un navigateur.</summary>
    public static bool ToutesClasses;

    /// <summary>Où était la fenêtre avant de passer devant, pour l'y remettre.</summary>
    public sealed class Place
    {
        /// <summary>Sa place à l'écran (fenêtre agrandie : toute la zone libre de son écran).</summary>
        public Rectangle Zone;
        /// <summary>Elle était réduite dans la barre des tâches.</summary>
        public bool Reduite;
        internal WINDOWPLACEMENT Brut;
    }

    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Gauche, Haut, Droite, Bas; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWPLACEMENT { public int length, flags, showCmd; public Point ptMin, ptMax; public RECT rcNormal; }

    const int SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7, GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8;
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    static readonly IntPtr HWND_BOTTOM = new(1), HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);

    delegate bool Rappel(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Rappel r, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int quoi);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr apres, int x, int y, int cx, int cy, uint drapeaux);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int commande);

    /// <summary>La fenêtre de la carte, si elle est ouverte (IntPtr.Zero sinon).</summary>
    public static IntPtr Trouver()
    {
        // La fenêtre de la carte porte exactement ce titre. Une fenêtre de navigateur dont le titre ne fait que commencer
        // pareil (une recherche « tarkov sentinel », une page GitHub) ne sert que s'il n'y a pas de titre exact.
        IntPtr exact = IntPtr.Zero, proche = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            if (!IsWindowVisible(h)) return true;
            if (!ToutesClasses)
            {
                var c = new StringBuilder(80); GetClassName(h, c, 80);
                if (!c.ToString().StartsWith("Chrome_WidgetWin")) return true;
            }
            var t = new StringBuilder(200); GetWindowText(h, t, 200);
            string titre = t.ToString();
            if (titre.Equals(Titre, StringComparison.OrdinalIgnoreCase)) { exact = h; return false; }
            if (proche == IntPtr.Zero && titre.StartsWith(Titre, StringComparison.OrdinalIgnoreCase)) proche = h;
            return true;
        }, IntPtr.Zero);
        return exact != IntPtr.Zero ? exact : proche;
    }

    /// <summary>Attend que la fenêtre de la carte soit ouverte (12 secondes au plus), puis la pose à cet endroit.</summary>
    public static void PlacerSurEcran(Rectangle zone)
    {
        for (int essai = 0; essai < 24; essai++)
        {
            Thread.Sleep(500);
            IntPtr h = Trouver();
            if (h == IntPtr.Zero) continue;
            ShowWindow(h, SW_SHOWNOACTIVATE);
            SetWindowPos(h, IntPtr.Zero, zone.X, zone.Y, zone.Width, zone.Height, SWP_NOZORDER | SWP_NOACTIVATE);
            return;
        }
    }

    /// <summary>La fenêtre est-elle en ce moment « toujours devant » ?</summary>
    public static bool EstDevant(IntPtr h) => (GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

    /// <summary>Retient où est la fenêtre.</summary>
    public static Place Noter(IntPtr h)
    {
        var p = new Place { Reduite = IsIconic(h) };
        p.Brut.length = Marshal.SizeOf<WINDOWPLACEMENT>();
        GetWindowPlacement(h, ref p.Brut);
        if (p.Reduite || IsZoomed(h)) p.Zone = Screen.FromHandle(h).WorkingArea;
        else if (GetWindowRect(h, out RECT r)) p.Zone = Rectangle.FromLTRB(r.Gauche, r.Haut, r.Droite, r.Bas);
        return p;
    }

    /// <summary>Fait passer la fenêtre par-dessus tout le reste, à cet endroit, sans lui donner la main.</summary>
    public static void MettreDevant(IntPtr h, Rectangle zone)
    {
        ShowWindow(h, SW_SHOWNOACTIVATE);   // la sort de la barre des tâches ou de l'agrandi
        SetWindowPos(h, HWND_TOPMOST, zone.X, zone.Y, zone.Width, zone.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    /// <summary>Remet la fenêtre où elle était. Sans place retenue : sur un autre écran que celui qu'elle occupe,
    /// ou derrière les autres fenêtres s'il n'y a qu'un écran.</summary>
    public static void Remettre(IntPtr h, Place place, Rectangle ecranOccupe)
    {
        SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        if (place != null && place.Reduite)
        {
            var b = place.Brut;
            b.length = Marshal.SizeOf<WINDOWPLACEMENT>(); b.flags = 0; b.showCmd = SW_SHOWMINNOACTIVE;
            SetWindowPlacement(h, ref b);
            return;
        }
        Rectangle zone = place != null ? place.Zone
            : Screen.AllScreens.FirstOrDefault(s => !s.Bounds.IntersectsWith(ecranOccupe))?.WorkingArea ?? Rectangle.Empty;
        // Sa place est sur l'écran où elle vient d'être montrée : elle repasse derrière, sinon elle resterait devant le jeu.
        bool derriere = zone.IsEmpty || zone.IntersectsWith(ecranOccupe);
        uint drapeaux = SWP_NOACTIVATE | (zone.IsEmpty ? SWP_NOMOVE | SWP_NOSIZE : 0) | (derriere ? 0 : SWP_NOZORDER);
        SetWindowPos(h, derriere ? HWND_BOTTOM : IntPtr.Zero, zone.X, zone.Y, zone.Width, zone.Height, drapeaux);
    }
}
