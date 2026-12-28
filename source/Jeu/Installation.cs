using Microsoft.Win32;

namespace BarakTracker;

/// <summary>
/// Où le jeu est installé sur ce PC, trouvé tout seul. Le jeu officiel : par Steam (dans n'importe quelle bibliothèque
/// Steam) ou par le lanceur de Battlestate Games. SPT : cherché sur les disques, parce qu'il ne s'inscrit nulle part.
/// On lit seulement le registre de Windows, la liste des bibliothèques Steam et des noms de dossiers.
/// </summary>
public static class Installation
{
    static List<string> connus = new();
    static DateTime vus = DateTime.MinValue;
    static readonly object verrou = new();

    /// <summary>Pour les essais (--disques) : les dossiers à fouiller à la place des disques du PC, séparés par des
    /// points-virgules. Ce PC d'essai n'a alors pas de jeu officiel.</summary>
    public static string DisquesForce;

    /// <summary>Les dossiers du jeu officiel qui existent (celui qui contient « Logs »). Recherché au plus une fois par minute.</summary>
    public static List<string> DossiersJeuOfficiel()
    {
        if (DisquesForce != null) return new List<string>();
        lock (verrou)
        {
            if ((DateTime.Now - vus).TotalSeconds < 60) return connus;
            var l = new List<string>();
            void Aj(string d)
            {
                try { if (!string.IsNullOrWhiteSpace(d) && Directory.Exists(d) && !l.Contains(d, StringComparer.OrdinalIgnoreCase)) l.Add(d); } catch { }
            }
            foreach (var steam in BibliothequesSteam()) Aj(Path.Combine(steam, "steamapps", "common", "Escape from Tarkov", "build"));
            Aj(Registre(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov", "InstallLocation"));
            Aj(@"C:\Battlestate Games\Escape from Tarkov");
            connus = l; vus = DateTime.Now;
            return l;
        }
    }

    static string Registre(RegistryKey racine, string cle, string valeur)
    {
        try { using var k = racine.OpenSubKey(cle); return k?.GetValue(valeur) as string; }
        catch { return null; }
    }

    /// <summary>Le dossier de Steam, plus les autres bibliothèques que le joueur a ajoutées (autre disque).</summary>
    static List<string> BibliothequesSteam()
    {
        var l = new List<string>();
        string steam = Registre(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
            ?? Registre(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        steam = steam.Replace('/', '\\');
        l.Add(steam);
        try
        {
            string liste = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(liste))
                foreach (Match m in Regex.Matches(File.ReadAllText(liste), "\"path\"\\s+\"([^\"]+)\""))
                {
                    string d = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (!l.Contains(d, StringComparer.OrdinalIgnoreCase)) l.Add(d);
                }
        }
        catch { }
        return l;
    }

    // ---------- SPT ----------
    static List<string> spt;
    static DateTime sptVus = DateTime.MinValue;
    static readonly object verrouSpt = new();

    /// <summary>Dossiers de Windows et de matériel où SPT n'est jamais : on ne les fouille pas.</summary>
    static readonly HashSet<string> Ignores = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData", "Users", "Recovery", "PerfLogs",
        "System Volume Information", "MSOCache", "Intel", "AMD", "NVIDIA", "Drivers", "OneDriveTemp", "node_modules"
    };

    /// <summary>Un dossier SPT : le jeu (EscapeFromTarkov.exe) avec BepInEx et le serveur SPT à côté. Le jeu officiel n'a pas BepInEx.</summary>
    public static bool EstSpt(string d)
    {
        try
        {
            if (!File.Exists(Path.Combine(d, "EscapeFromTarkov.exe")) || !Directory.Exists(Path.Combine(d, "BepInEx"))) return false;
            return new[] { "SPT_Runtime", "SPT", "SPT_Data", "Aki_Data", "user" }.Any(x => Directory.Exists(Path.Combine(d, x)));
        }
        catch { return false; }
    }

    /// <summary>
    /// Les dossiers SPT de ce PC. Si le dossier des journaux SPT est imposé dans les réglages, c'est lui et lui seul.
    /// Sinon ils sont cherchés sur les disques : au plus toutes les 10 minutes (toutes les 30 tant qu'il n'y en a aucun).
    /// Celui qui a servi en dernier est donné en premier.
    /// </summary>
    public static List<string> DossiersSpt()
    {
        string j = Program.Cfg.DossierJournauxSpt;
        if (!string.IsNullOrWhiteSpace(j))
        {
            string racine = Path.GetDirectoryName(j.TrimEnd('\\', '/'));
            return racine == null ? new List<string>() : new List<string> { racine };
        }
        // Essai sur un dossier de journaux imposé : un monde fermé, on ne va pas fouiller le vrai PC.
        if (!string.IsNullOrEmpty(JournauxJeu.Force) && DisquesForce == null) return new List<string>();
        lock (verrouSpt)
        {
            bool perime = spt == null || (DateTime.Now - sptVus).TotalMinutes > (spt.Count > 0 ? 10 : 30) || spt.Any(d => !Directory.Exists(d));
            if (perime)
            {
                var avant = spt;
                var trouves = ChercherSpt();
                spt = trouves.OrderByDescending(d => { try { return Directory.GetLastWriteTime(Path.Combine(d, "Logs")); } catch { return DateTime.MinValue; } }).ToList();
                sptVus = DateTime.Now;
                if (avant == null || !avant.SequenceEqual(spt, StringComparer.OrdinalIgnoreCase))
                    Journal.Ecrire("SPT : " + (spt.Count == 0 ? "pas trouvé sur ce PC" : "trouvé tout seul dans " + string.Join(" et ", spt)));
            }
            return spt;
        }
    }

    /// <summary>Fouille les disques fixes (trois dossiers de profondeur), plus le Bureau, Documents et Téléchargements.
    /// On ne regarde que des noms de dossiers : aucun fichier n'est ouvert.</summary>
    static List<string> ChercherSpt()
    {
        var l = new List<string>();
        var faits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Voir(string d, int profondeur)
        {
            if (l.Count >= 6 || string.IsNullOrEmpty(d) || !faits.Add(d.TrimEnd('\\'))) return;
            if (EstSpt(d)) { l.Add(d.TrimEnd('\\')); return; }
            if (profondeur <= 0) return;
            try
            {
                foreach (var s in new DirectoryInfo(d).EnumerateDirectories())
                {
                    if (s.Name.StartsWith('$') || s.Name.StartsWith('.') || Ignores.Contains(s.Name)) continue;
                    if ((s.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                    Voir(s.FullName, profondeur - 1);
                }
            }
            catch { }   // dossier interdit ou disque retiré : on passe
        }
        if (DisquesForce != null)
        {
            foreach (var d in DisquesForce.Split(';', StringSplitOptions.RemoveEmptyEntries)) Voir(d, 3);
            return l;
        }
        foreach (var disque in DriveInfo.GetDrives())
            try { if (disque.DriveType == DriveType.Fixed && disque.IsReady) Voir(disque.RootDirectory.FullName, 3); } catch { }
        foreach (var d in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        }) Voir(d, 2);
        return l;
    }

    /// <summary>Dans les dossiers SPT de ce PC, le premier sous-dossier de cette liste qui existe (réglages, profils). null = aucun.</summary>
    public static string DansSpt(params string[] sousDossiers)
    {
        foreach (var racine in DossiersSpt())
        {
            string d = sousDossiers.Select(c => Path.Combine(racine, c)).FirstOrDefault(Directory.Exists);
            if (d != null) return d;
        }
        return null;
    }
}
