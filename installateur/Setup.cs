// Installateur de Tarkov Sentinel : installe, met a jour ou desinstalle le programme, pour l'utilisateur seul (sans droits d'administrateur).
// Ecrit pour le compilateur fourni avec Windows (.NET Framework 4, present sur tout Windows 10 et 11) : le fichier Setup marche donc
// sur un PC qui n'a rien d'autre. Voir fabriquer.ps1 pour le fabriquer.
//
// Ce qu'il fait, et rien d'autre :
//   - pose le programme dans  %LOCALAPPDATA%\Programs\TarkovSentinel  (dossiers app, donnees, et dotnet s'il en faut un) ;
//   - si le .NET 10 dont le programme a besoin n'est pas deja dans Windows, le telecharge chez Microsoft, verifie la signature
//     de Microsoft sur chaque fichier de programme (.dll, .exe), et le pose dans le dossier du programme (rien n'est installe dans Windows) ;
//   - cree les raccourcis, l'inscription dans « Applications installees », et l'option « lancer avec Windows » si elle est cochee ;
//   - lance le programme une fois en mode controle pour verifier qu'il demarre, et revient en arriere si ce n'est pas le cas.
// La desinstallation enleve tout cela. Il ne touche ni au jeu, ni aux fichiers personnels, ni aux reglages de Windows ou de l'antivirus.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TarkovSentinelSetup
{
    /// <summary>Une erreur a dire telle quelle a la personne, en clair.</summary>
    class Echec : Exception { public Echec(string message) : base(message) { } }

    class Options
    {
        public bool Desinstaller, Silencieux, ForcerDotnet, SansLancer, Bureau = true, AvecWindows, ReglerF10 = true;
        public string Suite, Source, FichierJournal;
    }

    /// <summary>Ou vont les choses sur ce PC. Pour les essais (/racine-essai), tout est range sous un dossier d'essai et dans une
    /// cle de registre d'essai : le meme code, sans toucher au vrai Bureau ni a la vraie liste des applications.</summary>
    static class Lieux
    {
        public const string Nom = "Tarkov Sentinel";
        public const string Cle = "TarkovSentinel";
        public static string RacineEssai;

        public static string Dossier
        {
            get
            {
                return RacineEssai != null ? Path.Combine(RacineEssai, "Programs", Cle)
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Cle);
            }
        }
        public static string App { get { return Path.Combine(Dossier, "app"); } }
        public static string Exe { get { return Path.Combine(App, "TarkovSentinel.exe"); } }
        public static string Donnees { get { return Path.Combine(Dossier, "donnees"); } }
        public static string DotNet { get { return Path.Combine(Dossier, "dotnet"); } }
        public static string Desinstalleur { get { return Path.Combine(Dossier, "Desinstaller.exe"); } }
        public static string Bureau { get { return RacineEssai != null ? Path.Combine(RacineEssai, "Bureau") : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        public static string Menu { get { return RacineEssai != null ? Path.Combine(RacineEssai, "MenuDemarrer") : Environment.GetFolderPath(Environment.SpecialFolder.Programs); } }
        public static string CleListe { get { return RacineEssai != null ? @"Software\TarkovSentinel-Essai\Uninstall\" + Cle : @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Cle; } }
        public static string CleDemarrage { get { return RacineEssai != null ? @"Software\TarkovSentinel-Essai\Run" : @"Software\Microsoft\Windows\CurrentVersion\Run"; } }
        public static string LienBureau { get { return Path.Combine(Bureau, Nom + ".lnk"); } }
        public static string LienMenu { get { return Path.Combine(Menu, Nom + ".lnk"); } }
    }

    /// <summary>Tout ce que l'installateur fait est note, ligne par ligne (fichier installation.txt dans le dossier du programme).</summary>
    static class Notes
    {
        static readonly List<string> lignes = new List<string>();
        public static void Ecrire(string texte)
        {
            lock (lignes) lignes.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + texte);
        }
        public static string Tout() { lock (lignes) return string.Join("\r\n", lignes) + "\r\n"; }
        public static void Sauver(string fichier)
        {
            try { if (!string.IsNullOrEmpty(fichier)) File.WriteAllText(fichier, Tout(), new UTF8Encoding(true)); } catch { }
        }
    }

    // ------------------------------------------------------------------ Raccourcis de Windows (.lnk)
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder fichier, int taille, IntPtr infos, int drapeaux);
        void GetIDList(out IntPtr liste);
        void SetIDList(IntPtr liste);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder nom, int taille);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string nom);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dossier, int taille);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dossier);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int taille);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short touche);
        void SetHotkey(short touche);
        void GetShowCmd(out int commande);
        void SetShowCmd(int commande);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder icone, int taille, out int numero);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string icone, int numero);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string chemin, int reserve);
        void Resolve(IntPtr fenetre, int drapeaux);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string fichier);
    }

    static class Raccourci
    {
        public static void Creer(string lien, string cible, string dossier, string description)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lien));
            var l = (IShellLinkW)new ShellLink();
            try
            {
                l.SetPath(cible); l.SetWorkingDirectory(dossier); l.SetDescription(description); l.SetIconLocation(cible, 0);
                ((IPersistFile)l).Save(lien, false);
            }
            finally { Marshal.ReleaseComObject(l); }
        }

        /// <summary>Vers quel fichier pointe ce raccourci (null si on ne peut pas le lire).</summary>
        public static string Cible(string lien)
        {
            try
            {
                var l = (IShellLinkW)new ShellLink();
                try
                {
                    ((IPersistFile)l).Load(lien, 0);
                    var sb = new StringBuilder(520);
                    l.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                    return sb.ToString();
                }
                finally { Marshal.ReleaseComObject(l); }
            }
            catch { return null; }
        }
    }

    // ------------------------------------------------------------------ Signature de Microsoft sur un fichier
    static class Signature
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile, pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData, pSIPClientData;
            public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData, pwszURLReference;
            public uint dwProvFlags, dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr fenetre, ref Guid action, IntPtr donnees);

        /// <summary>Windows confirme-t-il que ce fichier est signe et n'a pas ete modifie depuis ? (Rien n'est demande sur Internet.)</summary>
        static bool Valide(string fichier)
        {
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var info = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = fichier };
            IntPtr pInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            IntPtr pDonnees = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
            try
            {
                Marshal.StructureToPtr(info, pInfo, false);
                var d = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)), dwUIChoice = 2 /* aucune fenetre */, fdwRevocationChecks = 0,
                    dwUnionChoice = 1 /* un fichier */, pFile = pInfo, dwStateAction = 0, dwProvFlags = 0x1010 /* sans Internet */
                };
                Marshal.StructureToPtr(d, pDonnees, false);
                return WinVerifyTrust(IntPtr.Zero, ref action, pDonnees) == 0;
            }
            finally
            {
                Marshal.DestroyStructure(pInfo, typeof(WINTRUST_FILE_INFO));
                Marshal.FreeHGlobal(pInfo); Marshal.FreeHGlobal(pDonnees);
            }
        }

        /// <summary>Le fichier porte une signature valable de Microsoft.</summary>
        public static bool DeMicrosoft(string fichier)
        {
            try
            {
                if (!Valide(fichier)) return false;
                var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(fichier));
                return c.Subject.IndexOf("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }
    }

    // ------------------------------------------------------------------ Le .NET dont le programme a besoin
    static class DotNet
    {
        public static readonly string[] Cadres = { "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App" };
        const string Adresse = "https://aka.ms/dotnet/10.0/";

        /// <summary>La version 10 la plus recente de ce morceau de .NET dans ce dossier (null = absente).</summary>
        static string Version(string dossier)
        {
            try
            {
                if (!Directory.Exists(dossier)) return null;
                return Directory.GetDirectories(dossier).Select(Path.GetFileName).Where(n => n.StartsWith("10.")).OrderBy(n => n, StringComparer.Ordinal).LastOrDefault();
            }
            catch { return null; }
        }

        /// <summary>Ce dossier .NET a-t-il tout ce qu'il faut (le lanceur et les trois morceaux, en version 10) ?</summary>
        public static bool Complet(string racine, out string detail)
        {
            var manque = new List<string>(); var vus = new List<string>();
            if (Version(Path.Combine(racine, "host", "fxr")) == null) manque.Add("le lanceur");
            foreach (var c in Cadres)
            {
                string v = Version(Path.Combine(racine, "shared", c));
                if (v == null) manque.Add(c); else vus.Add(v);
            }
            detail = manque.Count == 0 ? ".NET " + vus.Max() : "il manque " + string.Join(", ", manque);
            return manque.Count == 0;
        }

        /// <summary>Les dossiers ou Windows range son .NET (celui inscrit dans le registre, et l'endroit habituel).</summary>
        public static List<string> DossiersWindows()
        {
            var l = new List<string>();
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (var k = b.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64"))
                {
                    string d = k == null ? null : k.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrEmpty(d)) l.Add(d.TrimEnd('\\'));
                }
            }
            catch { }
            string habituel = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
            if (!l.Contains(habituel, StringComparer.OrdinalIgnoreCase)) l.Add(habituel);
            return l;
        }

        static void Telecharger(string adresse, string fichier, bool chezMicrosoft, Action<long, long> avance, out string adresseFinale)
        {
            Exception derniere = null;
            for (int essai = 1; essai <= 3; essai++)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(adresse);
                    req.UserAgent = "TarkovSentinel-Setup"; req.Timeout = 30000; req.ReadWriteTimeout = 60000; req.AllowAutoRedirect = true;
                    using (var rep = (HttpWebResponse)req.GetResponse())
                    {
                        adresseFinale = rep.ResponseUri.ToString();
                        // Le fichier doit venir d'un serveur de Microsoft, en liaison protegee (https).
                        if (chezMicrosoft && !(rep.ResponseUri.Scheme == "https" && rep.ResponseUri.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase)))
                            throw new Echec("Le téléchargement de .NET n'arrive pas d'un serveur de Microsoft (" + rep.ResponseUri.Host + ") : je l'arrête.");
                        long total = rep.ContentLength, lu = 0;
                        using (var s = rep.GetResponseStream())
                        using (var f = new FileStream(fichier, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            var tampon = new byte[81920]; int n;
                            while ((n = s.Read(tampon, 0, tampon.Length)) > 0) { f.Write(tampon, 0, n); lu += n; if (avance != null) avance(lu, total); }
                        }
                        if (total > 0 && lu != total) throw new IOException("téléchargement coupé (" + lu + " octets sur " + total + ")");
                        return;
                    }
                }
                catch (Echec) { throw; }
                catch (Exception ex) { derniere = ex; Notes.Ecrire("  telechargement, essai " + essai + " rate : " + ex.Message); Thread.Sleep(1500 * essai); }
            }
            adresseFinale = null;
            throw new Echec("Je n'ai pas pu télécharger .NET chez Microsoft. Vérifie ta connexion Internet, puis relance l'installation.\n\nDétail : "
                + (derniere == null ? "inconnu" : derniere.Message));
        }

        static void Extraire(string zip, string vers)
        {
            string racine = Path.GetFullPath(vers).TrimEnd('\\') + "\\";
            using (var a = ZipFile.OpenRead(zip))
                foreach (var e in a.Entries)
                {
                    string cible = Path.GetFullPath(Path.Combine(racine, e.FullName.Replace('/', '\\')));
                    // Un fichier d'archive ne doit jamais pouvoir s'ecrire en dehors du dossier prevu.
                    if (!cible.StartsWith(racine, StringComparison.OrdinalIgnoreCase)) throw new Echec("L'archive de .NET contient un chemin anormal : je l'arrête.");
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(cible); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(cible));
                    e.ExtractToFile(cible, true);
                }
        }

        /// <summary>
        /// Telecharge le .NET 10 chez Microsoft et le pose dans le dossier « dotnet » du programme (rien n'est installe dans Windows).
        /// Chaque fichier executable recu doit porter la signature de Microsoft, sinon rien n'est garde.
        /// </summary>
        public static void InstallerAPart(Options o, Action<string, int> dire)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
            bool microsoft = o.Source == null;
            string source = o.Source ?? Adresse;
            string tmp = Path.Combine(Lieux.Dossier, "telechargement"), neuf = Path.Combine(Lieux.Dossier, "dotnet.nouveau");
            Supprimer(tmp); Supprimer(neuf);
            Directory.CreateDirectory(tmp); Directory.CreateDirectory(neuf);
            try
            {
                // 1. Le serveur de la page avec le coeur de .NET.  2. Les fenetres de Windows, dans la meme version.  3. Le coeur seul, s'il manque encore.
                string finale;
                string zip1 = Path.Combine(tmp, "aspnetcore.zip");
                dire("Je télécharge .NET chez Microsoft (1 sur 2)...", 30);
                Telecharger(source + "aspnetcore-runtime-win-x64.zip", zip1, microsoft, (lu, total) => dire("Je télécharge .NET chez Microsoft (1 sur 2) : " + Mo(lu) + (total > 0 ? " sur " + Mo(total) : ""), 30 + (int)(total > 0 ? lu * 18 / total : 0)), out finale);
                Notes.Ecrire("  recu : " + finale + " (" + Mo(new FileInfo(zip1).Length) + ")");
                var mv = Regex.Match(finale ?? "", @"/(\d+\.\d+\.\d+)/aspnetcore-runtime-");
                string adresse2 = microsoft && mv.Success
                    ? "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/" + mv.Groups[1].Value + "/windowsdesktop-runtime-" + mv.Groups[1].Value + "-win-x64.zip"
                    : source + "windowsdesktop-runtime-win-x64.zip";
                string zip2 = Path.Combine(tmp, "windowsdesktop.zip");
                dire("Je télécharge .NET chez Microsoft (2 sur 2)...", 48);
                Telecharger(adresse2, zip2, microsoft, (lu, total) => dire("Je télécharge .NET chez Microsoft (2 sur 2) : " + Mo(lu) + (total > 0 ? " sur " + Mo(total) : ""), 48 + (int)(total > 0 ? lu * 14 / total : 0)), out finale);
                Notes.Ecrire("  recu : " + finale + " (" + Mo(new FileInfo(zip2).Length) + ")");
                dire("Je range .NET dans le dossier du programme...", 63);
                Extraire(zip1, neuf); Extraire(zip2, neuf);
                string detail;
                if (!Complet(neuf, out detail) && Version(Path.Combine(neuf, "shared", Cadres[0])) == null)
                {
                    string zip3 = Path.Combine(tmp, "runtime.zip");
                    Telecharger(source + "dotnet-runtime-win-x64.zip", zip3, microsoft, null, out finale);
                    Notes.Ecrire("  recu : " + finale + " (" + Mo(new FileInfo(zip3).Length) + ")");
                    Extraire(zip3, neuf);
                }
                if (!Complet(neuf, out detail)) throw new Echec("Le .NET reçu de Microsoft n'est pas complet (" + detail + ").");

                dire("Je vérifie la signature de Microsoft sur chaque fichier de programme...", 68);
                var executables = Directory.GetFiles(neuf, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();
                var refuses = executables.Where(f => !Signature.DeMicrosoft(f)).ToList();
                Notes.Ecrire("  signature de Microsoft : " + (executables.Count - refuses.Count) + " fichiers sur " + executables.Count);
                if (executables.Count < 100 || refuses.Count > 0)
                    throw new Echec("Un fichier de .NET n'a pas la signature de Microsoft (" + (refuses.Count > 0 ? Path.GetFileName(refuses[0]) : "trop peu de fichiers") + ") : je ne garde rien.");

                Supprimer(Lieux.DotNet);
                Directory.Move(neuf, Lieux.DotNet);
                Notes.Ecrire("  .NET range dans " + Lieux.DotNet + " (" + detail + ")");
            }
            finally { Supprimer(tmp); Supprimer(neuf); }
        }

        public static string Mo(long octets) { return (octets / 1048576.0).ToString("0.0").Replace('.', ',') + " Mo"; }

        public static void Supprimer(string dossier)
        {
            for (int i = 0; i < 6 && Directory.Exists(dossier); i++)
            {
                try { EnleverLectureSeule(dossier); Directory.Delete(dossier, true); }
                catch { Thread.Sleep(400); }
            }
        }

        static void EnleverLectureSeule(string dossier)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dossier, "*", SearchOption.AllDirectories))
                {
                    var a = File.GetAttributes(f);
                    if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, a & ~FileAttributes.ReadOnly);
                }
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ Le programme installe : en marche ? le fermer.
    static class Programme
    {
        /// <summary>Les Tarkov Sentinel en marche qui viennent de ce dossier d'installation (et seulement ceux-la).</summary>
        public static List<Process> EnMarche(string dossier)
        {
            var l = new List<Process>();
            string debut = dossier.TrimEnd('\\') + "\\";
            foreach (var p in Process.GetProcessesByName("TarkovSentinel"))
            {
                try { if (p.MainModule.FileName.StartsWith(debut, StringComparison.OrdinalIgnoreCase)) { l.Add(p); continue; } } catch { }
                p.Dispose();
            }
            return l;
        }

        /// <summary>Demande au programme de se fermer proprement (comme « Quitter » dans son menu), puis attend. Renvoie true s'il est ferme.</summary>
        public static bool Fermer(string dossier, bool forcer)
        {
            var enMarche = EnMarche(dossier);
            if (enMarche.Count == 0) return true;
            // A qui parler : le programme note son numero et le port de sa page dans donnees\en-marche.txt. On ne s'adresse a ce port
            // que si ce numero est bien celui d'un programme de ce dossier : jamais a un autre programme qui ecouterait la.
            int port = 0;
            try
            {
                var m = File.ReadAllText(Path.Combine(dossier, "donnees", "en-marche.txt")).Split('|');
                int pid, p;
                if (m.Length >= 3 && int.TryParse(m[0], out pid) && int.TryParse(m[2].Trim(), out p) && enMarche.Any(x => x.Id == pid)) port = p;
            }
            catch { }
            if (port == 0) Notes.Ecrire("  je ne sais pas sur quel port le programme ecoute : pas de demande de fermeture");
            else try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/quitter");
                req.Method = "POST"; req.ContentLength = 0; req.Timeout = 4000; req.Proxy = null;
                using (req.GetResponse()) { }
                Notes.Ecrire("  demande de fermeture envoyee au programme (port " + port + ")");
            }
            catch (Exception ex) { Notes.Ecrire("  le programme n'a pas repondu a la demande de fermeture : " + ex.Message); }
            for (int i = 0; i < 30 && EnMarche(dossier).Count > 0; i++) Thread.Sleep(500);
            if (EnMarche(dossier).Count == 0) return true;
            if (!forcer) return false;
            foreach (var p in EnMarche(dossier)) { try { p.Kill(); p.WaitForExit(5000); Notes.Ecrire("  programme arrete de force (il ne repondait pas)"); } catch { } }
            return EnMarche(dossier).Count == 0;
        }

        /// <summary>Lance le programme en mode controle : il verifie qu'il demarre sur ce PC, ecrit le resultat et s'arrete.</summary>
        public static bool Controle(out string resultat)
        {
            string fichier = Path.Combine(Lieux.Dossier, "controle.txt");
            try { File.Delete(fichier); } catch { }
            resultat = "";
            try
            {
                var psi = new ProcessStartInfo(Lieux.Exe, "--controle \"" + fichier + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Lieux.App };
                // Le programme doit trouver son .NET tout seul : on ne lui souffle rien par l'environnement.
                foreach (var v in new[] { "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT(x86)" }) if (psi.EnvironmentVariables.ContainsKey(v)) psi.EnvironmentVariables.Remove(v);
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(90000)) { try { p.Kill(); p.WaitForExit(5000); } catch { } resultat = "le programme n'a pas répondu en 90 secondes"; return false; }
                    if (File.Exists(fichier)) resultat = File.ReadAllText(fichier).Trim();
                    else resultat = "le programme s'est arrêté sans rien dire (code " + p.ExitCode + ")";
                    return p.ExitCode == 0 && resultat.StartsWith("OK ");
                }
            }
            catch (Exception ex) { resultat = ex.Message; return false; }
            finally { try { File.Delete(fichier); } catch { } }
        }
    }

    // ------------------------------------------------------------------ Installer / mettre a jour
    static class Installation
    {
        public static bool DejaLa { get { return File.Exists(Lieux.Exe); } }
        /// <summary>Vrai quand une installation ratee n'a pas pu tout remettre comme avant : la fenetre le dit au lieu de promettre le contraire.</summary>
        public static bool RetourIncomplet;

        public static string VersionInstallee()
        {
            try { return FileVersionInfo.GetVersionInfo(Lieux.Exe).ProductVersion; } catch { return null; }
        }

        static void VerifierPc()
        {
            if (!Environment.Is64BitOperatingSystem) throw new Echec("Ce PC a un Windows 32 bits. Tarkov Sentinel demande un Windows 64 bits, comme le jeu.");
            int majeur = 0;
            try { majeur = Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentMajorVersionNumber", 0) ?? 0); } catch { }
            if (majeur < 10) throw new Echec("Tarkov Sentinel demande Windows 10 ou Windows 11.");
            // Windows 11 porte encore le numero 10 : c'est le numero de construction qui les distingue (22000 et plus = Windows 11).
            string nomWindows = majeur == 10 && Environment.OSVersion.Version.Build >= 22000 ? "11" : majeur.ToString();
            Notes.Ecrire("PC : Windows " + nomWindows + " 64 bits (" + Environment.OSVersion.Version + ")");
            try
            {
                Directory.CreateDirectory(Lieux.Dossier);
                long libre = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Lieux.Dossier))).AvailableFreeSpace;
                if (libre < 600L * 1048576) throw new Echec("Il reste trop peu de place sur le disque (" + DotNet.Mo(libre) + "). Il en faut environ 600 Mo. Fais de la place, puis relance l'installation.");
            }
            catch (Echec) { throw; }
            catch (Exception ex) { throw new Echec("Je ne peux pas écrire dans " + Lieux.Dossier + " : " + ex.Message); }
        }

        static void ExtraireProgramme(string vers)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.zip"))
            {
                if (s == null) throw new Echec("Ce fichier d'installation est incomplet (le programme n'est pas dedans). Télécharge-le à nouveau.");
                // Le fichier a pu s'abimer pendant le telechargement ou l'envoi : on compare son empreinte a celle notee a la fabrication.
                string empreinte;
                using (var sha = SHA256.Create()) empreinte = BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
                if (!string.Equals(empreinte, Paquet.Empreinte, StringComparison.OrdinalIgnoreCase))
                    throw new Echec("Ce fichier d'installation est abîmé (son contenu ne correspond pas à son empreinte). Télécharge-le à nouveau.");
                s.Position = 0;
                DotNet.Supprimer(vers);
                Directory.CreateDirectory(vers);
                string racine = Path.GetFullPath(vers).TrimEnd('\\') + "\\";
                using (var a = new ZipArchive(s, ZipArchiveMode.Read))
                    foreach (var e in a.Entries)
                    {
                        string cible = Path.GetFullPath(Path.Combine(racine, e.FullName.Replace('/', '\\')));
                        if (!cible.StartsWith(racine, StringComparison.OrdinalIgnoreCase)) throw new Echec("Ce fichier d'installation est abîmé (chemin anormal).");
                        if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(cible); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(cible));
                        e.ExtractToFile(cible, true);
                    }
            }
        }

        static long Taille(string dossier)
        {
            try { return Directory.GetFiles(dossier, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); } catch { return 0; }
        }

        /// <summary>Fait toute l'installation (ou la mise a jour). Renvoie le resume a montrer. Leve Echec avec un message clair sinon.</summary>
        public static string Installer(Options o, Action<string, int> dire, Func<string, bool> demander)
        {
            Notes.Ecrire("=== Installation de " + Lieux.Nom + " " + Paquet.Version + " dans " + Lieux.Dossier + " ===");
            dire("Je regarde ce PC...", 3);
            VerifierPc();
            // Un dossier du programme deja la, meme sans son fichier principal (retire par un antivirus, par exemple), se traite comme
            // une mise a jour : on le met de cote et on pose le nouveau, sans toucher a ce qui etait inscrit dans Windows.
            bool maj = DejaLa || Directory.Exists(Lieux.App), dotnetAvant = Directory.Exists(Lieux.DotNet), donneesAvant = Directory.Exists(Lieux.Donnees);
            string avant = DejaLa ? VersionInstallee() : null;
            if (maj) Notes.Ecrire("Deja installe (version " + (avant ?? "inconnue : le fichier du programme manque") + ") : mise a jour, les donnees sont gardees");
            RetourIncomplet = false;

            if (Programme.EnMarche(Lieux.Dossier).Count > 0)
            {
                if (!demander(Lieux.Nom + " est ouvert.\n\nJe le ferme pour continuer ? (Tes quêtes sont enregistrées.)")) throw new Echec("Installation arrêtée : " + Lieux.Nom + " est resté ouvert.");
                dire("Je ferme " + Lieux.Nom + "...", 6);
                if (!Programme.Fermer(Lieux.Dossier, false))
                    throw new Echec(Lieux.Nom + " ne s'est pas fermé. Ferme-le toi-même (icône près de l'horloge, clic droit, Quitter), puis relance l'installation.");
            }

            string neuf = Path.Combine(Lieux.Dossier, "app.nouveau"), ancien = Path.Combine(Lieux.Dossier, "app.precedent");
            dire("Je pose le programme...", 10);
            ExtraireProgramme(neuf);
            if (!File.Exists(Path.Combine(neuf, "TarkovSentinel.exe"))) throw new Echec("Ce fichier d'installation est incomplet. Télécharge-le à nouveau.");

            // Mise a jour : une copie de tes quetes et de tes reglages, puis l'ancien programme est mis de cote (pour revenir en arriere).
            if (maj)
            {
                // Si le dossier « donnees » a cote du programme a ete enleve a la main, le programme a range ses donnees dans app\donnees.
                // On les remet a leur place AVANT de mettre l'ancien programme de cote : sinon elles partiraient avec lui a la fin.
                string dedans = Path.Combine(Lieux.App, "donnees");
                if (!donneesAvant && Directory.Exists(dedans))
                {
                    try { Directory.Move(dedans, Lieux.Donnees); Notes.Ecrire("Donnees trouvees dans app\\donnees : remises dans " + Lieux.Donnees); }
                    catch (Exception ex)
                    {
                        DotNet.Supprimer(neuf);
                        throw new Echec("Tes quêtes sont rangées dans le dossier du programme, et je n'arrive pas à les mettre à l'abri :\n" + ex.Message + "\n\nLa mise à jour est arrêtée. Rien n'a été changé.");
                    }
                }
                try
                {
                    string copie = Path.Combine(Lieux.Donnees, "sauvegardes", "avant-" + Paquet.Version + "-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss"));
                    foreach (var n in new[] { "etat.json", "config.json" })
                        if (File.Exists(Path.Combine(Lieux.Donnees, n))) { Directory.CreateDirectory(copie); File.Copy(Path.Combine(Lieux.Donnees, n), Path.Combine(copie, n), true); }
                    if (Directory.Exists(copie)) Notes.Ecrire("Copie de tes quetes et reglages : " + copie);
                }
                catch (Exception ex) { Notes.Ecrire("Copie des donnees ratee (" + ex.Message + ") : la mise a jour ne touche pas aux donnees de toute facon"); }
                DotNet.Supprimer(ancien);
                Directory.Move(Lieux.App, ancien);
            }
            bool reussi = false;
            try
            {
                Directory.Move(neuf, Lieux.App);
                Notes.Ecrire("Programme pose dans " + Lieux.App);

                // Le .NET : celui de Windows s'il est complet, sinon un .NET a part dans le dossier du programme.
                string detail; bool aPart = false;
                string windows = DotNet.DossiersWindows().FirstOrDefault(d => DotNet.Complet(d, out detail));
                if (DotNet.Complet(Lieux.DotNet, out detail)) { aPart = true; Notes.Ecrire(".NET : deja range avec le programme (" + detail + ")"); }
                else if (windows != null && !o.ForcerDotnet) { DotNet.Complet(windows, out detail); Notes.Ecrire(".NET : celui de Windows convient (" + detail + ", " + windows + "), rien a telecharger"); }
                else
                {
                    Notes.Ecrire(".NET : pas (ou pas tout) dans Windows, je le prends chez Microsoft");
                    DotNet.InstallerAPart(o, dire); aPart = true;
                }

                dire("Je vérifie que le programme démarre...", 74);
                string resultat;
                bool ok = Programme.Controle(out resultat);
                Notes.Ecrire("Controle de demarrage : " + resultat);
                // Quand le programme a demarre et dit lui-meme que sa page manque, le .NET marche : en telecharger un autre n'arrangerait rien.
                if (!ok && !aPart && !resultat.StartsWith("ERREUR la page du programme manque"))
                {
                    // Reparation automatique : le .NET de Windows ne suffit pas en vrai, on en pose un a part et on recommence.
                    Notes.Ecrire("Le programme ne demarre pas avec le .NET de Windows : je pose un .NET a part");
                    DotNet.InstallerAPart(o, dire); aPart = true;
                    dire("Je vérifie que le programme démarre...", 74);
                    ok = Programme.Controle(out resultat);
                    Notes.Ecrire("Controle de demarrage, deuxieme fois : " + resultat);
                }
                if (!ok) throw new Echec("Le programme est posé, mais il ne démarre pas sur ce PC :\n" + resultat + "\n\n" + (maj ? "Je remets la version d'avant." : "Je retire ce que j'ai posé."));

                // Les reglages de depart (premiere installation seulement : une mise a jour ne touche pas a tes reglages).
                Directory.CreateDirectory(Lieux.Donnees);
                string config = Path.Combine(Lieux.Donnees, "config.json");
                if (!File.Exists(config))
                {
                    File.WriteAllText(config, "{\r\n  \"ReglerCapture\": " + (o.ReglerF10 ? "true" : "false") + "\r\n}\r\n", new UTF8Encoding(false));
                    Notes.Ecrire("Reglages de depart : regler la touche de capture tout seul = " + (o.ReglerF10 ? "oui" : "non"));
                }

                dire("Je crée les raccourcis...", 84);
                const string description = "Tarkov Sentinel - Your Tactical Companion";
                Raccourci.Creer(Lieux.LienMenu, Lieux.Exe, Lieux.App, description);
                Notes.Ecrire("Raccourci du menu Demarrer : " + Lieux.LienMenu);
                bool sansBureau = false;
                if (o.Bureau)
                {
                    // L'icone du Bureau est un plus : si Windows la refuse (Bureau protege, ou range ailleurs), l'installation continue sans elle.
                    try { Raccourci.Creer(Lieux.LienBureau, Lieux.Exe, Lieux.App, description); Notes.Ecrire("Raccourci du Bureau : " + Lieux.LienBureau); }
                    catch (Exception ex) { sansBureau = true; Notes.Ecrire("Raccourci du Bureau pas cree (" + ex.Message + ") : l'installation continue sans lui"); }
                }

                // Le desinstalleur : une copie de ce fichier, dans le dossier du programme.
                string moi = Assembly.GetExecutingAssembly().Location;
                if (!string.Equals(Path.GetFullPath(moi), Path.GetFullPath(Lieux.Desinstalleur), StringComparison.OrdinalIgnoreCase)) File.Copy(moi, Lieux.Desinstalleur, true);

                dire("J'inscris le programme dans Windows...", 90);
                using (var k = Registry.CurrentUser.CreateSubKey(Lieux.CleListe))
                {
                    k.SetValue("DisplayName", Lieux.Nom);
                    k.SetValue("DisplayVersion", Paquet.Version);
                    k.SetValue("Publisher", "Tarkov Sentinel (outil gratuit, non officiel)");
                    k.SetValue("InstallLocation", Lieux.Dossier);
                    k.SetValue("DisplayIcon", Lieux.Exe);
                    k.SetValue("UninstallString", "\"" + Lieux.Desinstalleur + "\" /desinstaller");
                    k.SetValue("QuietUninstallString", "\"" + Lieux.Desinstalleur + "\" /desinstaller /silencieux");
                    k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                    k.SetValue("EstimatedSize", (int)(Taille(Lieux.Dossier) / 1024), RegistryValueKind.DWord);
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
                Notes.Ecrire("Inscrit dans les applications installees (HKCU\\" + Lieux.CleListe + ")");
                using (var k = Registry.CurrentUser.CreateSubKey(Lieux.CleDemarrage))
                {
                    if (o.AvecWindows) { k.SetValue(Lieux.Cle, "\"" + Lieux.Exe + "\" --au-demarrage"); Notes.Ecrire("Lance avec Windows : oui"); }
                    else if (!maj && k.GetValue(Lieux.Cle) != null) k.DeleteValue(Lieux.Cle, false);
                }
                reussi = true;
                DotNet.Supprimer(ancien);

                string resume = (maj ? "Mise à jour faite : " + Lieux.Nom + " " + Paquet.Version + (avant != null ? " (avant : " + avant + ")" : "") + ". Tes quêtes et tes réglages sont gardés."
                        : Lieux.Nom + " " + Paquet.Version + " est installé.")
                    + "\r\n.NET : " + (aPart ? "rangé avec le programme (rien n'est installé dans Windows)." : "celui de Windows convient.")
                    + "\r\nContrôle de démarrage : réussi."
                    + (sansBureau ? "\r\nL'icône du Bureau n'a pas pu être créée : passe par le menu Démarrer." : "");
                Notes.Ecrire("=== Termine ===");
                return resume;
            }
            finally
            {
                if (!reussi)
                {
                    // Retour en arriere : on ne laisse jamais un programme a moitie pose.
                    try
                    {
                        DotNet.Supprimer(Lieux.App); DotNet.Supprimer(neuf);
                        // Un .NET a part pose pendant cette installation ratee repart aussi : on revient a l'etat d'avant, pas a un melange.
                        if (maj && !dotnetAvant) DotNet.Supprimer(Lieux.DotNet);
                        if (maj && Directory.Exists(ancien)) { Directory.Move(ancien, Lieux.App); Notes.Ecrire("Retour en arriere : la version d'avant est remise"); }
                        else if (!maj)
                        {
                            // Premiere installation ratee : on retire ce que cette installation a pose, et rien de ce qui etait la avant.
                            if (!dotnetAvant) DotNet.Supprimer(Lieux.DotNet);
                            if (!donneesAvant) DotNet.Supprimer(Lieux.Donnees);
                            try { File.Delete(Lieux.Desinstalleur); } catch { }
                            Desinstallation.EnleverInscriptions(Lieux.Dossier, new List<string>());
                            try { if (Directory.Exists(Lieux.Dossier) && !Directory.EnumerateFileSystemEntries(Lieux.Dossier).Any()) Directory.Delete(Lieux.Dossier); } catch { }
                            Notes.Ecrire("Retour en arriere : ce qui avait ete pose est retire");
                        }
                    }
                    catch (Exception ex) { RetourIncomplet = true; Notes.Ecrire("Retour en arriere incomplet : " + ex.Message); }
                }
                Notes.Sauver(reussi || maj ? Path.Combine(Lieux.Dossier, "installation.txt") : null);
            }
        }
    }

    // ------------------------------------------------------------------ Desinstaller
    static class Desinstallation
    {
        /// <summary>Ne jamais effacer autre chose que le dossier du programme : son nom et son contenu sont controles.</summary>
        public static bool EstNotreDossier(string dossier)
        {
            try
            {
                if (string.IsNullOrEmpty(dossier)) return false;
                string d = Path.GetFullPath(dossier).TrimEnd('\\');
                if (!string.Equals(Path.GetFileName(d), Lieux.Cle, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(d, Path.GetFullPath(Lieux.Dossier).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
                return File.Exists(Path.Combine(d, "app", "TarkovSentinel.exe")) || File.Exists(Path.Combine(d, "Desinstaller.exe")) || Directory.Exists(Path.Combine(d, "donnees"));
            }
            catch { return false; }
        }

        /// <summary>Les regles du pare-feu de Windows qui portent sur notre programme (creees par Windows si la vue telephone a ete autorisee).</summary>
        public static List<string> ReglesPareFeu(string exe)
        {
            var l = new List<string>();
            try
            {
                Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (t == null) return l;
                dynamic politique = Activator.CreateInstance(t);
                foreach (dynamic regle in politique.Rules)
                {
                    try
                    {
                        string a = regle.ApplicationName as string;
                        if (a != null && string.Equals(a, exe, StringComparison.OrdinalIgnoreCase)) l.Add((string)regle.Name);
                    }
                    catch { }
                }
            }
            catch { }
            return l;
        }

        /// <summary>L'inscription dans Windows (applications installees, lancement avec Windows) et les raccourcis.</summary>
        public static void EnleverInscriptions(string dossier, List<string> reste)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(Lieux.CleDemarrage, true)) if (k != null && k.GetValue(Lieux.Cle) != null) { k.DeleteValue(Lieux.Cle, false); Notes.Ecrire("Lancement avec Windows : enleve"); } }
            catch (Exception ex) { reste.Add("le lancement avec Windows (" + ex.Message + ")"); }
            try { Registry.CurrentUser.DeleteSubKeyTree(Lieux.CleListe, false); Notes.Ecrire("Inscription dans les applications installees : enlevee"); }
            catch (Exception ex) { reste.Add("l'inscription dans les applications installées (" + ex.Message + ")"); }
            if (Lieux.RacineEssai != null)
                try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\TarkovSentinel-Essai")) if (k != null) Registry.CurrentUser.DeleteSubKeyTree(@"Software\TarkovSentinel-Essai", false); } catch { }

            foreach (var lien in new[] { Lieux.LienBureau, Lieux.LienMenu })
            {
                try
                {
                    if (!File.Exists(lien)) continue;
                    // Seulement un raccourci qui pointe vers ce programme-ci : on n'efface pas un fichier du meme nom qui serait a toi.
                    string cible = Raccourci.Cible(lien);
                    if (cible != null && cible.StartsWith(dossier.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { File.Delete(lien); Notes.Ecrire("Raccourci enleve : " + lien); }
                    else Notes.Ecrire("Raccourci laisse (il ne pointe pas vers ce programme) : " + lien);
                }
                catch (Exception ex) { reste.Add("le raccourci " + lien + " (" + ex.Message + ")"); }
            }
        }

        /// <summary>Enleve tout ce que l'installation a pose. Renvoie le compte rendu.</summary>
        public static string Faire(string dossier, bool silencieux, Action<string> dire)
        {
            var reste = new List<string>();
            Notes.Ecrire("=== Desinstallation de " + Lieux.Nom + " (" + dossier + ") ===");
            if (!EstNotreDossier(dossier)) throw new Echec("Je ne trouve pas " + Lieux.Nom + " dans " + dossier + " : je n'efface rien.");
            string exe = Path.Combine(dossier, "app", "TarkovSentinel.exe");

            dire("Je ferme " + Lieux.Nom + "...");
            if (!Programme.Fermer(dossier, true)) reste.Add("le programme tourne encore : ferme-le, puis efface le dossier " + dossier);

            dire("J'enlève l'inscription dans Windows et les raccourcis...");
            EnleverInscriptions(dossier, reste);

            // Le pare-feu : Windows y a mis une regle seulement si tu as autorise la vue telephone. L'enlever demande ton accord (fenetre de Windows).
            var regles = ReglesPareFeu(exe);
            if (regles.Count > 0)
            {
                if (silencieux || Lieux.RacineEssai != null) reste.Add("la règle du pare-feu de Windows « " + regles[0] + " » (l'enlever demande ton accord : Windows, Pare-feu, Applications autorisées)");
                else
                {
                    dire("J'enlève la règle du pare-feu (Windows te demande ton accord)...");
                    try
                    {
                        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall delete rule name=all program=\"" + exe + "\"")
                        { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
                        using (var p = Process.Start(psi)) p.WaitForExit(30000);
                        if (ReglesPareFeu(exe).Count == 0) Notes.Ecrire("Regle du pare-feu enlevee");
                        else reste.Add("la règle du pare-feu de Windows « " + regles[0] + " »");
                    }
                    catch (Win32Exception) { reste.Add("la règle du pare-feu de Windows « " + regles[0] + " » (tu as refusé la fenêtre de Windows : elle ne sert plus à rien, tu peux l'enlever dans Windows, Pare-feu, Applications autorisées)"); }
                }
            }

            dire("J'efface le dossier du programme...");
            DotNet.Supprimer(dossier);
            if (Directory.Exists(dossier)) reste.Add("le dossier " + dossier + " (un fichier est encore ouvert : efface-le à la main)");
            else Notes.Ecrire("Dossier efface : " + dossier + " (programme, donnees, sauvegardes, journaux, .NET a part)");
            try
            {
                // Le dossier « Programs » de l'utilisateur, seulement s'il est vide et que c'est nous qui l'avions cree.
                string parent = Path.GetDirectoryName(dossier.TrimEnd('\\'));
                if (Lieux.RacineEssai != null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent);
            }
            catch { }

            Notes.Ecrire(reste.Count == 0 ? "=== Tout est enleve ===" : "=== Enleve, sauf : " + string.Join(" ; ", reste) + " ===");
            return reste.Count == 0
                ? Lieux.Nom + " est désinstallé. Il ne reste rien du programme sur ce PC.\r\n\r\nLe jeu, tes captures et tes fichiers n'ont pas été touchés."
                : Lieux.Nom + " est désinstallé, sauf ceci :\r\n- " + string.Join("\r\n- ", reste);
        }
    }

    // ------------------------------------------------------------------ Les fenetres
    class Fenetre : Form
    {
        readonly Options o;
        readonly Label etat = new Label(), titre = new Label(), sousTitre = new Label(), texte = new Label();
        readonly ProgressBar barre = new ProgressBar();
        readonly CheckBox caseBureau = new CheckBox(), caseF10 = new CheckBox(), caseWindows = new CheckBox(), caseLancer = new CheckBox();
        readonly Button bouton = new Button(), fermer = new Button();
        bool enCours, fini;

        public Fenetre(Options options)
        {
            o = options;
            bool maj = !o.Desinstaller && Installation.DejaLa;
            Text = o.Desinstaller ? "Désinstaller " + Lieux.Nom : "Installation de " + Lieux.Nom;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(600, 440); BackColor = Color.FromArgb(20, 24, 29); ForeColor = Color.FromArgb(232, 234, 237);
            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }

            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(26, 20, 26, 18), AutoSize = false };
            Controls.Add(page);
            Action<Control, int> ajouter = (c, bas) => { c.AutoSize = true; c.Margin = new Padding(0, 0, 0, bas); c.MaximumSize = new Size(548, 0); page.Controls.Add(c); };

            titre.Text = "TARKOV SENTINEL"; titre.Font = new Font("Segoe UI Semibold", 20f); titre.ForeColor = Color.FromArgb(214, 178, 94);
            sousTitre.Text = "Your Tactical Companion  -  Anticipe. Oriente-toi. Survis.   (version " + Paquet.Version + ")"; sousTitre.ForeColor = Color.FromArgb(160, 168, 176);
            ajouter(titre, 0); ajouter(sousTitre, 16);

            if (o.Desinstaller)
            {
                texte.Text = "Tout ce que l'installation a posé va être enlevé :\n"
                    + "  -  le programme, et le .NET rangé avec lui ;\n"
                    + "  -  tes quêtes cochées, tes réglages, les sauvegardes et les journaux du programme ;\n"
                    + "  -  les raccourcis, l'inscription dans Windows, le lancement avec Windows ;\n"
                    + "  -  la règle du pare-feu, s'il y en a une (Windows te demandera ton accord).\n\n"
                    + "Ne sont pas touchés : le jeu, tes captures d'écran, tes fichiers, Windows.\n"
                    + "Si le programme avait mis F10 sur la capture d'écran du jeu, ce réglage du jeu reste tel quel.";
                bouton.Text = "Tout désinstaller";
            }
            else
            {
                texte.Text = maj
                    ? "Tarkov Sentinel est déjà sur ce PC (version " + (Installation.VersionInstallee() ?? "?") + ").\nCette mise à jour garde tes quêtes et tes réglages. Si elle rate, la version d'avant est remise."
                    : "Installation pour toi seul sur ce PC : pas besoin d'être administrateur, rien n'est changé dans Windows.\n"
                      + "Tout se règle tout seul : ce qu'il faut pour démarrer, le jeu ou SPT trouvés sur tes disques, les cartes et les quêtes.";
                bouton.Text = maj ? "Mettre à jour" : "Installer";
            }
            ajouter(texte, 14);

            if (!o.Desinstaller)
            {
                caseBureau.Text = "Mettre une icône sur le Bureau"; caseBureau.Checked = o.Bureau;
                caseF10.Text = "Régler la touche de capture du jeu sur F10 si elle n'est pas réglée\n(jeu fermé, avec une copie du fichier d'avant ; c'est la seule chose écrite côté jeu)"; caseF10.Checked = o.ReglerF10;
                caseWindows.Text = "Lancer Tarkov Sentinel au démarrage de Windows"; caseWindows.Checked = o.AvecWindows;
                caseLancer.Text = "Ouvrir Tarkov Sentinel à la fin"; caseLancer.Checked = !o.SansLancer;
                ajouter(caseBureau, 4);
                if (!maj) ajouter(caseF10, 4);
                ajouter(caseWindows, 4); ajouter(caseLancer, 12);
            }

            barre.Size = new Size(548, 14); barre.Margin = new Padding(0, 0, 0, 6); barre.Visible = false; page.Controls.Add(barre);
            etat.ForeColor = Color.FromArgb(160, 168, 176); ajouter(etat, 10);

            var pied = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(20, 8, 20, 10) };
            foreach (var b in new[] { fermer, bouton })
            {
                b.AutoSize = true; b.MinimumSize = new Size(130, 32); b.FlatStyle = FlatStyle.Flat; b.Margin = new Padding(8, 0, 0, 0);
                b.BackColor = Color.FromArgb(40, 46, 54); b.ForeColor = ForeColor; b.FlatAppearance.BorderColor = Color.FromArgb(90, 98, 108);
                pied.Controls.Add(b);
            }
            bouton.BackColor = Color.FromArgb(214, 178, 94); bouton.ForeColor = Color.FromArgb(20, 24, 29);
            fermer.Text = "Annuler";
            Controls.Add(pied);
            AcceptButton = bouton; CancelButton = fermer;
            bouton.Click += delegate { Lancer(); };
            fermer.Click += delegate { Close(); };
            FormClosing += (s, e) => { if (enCours) e.Cancel = true; };
        }

        void Dire(string message, int pourcent)
        {
            if (IsDisposed) return;
            try { BeginInvoke((MethodInvoker)delegate { etat.Text = message; if (pourcent >= 0) barre.Value = Math.Max(0, Math.Min(100, pourcent)); }); } catch { }
        }

        void Lancer()
        {
            if (enCours || fini) { if (fini) Close(); return; }
            enCours = true;
            o.Bureau = caseBureau.Checked; o.ReglerF10 = caseF10.Checked; o.AvecWindows = caseWindows.Checked; o.SansLancer = !caseLancer.Checked;
            bouton.Enabled = false; fermer.Enabled = false; barre.Visible = true;
            foreach (var c in new[] { caseBureau, caseF10, caseWindows, caseLancer }) c.Enabled = false;
            var fil = new Thread(Travail) { IsBackground = true };
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
        }

        void Travail()
        {
            string resume = null, erreur = null;
            try
            {
                if (o.Desinstaller) resume = Desinstallation.Faire(Lieux.Dossier, false, m => Dire(m, -1));
                else resume = Installation.Installer(o, Dire, question => (bool)Invoke((Func<bool>)(() => MessageBox.Show(this, question, Lieux.Nom, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)));
            }
            catch (Echec ex) { erreur = ex.Message; Notes.Ecrire("ECHEC : " + ex.Message.Replace("\n", " ")); }
            catch (Exception ex) { erreur = "Une erreur imprévue : " + ex.Message; Notes.Ecrire("ERREUR IMPREVUE : " + ex); }
            Notes.Sauver(o.FichierJournal);
            if (erreur != null && !o.Desinstaller && Installation.DejaLa) Notes.Sauver(Path.Combine(Lieux.Dossier, "installation.txt"));
            BeginInvoke((MethodInvoker)delegate
            {
                enCours = false; fini = true;
                barre.Value = erreur == null ? 100 : barre.Value;
                etat.Text = "";
                texte.ForeColor = erreur == null ? Color.FromArgb(150, 210, 150) : Color.FromArgb(240, 150, 140);
                texte.Text = erreur == null
                    ? resume + (o.Desinstaller ? "" : "\n\nAu premier lancement, Tarkov Sentinel télécharge les cartes et les quêtes (une minute, il faut Internet) et trouve le jeu tout seul."
                        + "\nPour le retrouver : l'icône « Tarkov Sentinel » " + (File.Exists(Lieux.LienBureau) ? "sur le Bureau ou " : "") + "dans le menu Démarrer."
                        + "\nPour l'enlever : Paramètres de Windows, Applications, Tarkov Sentinel, Désinstaller.")
                    : "Ça n'a pas marché.\n\n" + erreur + "\n\n" + (Installation.RetourIncomplet
                        ? "Attention : je n'ai pas réussi à tout remettre comme avant. Tes quêtes et tes réglages ne sont pas touchés. Relance ce fichier d'installation pour réparer."
                        : "Rien n'a été laissé à moitié fait.");
                foreach (var c in new Control[] { caseBureau, caseF10, caseWindows, caseLancer }) c.Visible = false;
                bouton.Visible = false; fermer.Enabled = true; fermer.Text = "Fermer"; AcceptButton = fermer;
                if (erreur == null && !o.Desinstaller && !o.SansLancer) Ouvrir();
            });
        }

        public static void Ouvrir()
        {
            try { Process.Start(new ProcessStartInfo(Lieux.Exe) { UseShellExecute = true, WorkingDirectory = Lieux.App }); }
            catch (Exception ex) { Notes.Ecrire("Ouverture du programme ratee : " + ex.Message); }
        }
    }

    static class Depart
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            var o = new Options();
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    switch (args[i].ToLowerInvariant())
                    {
                        case "/desinstaller": o.Desinstaller = true; break;
                        case "/suite": o.Desinstaller = true; o.Suite = args[++i]; break;
                        case "/silencieux": o.Silencieux = true; break;
                        case "/sans-lancer": o.SansLancer = true; break;
                        case "/sans-bureau": o.Bureau = false; break;
                        case "/avec-windows": o.AvecWindows = true; break;
                        case "/sans-f10": o.ReglerF10 = false; break;
                        case "/journal": o.FichierJournal = args[++i]; break;
                        // Pour les essais seulement : tout ranger sous un dossier d'essai ; prendre .NET a une autre adresse ; faire comme si Windows n'avait pas .NET.
                        case "/racine-essai": Lieux.RacineEssai = Path.GetFullPath(args[++i]); break;
                        case "/source": o.Source = args[++i]; break;
                        case "/forcer-dotnet": o.ForcerDotnet = true; break;
                    }
                }
                // L'adresse de telechargement ne se change que pendant un essai : une installation normale prend toujours .NET chez Microsoft.
                if (Lieux.RacineEssai == null) o.Source = null;
                if (Path.GetFileName(Assembly.GetExecutingAssembly().Location).StartsWith("Desinstaller", StringComparison.OrdinalIgnoreCase)) o.Desinstaller = true;

                if (o.Desinstaller) return Desinstaller(o);

                if (o.Silencieux)
                {
                    try
                    {
                        string resume = Installation.Installer(o, delegate { }, delegate { return true; });
                        Notes.Ecrire(resume.Replace("\r\n", " | "));
                        if (!o.SansLancer) Fenetre.Ouvrir();
                        return 0;
                    }
                    catch (Echec ex) { Notes.Ecrire("ECHEC : " + ex.Message.Replace("\n", " ")); return 1; }
                    catch (Exception ex) { Notes.Ecrire("ERREUR IMPREVUE : " + ex); return 2; }
                    finally { Notes.Sauver(o.FichierJournal); }
                }
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.Run(new Fenetre(o));
                return 0;
            }
            catch (Exception ex)
            {
                Notes.Ecrire("ERREUR IMPREVUE : " + ex); Notes.Sauver(o.FichierJournal);
                if (!o.Silencieux) MessageBox.Show((o.Desinstaller ? "La désinstallation" : "L'installation") + " n'a pas pu démarrer :\n\n" + ex.Message, Lieux.Nom);
                return 2;
            }
        }

        /// <summary>
        /// La desinstallation efface le dossier ou se trouve le desinstalleur lui-meme. Windows ne laisse pas un programme effacer son
        /// propre fichier : il se recopie donc dans le dossier temporaire, se relance de la-bas, et cette copie s'efface a la fin.
        /// </summary>
        static int Desinstaller(Options o)
        {
            string moi = Assembly.GetExecutingAssembly().Location;
            string dossier = o.Suite ?? Lieux.Dossier;
            if (o.Suite == null && moi.StartsWith(Lieux.Dossier.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                if (!o.Silencieux)
                {
                    try { SetProcessDPIAware(); } catch { }
                    Application.EnableVisualStyles();
                    if (MessageBox.Show("Désinstaller " + Lieux.Nom + " ?\n\nTout sera enlevé : le programme, tes quêtes cochées, tes réglages, les sauvegardes, les raccourcis.\n"
                        + "Le jeu, tes captures et tes fichiers ne sont pas touchés.", "Désinstaller " + Lieux.Nom, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return 3;
                }
                string copie = Path.Combine(Path.GetTempPath(), "TarkovSentinel-desinstallation-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                string a = "/suite \"" + dossier.TrimEnd('\\') + "\" /silencieux" + (o.Silencieux ? "" : " /dire") + (Lieux.RacineEssai != null ? " /racine-essai \"" + Lieux.RacineEssai.TrimEnd('\\') + "\"" : "")
                    + (o.FichierJournal != null ? " /journal \"" + o.FichierJournal + "\"" : "");
                try
                {
                    File.Copy(moi, copie, true);
                    Process.Start(new ProcessStartInfo(copie, a) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
                }
                catch { try { File.Delete(copie); } catch { } throw; }   // la copie ne reste pas dans le dossier temporaire si elle n'a pas pu partir
                return 0;
            }

            // Ici : lance depuis ailleurs que le dossier du programme (la copie temporaire, ou le fichier Setup avec /desinstaller).
            bool dire = Environment.GetCommandLineArgs().Any(x => x.Equals("/dire", StringComparison.OrdinalIgnoreCase));
            int code = 0; string resume;
            try
            {
                if (!o.Silencieux)
                {
                    try { SetProcessDPIAware(); } catch { }
                    Application.EnableVisualStyles();
                    Application.Run(new Fenetre(o));
                    return 0;
                }
                resume = Desinstallation.Faire(dossier, !dire, delegate { });
            }
            catch (Echec ex) { resume = ex.Message; code = 1; Notes.Ecrire("ECHEC : " + ex.Message.Replace("\n", " ")); }
            catch (Exception ex) { resume = "Une erreur imprévue : " + ex.Message; code = 2; Notes.Ecrire("ERREUR IMPREVUE : " + ex); }
            Notes.Sauver(o.FichierJournal);
            if (dire) { try { Application.EnableVisualStyles(); } catch { } MessageBox.Show(resume, Lieux.Nom, MessageBoxButtons.OK, code == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning); }
            // La copie temporaire s'efface elle-meme, une fois fermee.
            if (moi.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(moi).StartsWith("TarkovSentinel-desinstallation-", StringComparison.OrdinalIgnoreCase))
                try
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + moi + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory });
                }
                catch { }
            return code;
        }
    }
}
