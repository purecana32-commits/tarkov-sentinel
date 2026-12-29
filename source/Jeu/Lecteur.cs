using System.Diagnostics;
using System.Drawing;

namespace BarakTracker;

public class LigneOcr
{
    public string T; public double X1, X2, Y1, Y2;
    public double Cx => (X1 + X2) / 2;
    public double Cy => (Y1 + Y2) / 2;
}

/// <summary>Une ligne de la liste des quêtes du jeu : nom, statut, pourcentage écrit, longueur de la barre.</summary>
public class TacheLue { public string Nom, Statut, Id; public int? Texte; public double? Barre; public double Cy, X1; public int Longueur; public bool Surlignee; }

/// <summary>Un objectif d'une quête ouverte dans la liste (on a cliqué dessus dans le jeu) : son texte, son compteur écrit (1/3)
/// et le remplissage de sa petite barre. Bande = la couleur du fond de sa ligne (pour le journal).</summary>
public class ObjOuvert { public string T, Bande; public int? N, M; public double? Pct; public double Cy, X2; }

/// <summary>Le bloc « Objectif(s) » d'une quête ouverte. Y = le haut du titre ; Coupee = le bas du bloc sort de l'écran.</summary>
public class QueteOuverte { public double Y, DescY = -1; public bool Coupee; public List<ObjOuvert> Objectifs = new(); }

/// <summary>Un objectif d'un chapitre de l'histoire, tel qu'il était écrit sur la capture.
/// Fait = case cochée (null = case pas trouvée) ; Pct = remplissage de sa petite barre ; Compte = « 1/3 » si le texte a pu être lu.</summary>
public class ObjHistoire
{
    public string T { get; set; }
    public bool? Fait { get; set; }
    public bool Opt { get; set; }
    public double? Pct { get; set; }
    public string Compte { get; set; }
}

/// <summary>Un chapitre de l'histoire lu sur une capture de l'onglet Histoire.</summary>
public class ChapitreLu
{
    public string Nom { get; set; }
    public string Statut { get; set; }
    public DateTime T { get; set; }
    public List<ObjHistoire> Objectifs { get; set; } = new();
}

/// <summary>Lit une capture de la liste des quêtes du jeu (écran Personnage, onglet Quêtes) : le nom de chaque quête
/// et sa barre d'avancée. On ne regarde qu'une image que le jeu a enregistrée lui-même : rien ici ne touche au jeu.</summary>
public static class Lecteur
{

    static readonly object unSeul = new();
    static readonly HashSet<string> demandes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lecture en arrière-plan (une à la fois), pour ne jamais retarder les captures de position.</summary>
    public static void Demander(string fichier)
    {
        lock (demandes) if (!demandes.Add(fichier)) return;
        Task.Run(() => LireUne(fichier));
    }

    static void LireUne(string fichier)
    {
        lock (unSeul)
        {
            try { Lire(fichier); }
            catch (Exception ex) { Etat.InfoTaches = "Lecture de la liste des quêtes : erreur (" + ex.Message + ")"; Etat.Publier(); }
            finally { lock (demandes) demandes.Remove(fichier); }
        }
    }

    /// <summary>Plusieurs captures d'un coup : une seule tâche les lit l'une après l'autre, dans l'ordre donné.
    /// (Une tâche par capture : rien ne garantissait que la plus vieille passe avant la plus récente.)</summary>
    public static void DemanderDansLOrdre(IEnumerable<string> fichiers)
    {
        var aLire = new List<string>();
        lock (demandes) foreach (var f in fichiers) if (demandes.Add(f)) aLire.Add(f);
        if (aLire.Count > 0) Task.Run(() => { foreach (var f in aLire) LireUne(f); });
    }

    /// <summary>Cette capture attend d'être lue, ou est en train de l'être : le ménage n'y touche pas.</summary>
    public static bool EnCours(string fichier) { lock (demandes) return demandes.Contains(fichier); }

    /// <summary>À ta demande : relire les dernières captures de menu (au plus 6), de la plus vieille à la plus récente.</summary>
    public static int Relire()
    {
        var l = Captures.Menus().Take(6).Select(f => f.FullName).Reverse().ToList();
        DemanderDansLOrdre(l);
        return l.Count;
    }

    // ---------- Lecture du texte de l'image ----------
    // Le lecteur de texte fourni avec Windows, appelé par le PowerShell de Windows. Rien à installer, rien n'est envoyé sur Internet.
    // Le chemin de l'image passe par une variable d'environnement : le texte de la commande ne change jamais.
    const string Script =
        "$ErrorActionPreference='Stop';[Console]::OutputEncoding=[Text.Encoding]::UTF8;Add-Type -AssemblyName System.Runtime.WindowsRuntime;" +
        "$null=[Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime];" +
        "$null=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Foundation,ContentType=WindowsRuntime];" +
        "$null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime];" +
        "$null=[Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime];" +
        "$m=[System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'}|Select-Object -First 1;" +
        "function Wait-Op($o,[Type]$t){$k=$m.MakeGenericMethod($t).Invoke($null,@($o));$k.Wait();$k.Result};" +
        "$f=Wait-Op ([Windows.Storage.StorageFile]::GetFileFromPathAsync($env:BT_IMAGE)) ([Windows.Storage.StorageFile]);" +
        "$s=Wait-Op ($f.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream]);" +
        "$d=Wait-Op ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($s)) ([Windows.Graphics.Imaging.BitmapDecoder]);" +
        "$b=Wait-Op ($d.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap]);" +
        "$e=[Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage((New-Object Windows.Globalization.Language 'fr-FR'));" +
        "if($null -eq $e){$e=[Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()};" +
        "$r=Wait-Op ($e.RecognizeAsync($b)) ([Windows.Media.Ocr.OcrResult]);" +
        "'TAILLE '+$b.PixelWidth+' '+$b.PixelHeight;" +
        "foreach($l in $r.Lines){$x1=1e9;$x2=0;$y1=1e9;$y2=0;foreach($w in $l.Words){$q=$w.BoundingRect;" +
        "if($q.X -lt $x1){$x1=$q.X};if($q.X+$q.Width -gt $x2){$x2=$q.X+$q.Width};if($q.Y -lt $y1){$y1=$q.Y};if($q.Y+$q.Height -gt $y2){$y2=$q.Y+$q.Height}};" +
        "'L '+[int]$x1+' '+[int]$x2+' '+[int]$y1+' '+[int]$y2+' '+$l.Text};$s.Dispose()";

    /// <summary>Une seule lecture de texte à la fois (liste des quêtes ou liste des sorties), pour ne pas charger le PC pendant que tu joues.</summary>
    static readonly object lectureSeule = new();

    internal static List<LigneOcr> Ocr(string fichier, out int w, out int h, out string erreur)
    {
        w = h = 0;
        string texte = Lancer(Script, fichier, null, out erreur);
        return texte == null ? null : Decoder(texte, out w, out h, out erreur);
    }

    // La même lecture, mais sur des morceaux de l'image, chacun à sa taille. Sur une image de jeu entière (2560 × 1440),
    // le lecteur de Windows ne voit pas les petits textes : il les lit très bien sur un morceau agrandi.
    // BT_ZONES = « gauche haut largeur hauteur agrandissement » (en parts de l'image), séparés par des points-virgules.
    // Les places rendues sont celles de l'image entière.
    const string ScriptZones =
        "$ErrorActionPreference='Stop';[Console]::OutputEncoding=[Text.Encoding]::UTF8;Add-Type -AssemblyName System.Runtime.WindowsRuntime;" +
        "$null=[Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime];" +
        "$null=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Foundation,ContentType=WindowsRuntime];" +
        "$null=[Windows.Graphics.Imaging.BitmapTransform,Windows.Foundation,ContentType=WindowsRuntime];" +
        "$null=[Windows.Graphics.Imaging.BitmapBounds,Windows.Foundation,ContentType=WindowsRuntime];" +
        "$null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime];" +
        "$null=[Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime];" +
        "$m=[System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'}|Select-Object -First 1;" +
        "function Wait-Op($o,[Type]$t){$k=$m.MakeGenericMethod($t).Invoke($null,@($o));$k.Wait();$k.Result};" +
        "$f=Wait-Op ([Windows.Storage.StorageFile]::GetFileFromPathAsync($env:BT_IMAGE)) ([Windows.Storage.StorageFile]);" +
        "$s=Wait-Op ($f.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream]);" +
        "$d=Wait-Op ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($s)) ([Windows.Graphics.Imaging.BitmapDecoder]);" +
        "$e=[Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage((New-Object Windows.Globalization.Language 'fr-FR'));" +
        "if($null -eq $e){$e=[Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()};" +
        "$iw=[double]$d.PixelWidth;$ih=[double]$d.PixelHeight;" +
        "'TAILLE '+[int]$iw+' '+[int]$ih;" +
        "$c=[Globalization.CultureInfo]::InvariantCulture;$n=0;" +
        "foreach($z in $env:BT_ZONES.Split(';')){" +
        "$p=$z.Trim().Split(' ');if($p.Count -lt 5){continue};" +
        "$fx=[double]::Parse($p[0],$c);$fy=[double]::Parse($p[1],$c);$fw=[double]::Parse($p[2],$c);$fh=[double]::Parse($p[3],$c);$k=[double]::Parse($p[4],$c);" +
        "$t=New-Object Windows.Graphics.Imaging.BitmapTransform;" +
        "$t.ScaledWidth=[uint32][Math]::Round($iw*$k);$t.ScaledHeight=[uint32][Math]::Round($ih*$k);" +
        "$t.InterpolationMode=[Windows.Graphics.Imaging.BitmapInterpolationMode]::Fant;" +
        "$bb=New-Object Windows.Graphics.Imaging.BitmapBounds;" +
        "$bb.X=[uint32][Math]::Floor($iw*$k*$fx);$bb.Y=[uint32][Math]::Floor($ih*$k*$fy);" +
        "$bb.Width=[uint32][Math]::Min([Math]::Floor($iw*$k*$fw),$t.ScaledWidth-$bb.X);$bb.Height=[uint32][Math]::Min([Math]::Floor($ih*$k*$fh),$t.ScaledHeight-$bb.Y);" +
        "$t.Bounds=$bb;" +
        "$b=Wait-Op ($d.GetSoftwareBitmapAsync([Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8,[Windows.Graphics.Imaging.BitmapAlphaMode]::Premultiplied,$t,[Windows.Graphics.Imaging.ExifOrientationMode]::IgnoreExifOrientation,[Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)) ([Windows.Graphics.Imaging.SoftwareBitmap]);" +
        "$r=Wait-Op ($e.RecognizeAsync($b)) ([Windows.Media.Ocr.OcrResult]);" +
        "'Z '+$n;$n++;" +
        "foreach($l in $r.Lines){$x1=1e9;$x2=0;$y1=1e9;$y2=0;foreach($mot in $l.Words){$q=$mot.BoundingRect;" +
        "if($q.X -lt $x1){$x1=$q.X};if($q.X+$q.Width -gt $x2){$x2=$q.X+$q.Width};if($q.Y -lt $y1){$y1=$q.Y};if($q.Y+$q.Height -gt $y2){$y2=$q.Y+$q.Height}};" +
        "'L '+[int](($bb.X+$x1)/$k)+' '+[int](($bb.X+$x2)/$k)+' '+[int](($bb.Y+$y1)/$k)+' '+[int](($bb.Y+$y2)/$k)+' '+$l.Text};" +
        "$b.Dispose()};$s.Dispose()";

    /// <summary>Lit le texte d'une image par morceaux (voir ScriptZones). Les morceaux sont donnés du plus sûr au moins sûr :
    /// un texte déjà lu dans un morceau n'est pas repris d'un morceau suivant.</summary>
    internal static List<LigneOcr> OcrZones(string fichier, string zones, out int w, out int h, out string erreur)
    {
        w = h = 0;
        string texte = Lancer(ScriptZones, fichier, zones, out erreur);
        if (texte == null) return null;
        // Chaque morceau commence par une ligne « Z numéro » : on lit ses lignes à part, puis on réunit sans doublon.
        var garde = new List<LigneOcr>();
        bool entete = true;
        foreach (var bloc in Regex.Split(texte, @"(?m)^Z \d+\r?$"))
        {
            // Avant le premier morceau : la taille de l'image entière.
            if (entete) { entete = false; if (Decoder(bloc, out w, out h, out erreur) == null) return null; continue; }
            foreach (var l in Lignes(bloc))
                if (!garde.Any(g => MemeEndroit(g, l))) garde.Add(l);
        }
        return garde;
    }

    /// <summary>Deux lignes lues au même endroit de l'image (elles se recouvrent pour une bonne part).</summary>
    static bool MemeEndroit(LigneOcr a, LigneOcr b)
    {
        double lx = Math.Min(a.X2, b.X2) - Math.Max(a.X1, b.X1), ly = Math.Min(a.Y2, b.Y2) - Math.Max(a.Y1, b.Y1);
        if (lx <= 0 || ly <= 0) return false;
        double petite = Math.Min((a.X2 - a.X1) * (a.Y2 - a.Y1), (b.X2 - b.X1) * (b.Y2 - b.Y1));
        return petite > 0 && lx * ly / petite > 0.4;
    }

    /// <summary>Lance le lecteur de texte de Windows sur une image et rend ce qu'il écrit. null = la lecture a raté (erreur dit pourquoi).</summary>
    static string Lancer(string script, string fichier, string zones, out string erreur)
    {
        erreur = null;
        string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(ps)) { erreur = "le lecteur de texte de Windows est introuvable"; return null; }
        var psi = new ProcessStartInfo(ps)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("-NoProfile"); psi.ArgumentList.Add("-NonInteractive"); psi.ArgumentList.Add("-Command"); psi.ArgumentList.Add(script);
        psi.Environment["BT_IMAGE"] = fichier;
        if (zones != null) psi.Environment["BT_ZONES"] = zones;
        lock (lectureSeule)
        {
            using var p = Process.Start(psi);
            // Le jeu passe avant : la lecture tourne en priorité basse.
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            var sortie = p.StandardOutput.ReadToEndAsync(); var err = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } erreur = "la lecture a pris trop de temps"; return null; }
            return sortie.Result;
        }
    }

    /// <summary>Ce que le lecteur de texte a rendu : la taille de l'image, puis une ligne de texte par ligne (avec sa place dans l'image).</summary>
    internal static List<LigneOcr> Decoder(string texte, out int w, out int h, out string erreur)
    {
        w = h = 0; erreur = null;
        foreach (var brut in (texte ?? "").Split('\n'))
        {
            if (!brut.StartsWith("TAILLE ")) continue;
            var t = brut.TrimEnd('\r').Split(' ');
            if (t.Length >= 3) { int.TryParse(t[1], out w); int.TryParse(t[2], out h); }
        }
        if (w <= 0 || h <= 0) { erreur = "le lecteur de texte de Windows n'a rien rendu"; return null; }
        return Lignes(texte);
    }

    /// <summary>Les lignes de texte (« L gauche droite haut bas texte ») dans ce que le lecteur a rendu.</summary>
    static List<LigneOcr> Lignes(string texte)
    {
        var l = new List<LigneOcr>();
        foreach (var brut in (texte ?? "").Split('\n'))
        {
            string ligne = brut.TrimEnd('\r');
            if (!ligne.StartsWith("L ")) continue;
            var t = ligne.Split(' ', 6);
            if (t.Length < 6) continue;
            if (double.TryParse(t[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var x1) && double.TryParse(t[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var x2)
                && double.TryParse(t[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var y1) && double.TryParse(t[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var y2))
                l.Add(new LigneOcr { X1 = x1, X2 = x2, Y1 = y1, Y2 = y2, T = t[5].Trim() });
        }
        return l;
    }

    // ---------- Noms ----------
    public static string Norm(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in (s ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    internal static int Ecart(string a, string b)
    {
        var d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int prec = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int t = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prec + (a[i - 1] == b[j - 1] ? 0 : 1));
                prec = t;
            }
        }
        return d[b.Length];
    }

    /// <summary>Retrouve la quête d'après le nom lu sur l'image. actives = quêtes déjà en cours (pour départager deux quêtes du même nom).</summary>
    public static string Trouver(string nom, ICollection<string> actives)
    {
        string n = Norm(nom);
        if (n.Length < 3) return null;
        var exacts = Donnees.Quetes.Values.Where(q => q.Id != null && Norm(q.Nom) == n).Select(q => q.Id).ToList();
        if (exacts.Count == 1) return exacts[0];
        if (exacts.Count > 1) { var a = exacts.Where(actives.Contains).ToList(); return a.Count == 1 ? a[0] : null; }
        // Une lettre mal lue : on accepte le nom le plus proche, s'il est seul à être aussi proche.
        int max = Math.Max(1, n.Length / 8), meilleur = int.MaxValue, nb = 0; string id = null;
        foreach (var q in Donnees.Quetes.Values)
        {
            if (q.Id == null) continue;
            string m = Norm(q.Nom);
            if (Math.Abs(m.Length - n.Length) > max) continue;
            int e = Ecart(n, m);
            if (e > max) continue;
            if (e < meilleur) { meilleur = e; id = q.Id; nb = 1; } else if (e == meilleur) nb++;
        }
        return nb == 1 ? id : null;
    }

    // ---------- Repérage de la liste dans l'image ----------
    static int Lum(Bitmap b, int x, int y) { var c = b.GetPixel(x, y); return (c.R + c.G + c.B) / 3; }

    /// <summary>Mesure la barre d'avancée d'une ligne : fond très sombre, partie remplie claire. Renvoie un pourcentage, ou null.</summary>
    static (double pct, int longueur)? Barre(Bitmap b, double cy, double cx, double s)
    {
        int W = b.Width, H = b.Height, pont = Math.Max(1, (int)Math.Round(2 * s));
        int xa = Math.Max(0, (int)(cx - 200 * s)), xb = Math.Min(W - 1, (int)(cx + 200 * s));
        var pcts = new List<double>(); var longueurs = new List<int>();
        for (int y = (int)(cy + 12 * s); y <= cy + 36 * s && y < H; y++)
        {
            if (y < 0) continue;
            // La plus longue suite de points « barre » sur cette ligne de l'image. Un ou deux points flous
            // (à la jointure entre la partie remplie et le fond) ne coupent pas la suite.
            int debut = -1, fin = -1, mieux = -1, longueur = 0, trou = 0;
            for (int x = xa; x <= xb + 1; x++)
            {
                bool dedans = false;
                if (x <= xb) { int l = Lum(b, x, y); dedans = l <= 18 || l >= 50; }
                if (dedans) { if (debut < 0) debut = x; fin = x; trou = 0; continue; }
                if (debut < 0) continue;
                if (x <= xb && ++trou <= pont) continue;
                int len = fin - debut + 1;
                if (len > longueur) { longueur = len; mieux = debut; }
                debut = -1; trou = 0;
            }
            // Dans le jeu, la barre fait toujours la même taille (225 points sur un écran de 1440 de haut).
            if (longueur < 190 * s || longueur > 262 * s) continue;
            int plein = 0, total = 0;
            for (int x = mieux + 2; x < mieux + longueur - 1; x++) { total++; if (Lum(b, x, y) >= 50) plein++; }
            if (total > 0) { pcts.Add(Math.Min(100, 100.0 * plein / total)); longueurs.Add(longueur); }
        }
        if (pcts.Count < 3) return null;
        pcts.Sort(); longueurs.Sort();
        return (pcts[pcts.Count / 2], longueurs[longueurs.Count / 2]);
    }

    /// <summary>Cherche l'en-tête « Quête / Statut / Progression » puis les lignes dessous. null = ce n'est pas la liste des quêtes.</summary>
    public static List<TacheLue> Reperer(List<LigneOcr> lignes, int w, int h, string fichier)
    {
        double s = h / 1440.0;
        LigneOcr hq = null, hs = null, hp = null;
        foreach (var l in lignes)
        {
            string n = Norm(l.T);
            if (n == "quete" && hq == null) hq = l;
            else if (n.StartsWith("statut") && n.Length <= 8 && hs == null) hs = l;
            else if (n == "progression" && hp == null) hp = l;
        }
        if (hq == null || hp == null || Math.Abs(hq.Cy - hp.Cy) > 25 * s || hp.Cx <= hq.Cx) return null;
        double droite = hs != null && hs.X1 > hq.Cx ? hs.X1 : hp.X1;
        var noms = lignes.Where(l => l.Y1 > hq.Y2 + 10 * s && l.Y1 < 0.95 * h && l.X1 >= hq.Cx - 0.16 * w && l.X1 < hq.Cx && l.X2 < droite && Norm(l.T).Length >= 3)
            .OrderBy(l => l.Cy).ToList();
        var taches = new List<TacheLue>();
        LigneOcr prec = null;
        foreach (var l in noms)
        {
            // Un nom trop long pour une seule ligne : le jeu l'écrit sur deux lignes, on les recolle.
            if (prec != null && l.Cy - prec.Cy < 45 * s) { var t0 = taches[^1]; t0.Nom += " " + l.T; t0.Cy = (t0.Cy + l.Cy) / 2; prec = l; continue; }
            taches.Add(new TacheLue { Nom = l.T, Cy = l.Cy, X1 = l.X1 });
            prec = l;
        }
        Bitmap bmp = null;
        try
        {
            try
            {
                using var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var img = Image.FromStream(fs);
                bmp = new Bitmap(img);   // copie en mémoire : le fichier est relâché tout de suite
            }
            catch { bmp = null; }
            foreach (var t in taches)
            {
                if (hs != null)
                {
                    var st = lignes.Where(l => Math.Abs(l.Cx - hs.Cx) < 0.05 * w && Math.Abs(l.Cy - t.Cy) < 40 * s).OrderBy(l => Math.Abs(l.Cy - t.Cy)).FirstOrDefault();
                    t.Statut = st?.T;
                }
                foreach (var l in lignes.Where(l => Math.Abs(l.Cx - hp.Cx) < 0.06 * w && l.Cy > t.Cy - 55 * s && l.Cy < t.Cy + 12 * s))
                {
                    var m = Regex.Match(l.T, @"(\d{1,3})\s*%");
                    if (m.Success && int.TryParse(m.Groups[1].Value, out int v) && v <= 100) { t.Texte = v; break; }
                }
                if (bmp != null) { var mb = Barre(bmp, t.Cy, hp.Cx, s); if (mb != null) { t.Barre = mb.Value.pct; t.Longueur = mb.Value.longueur; } }
                // La ligne sur laquelle on a cliqué (quête ouverte) a un fond clair : on regarde juste à gauche du nom.
                if (bmp != null)
                {
                    var lums = new List<int>();
                    for (int x = (int)(t.X1 - 14 * s); x <= t.X1 - 5 * s; x++)
                        foreach (int dy in new[] { -5, 0, 5 })
                        {
                            int y = (int)(t.Cy + dy * s);
                            if (x >= 0 && x < bmp.Width && y >= 0 && y < bmp.Height) lums.Add(Lum(bmp, x, y));
                        }
                    lums.Sort();
                    t.Surlignee = lums.Count > 0 && lums[lums.Count / 2] >= 110;
                }
            }
            // Toutes les barres ont la même taille : une mesure d'une autre taille est une erreur, on l'écarte.
            var tailles = taches.Where(t => t.Barre != null).Select(t => t.Longueur).OrderBy(x => x).ToList();
            if (tailles.Count > 0)
            {
                int med = tailles[tailles.Count / 2];
                foreach (var t in taches) if (t.Barre != null && Math.Abs(t.Longueur - med) > Math.Max(4, 0.04 * med)) t.Barre = null;
            }
        }
        finally { bmp?.Dispose(); }
        return taches;
    }

    // ---------- Onglet Histoire : un chapitre et ses objectifs ----------
    /// <summary>La case à cocher devant un objectif : un carré clair. Cochée = il y a du clair à l'intérieur.
    /// null = pas de case sur cette ligne (c'est la suite du texte de l'objectif d'au-dessus).</summary>
    static bool? Case(Bitmap b, double hx, double cy, double s)
    {
        int xa = Math.Max(0, (int)(hx + 34 * s)), xb = Math.Min(b.Width - 1, (int)(hx + 80 * s));
        int ya = Math.Max(0, (int)(cy - 18 * s)), yb = Math.Min(b.Height - 1, (int)(cy + 18 * s));
        int x1 = int.MaxValue, x2 = -1, y1 = int.MaxValue, y2 = -1;
        for (int y = ya; y <= yb; y++)
            for (int x = xa; x <= xb; x++)
                if (Lum(b, x, y) >= 150) { if (x < x1) x1 = x; if (x > x2) x2 = x; if (y < y1) y1 = y; if (y > y2) y2 = y; }
        if (x2 < 0) return null;
        int lw = x2 - x1 + 1, lh = y2 - y1 + 1;
        if (lw < 18 * s || lw > 36 * s || lh < 18 * s || lh > 36 * s) return null;
        int m = Math.Max(4, (int)Math.Round(6 * s)), clairs = 0, total = 0;
        for (int y = y1 + m; y <= y2 - m; y++)
            for (int x = x1 + m; x <= x2 - m; x++) { total++; if (Lum(b, x, y) >= 110) clairs++; }
        return total > 0 && clairs > 0.06 * total;
    }

    /// <summary>La petite barre à droite d'un objectif qui se compte (0/3) : fond noir, partie remplie claire.</summary>
    static double? PetiteBarre(Bitmap b, double x0, double cy, double s, double xMax, double lmin = 85, double lmax = 140)
    {
        int xa = Math.Max(0, (int)x0), xb = Math.Min(b.Width - 1, (int)Math.Min(xMax, x0 + 420 * s));
        var pcts = new List<double>();
        for (int y = (int)(cy - 7 * s); y <= cy + 7 * s; y++)
        {
            if (y < 0 || y >= b.Height) continue;
            int debut = -1;
            for (int x = xa; x <= xb + 1; x++)
            {
                bool dedans = false;
                if (x <= xb) { int l = Lum(b, x, y); dedans = l <= 9 || l >= 50; }
                if (dedans) { if (debut < 0) debut = x; continue; }
                if (debut < 0) continue;
                int len = x - debut;
                if (len >= lmin * s && len <= lmax * s)
                {
                    int plein = 0, total = 0;
                    for (int k = debut + 1; k < x - 1; k++) { total++; if (Lum(b, k, y) >= 50) plein++; }
                    if (total > 0) pcts.Add(Math.Min(100, 100.0 * plein / total));
                    break;
                }
                debut = -1;
            }
        }
        if (pcts.Count < 3) return null;
        pcts.Sort();
        return pcts[pcts.Count / 2];
    }

    /// <summary>Cherche « CHAPITRE », le nom dessous, puis les lignes sous « Objectifs principaux » et « Objectifs optionnels ».
    /// null = ce n'est pas l'onglet Histoire.</summary>
    public static ChapitreLu RepererHistoire(List<LigneOcr> lignes, int w, int h, string fichier)
    {
        double s = h / 1440.0;
        LigneOcr chap = null, pri = null, opt = null;
        foreach (var l in lignes)
        {
            string n = Norm(l.T);
            if (n == "chapitre" && chap == null) chap = l;
            else if (n == "objectifsprincipaux" && pri == null) pri = l;
            else if (n == "objectifsoptionnels" && opt == null) opt = l;
        }
        if (chap == null || (pri == null && opt == null)) return null;
        var nom = lignes.Where(l => l != chap && Math.Abs(l.X1 - chap.X1) < 30 * s && l.Y1 >= chap.Y2 - 4 * s && l.Y1 < chap.Y2 + 70 * s).OrderBy(l => l.Y1).FirstOrDefault();
        if (nom == null || Norm(nom.T).Length < 2) return null;
        var c = new ChapitreLu { Nom = nom.T.Trim() };
        var st = lignes.Where(l => l != nom && Math.Abs(l.Cy - nom.Cy) < 50 * s && l.X1 > 0.5 * w && l.X1 < 0.67 * w).OrderBy(l => Math.Abs(l.Cy - nom.Cy)).FirstOrDefault();
        c.Statut = st?.T.Trim() ?? "";
        var tete = pri ?? opt;
        double hx = tete.X1;
        var corps = lignes.Where(l => l != pri && l != opt && l.Y1 > tete.Y2 && l.Y1 < 0.93 * h && l.X1 > hx + 25 * s && l.X1 < hx + 130 * s && l.X2 < 0.67 * w)
            .OrderBy(l => l.Cy).ToList();
        Bitmap bmp = null;
        try
        {
            try
            {
                using var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var img = Image.FromStream(fs);
                bmp = new Bitmap(img);
            }
            catch { bmp = null; }
            foreach (var l in corps)
            {
                bool optionnel = opt != null && l.Cy > opt.Cy;
                bool? coche = bmp != null ? Case(bmp, hx, l.Cy, s) : null;
                string texte = l.T.Trim();
                // La case à cocher est parfois lue comme une lettre devant le texte : on l'enlève.
                if (l.X1 < hx + 70 * s) { int e = texte.IndexOf(' '); if (e > 0 && e <= 2) texte = texte.Substring(e + 1).Trim(); }
                if (texte.Length == 0) continue;
                // Pas de case sur cette ligne : c'est la suite du texte de l'objectif d'au-dessus.
                if (bmp != null && coche == null && c.Objectifs.Count > 0 && c.Objectifs[^1].Opt == optionnel) { c.Objectifs[^1].T += " " + texte; continue; }
                var o = new ObjHistoire { T = texte, Fait = coche, Opt = optionnel };
                if (bmp != null) { var p = PetiteBarre(bmp, l.X2 + 6 * s, l.Cy, s, 0.66 * w); if (p != null) o.Pct = Math.Round(p.Value); }
                foreach (var x in lignes.Where(x => x != l && Math.Abs(x.Cy - l.Cy) < 14 * s && x.X1 > l.X2 && x.X1 < 0.66 * w))
                {
                    var mc = Regex.Match(x.T, @"(\d+)\s*/\s*(\d+)");
                    if (mc.Success) { o.Compte = mc.Groups[1].Value + "/" + mc.Groups[2].Value; break; }
                }
                c.Objectifs.Add(o);
            }
        }
        finally { bmp?.Dispose(); }
        return c.Objectifs.Count > 0 ? c : null;
    }

    // ---------- Une quête ouverte dans la liste : ses objectifs et leurs compteurs ----------
    static readonly Regex ReCompte = new(@"^\D{0,2}(\d{1,3})\s*/\s*(\d{1,3})\D{0,2}$", RegexOptions.Compiled);

    /// <summary>Quand on clique sur une quête dans la liste, le jeu l'ouvre : sous le titre « Objectif(s) », une ligne par objectif,
    /// avec une petite barre et le compteur exact (1/3). null = aucune quête n'est ouverte sur cette image.</summary>
    public static QueteOuverte RepererOuverte(List<LigneOcr> lignes, int w, int h, string fichier)
    {
        double s = h / 1440.0;
        var tete = lignes.Where(l => { string n = Norm(l.T); return (n == "objectifs" || n == "objectif" || n == "objectives" || n == "objective") && l.X1 < 0.12 * w && l.Y1 < 0.93 * h; })
            .OrderBy(l => l.Y1).FirstOrDefault();
        if (tete == null) return null;
        // La fin des objectifs : le titre suivant, écrit au même endroit à gauche (« Équipement initial », « Récompenses »).
        var suivant = lignes.Where(l => l != tete && Math.Abs(l.X1 - tete.X1) < 14 * s && l.Y1 > tete.Y2 && l.Y1 < 0.95 * h).OrderBy(l => l.Y1).FirstOrDefault();
        double fin = suivant != null ? suivant.Y1 : 0.955 * h;
        var ouv = new QueteOuverte { Y = tete.Y1, Coupee = suivant == null };
        // Le texte de description de la quête commence toujours au même endroit, à droite de l'image : il sert à vérifier quelle quête est ouverte.
        var desc = lignes.Where(l => Math.Abs(l.X1 - (tete.X1 + 417 * s)) < 22 * s && l.Y2 < tete.Y1).OrderBy(l => l.Y1).ToList();
        // On garde le premier bloc de description collé au titre (en remontant, sans trou de plus de 90 points).
        double haut = -1, yPrec = tete.Y1;
        for (int i = desc.Count - 1; i >= 0; i--) { if (yPrec - desc[i].Y2 > 260 * s) break; haut = desc[i].Cy; yPrec = desc[i].Y1; }
        ouv.DescY = haut;
        var dans = lignes.Where(l => l.Y1 > tete.Y2 - 2 && l.Y2 < fin + 2 && l.X1 > tete.X1 + 40 * s && l.X2 < 0.67 * w).ToList();
        var comptes = dans.Where(l => ReCompte.IsMatch(l.T.Trim())).ToList();
        var textes = dans.Where(l => !comptes.Contains(l) && Norm(l.T).Length >= 3).OrderBy(l => l.Cy).ToList();
        var groupes = new List<List<LigneOcr>>();
        foreach (var l in textes)
        {
            // Un objectif trop long est écrit sur deux lignes serrées ; deux objectifs sont bien plus écartés.
            if (groupes.Count > 0 && l.Cy - groupes[^1][^1].Cy < 44 * s) groupes[^1].Add(l);
            else groupes.Add(new List<LigneOcr> { l });
        }
        Bitmap bmp = null;
        try
        {
            try
            {
                using var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var img = Image.FromStream(fs);
                bmp = new Bitmap(img);
            }
            catch { bmp = null; }
            foreach (var g in groupes)
            {
                var o = new ObjOuvert { Cy = (g[0].Cy + g[^1].Cy) / 2, X2 = g.Max(l => l.X2) };
                string t = string.Join(" ", g.Select(l => l.T.Trim()));
                // Le petit dessin devant le texte est parfois lu comme un signe : on l'enlève.
                int e = t.IndexOf(' ');
                if (e > 0 && e <= 2 && !t.Substring(0, e).Any(char.IsLetterOrDigit)) t = t.Substring(e + 1).Trim();
                o.T = t;
                var c = comptes.Where(l => Math.Abs(l.Cy - o.Cy) < 24 * s && l.X1 > o.X2).OrderBy(l => l.X1).FirstOrDefault();
                if (c != null)
                {
                    var m = ReCompte.Match(c.T.Trim());
                    if (int.TryParse(m.Groups[1].Value, out int n1) && int.TryParse(m.Groups[2].Value, out int n2) && n2 > 0) { o.N = n1; o.M = n2; }
                }
                if (bmp != null)
                {
                    o.Pct = PetiteBarre(bmp, o.X2 + 6 * s, o.Cy, s, 0.66 * w, 215, 275);
                    // La couleur du fond de la ligne, notée dans le journal (pour apprendre à quoi ressemble un objectif fini).
                    int x = (int)(tete.X1 + 150 * s), y = (int)o.Cy;
                    if (x >= 0 && x < bmp.Width && y >= 0 && y < bmp.Height) { var px = bmp.GetPixel(x, y); o.Bande = px.R + "," + px.G + "," + px.B; }
                }
                ouv.Objectifs.Add(o);
            }
        }
        finally { bmp?.Dispose(); }
        return ouv;
    }

    /// <summary>Relie les lignes lues aux objectifs de la quête (même ordre que dans le jeu). Résultat : objectif → compteur exact.
    /// null = ça ne colle pas avec cette quête (pas le même nombre d'objectifs, ou un compteur sur un autre total) : on ne touche à rien.</summary>
    static Dictionary<string, int> Associer(QueteInfo q, QueteOuverte ouv, out string pourquoi)
    {
        pourquoi = null;
        var lus = ouv.Objectifs; var objs = q.Objectifs;
        if (lus.Count == 0) { pourquoi = "aucun objectif lu"; return null; }
        if (lus.Count != objs.Count && !(ouv.Coupee && lus.Count < objs.Count)) { pourquoi = lus.Count + " objectif(s) lus sur l'image, " + objs.Count + " dans mes données"; return null; }
        var r = new Dictionary<string, int>();
        for (int i = 0; i < lus.Count; i++)
        {
            var l = lus[i]; var o = objs[i]; int max = Math.Max(1, o.Nb);
            if (l.M != null && l.M != max) { pourquoi = "le compteur lu (" + l.N + "/" + l.M + ") ne va pas avec « " + o.Texte + " » (sur " + max + ")"; return null; }
            if (o.Id == null) continue;
            int? v = null;
            if (l.N != null && l.M != null && l.N <= l.M)
            {
                // Le chiffre écrit et la barre doivent dire la même chose.
                if (l.Pct == null || Math.Abs(l.Pct.Value - 100.0 * l.N.Value / max) <= 15) v = l.N;
            }
            else if (l.Pct != null && max <= 30)
            {
                // Chiffre pas lu (le zéro barré du jeu) : la barre seule, si elle tombe bien sur un cran.
                int k = (int)Math.Round(l.Pct.Value * max / 100.0);
                if (Math.Abs(l.Pct.Value - 100.0 * k / max) <= Math.Max(1.5, 30.0 / max) / (max == 1 ? 3 : 1)) v = k;
            }
            if (v != null) r[o.Id] = v.Value;
        }
        return r;
    }

    // ---------- Du pourcentage du jeu aux objectifs ----------
    // Dans le jeu, le pourcentage d'une quête est la moyenne de l'avancée de ses objectifs
    // (vérifié : « va à tel endroit » pas fait + 1 eau livrée sur 3 = 16 %).
    // On cherche toutes les façons d'obtenir ce pourcentage. Résultat : pour chaque objectif, les valeurs possibles.
    // null = aucune façon ; tableau vide = trop de cas pour conclure.
    // connus = les compteurs lus en clair sur la même image (quête ouverte) : seules les façons qui les respectent comptent.
    static HashSet<int>[] Resoudre(List<ObjInfo> objs, int? texte, double? barre, List<int[]> solutions = null, Dictionary<string, int> connus = null)
    {
        int n = objs.Count;
        if (n == 0) return null;
        var N = objs.Select(o => Math.Max(1, o.Nb)).ToArray();
        double cas = 1;
        foreach (int x in N) { cas *= x + 1; if (cas > 300000) return Array.Empty<HashSet<int>>(); }
        var sets = Enumerable.Range(0, n).Select(_ => new HashSet<int>()).ToArray();
        // Un objet de quête ne peut pas être livré avant d'avoir été trouvé : le n-ième « livrez l'objet »
        // ne dépasse jamais le n-ième « obtenez l'objet » de la même quête.
        var paires = new List<(int trouver, int livrer)>();
        var lt = Enumerable.Range(0, n).Where(i => objs[i].Type == "findQuestItem").ToList();
        var ll = Enumerable.Range(0, n).Where(i => objs[i].Type == "giveQuestItem").ToList();
        if (lt.Count == ll.Count) for (int i = 0; i < lt.Count; i++) if (N[lt[i]] == N[ll[i]]) paires.Add((lt[i], ll[i]));
        var v = new int[n]; bool trouve = false;
        while (true)
        {
            double somme = 0;
            for (int i = 0; i < n; i++) somme += (double)v[i] / N[i];
            double pct = 100 * somme / n;
            bool ok = (texte == null || Math.Abs(Math.Floor(pct + 1e-6) - texte.Value) < 0.5 || Math.Abs(Math.Round(pct) - texte.Value) < 0.5)
                && (barre == null || Math.Abs(pct - barre.Value) <= 2.0);
            if (ok) foreach (var (a, b) in paires) if (v[b] > v[a]) { ok = false; break; }
            if (ok && connus != null) for (int i = 0; i < n; i++) if (objs[i].Id != null && connus.TryGetValue(objs[i].Id, out int cx) && Math.Min(cx, N[i]) != v[i]) { ok = false; break; }
            if (ok && solutions != null && solutions.Count < 6) solutions.Add((int[])v.Clone());
            if (ok) { trouve = true; for (int i = 0; i < n; i++) sets[i].Add(v[i]); }
            int k = 0;
            while (k < n && ++v[k] > N[k]) { v[k] = 0; k++; }
            if (k == n) break;
        }
        return trouve ? sets : null;
    }

    /// <summary>Ce qui est sûr d'après le pourcentage : objectif → valeur (0 = pas fait, 1 = fait, ou le compteur).
    /// On ne garde que ce qui est vrai que le jeu compte ou non les objectifs facultatifs.</summary>
    public static Dictionary<string, int> Certains(QueteInfo q, int? texte, double? barre, Dictionary<string, int> connus = null)
    {
        var sur = new Dictionary<string, int>();
        if (texte == null && barre == null) return sur;
        var tous = q.Objectifs.Where(o => o.Id != null).ToList();
        var oblig = tous.Where(o => !o.Opt).ToList();
        bool deux = oblig.Count > 0 && oblig.Count != tous.Count;
        var a = Resoudre(tous, texte, barre, null, connus);
        var b = deux ? Resoudre(oblig, texte, barre, null, connus) : null;
        if ((a != null && a.Length == 0) || (b != null && b.Length == 0)) return sur;
        foreach (var o in tous)
        {
            int ia = tous.IndexOf(o), ib = oblig.IndexOf(o);
            int? va = a != null && a[ia].Count == 1 ? a[ia].First() : null;
            int? vb = b != null && ib >= 0 && b[ib].Count == 1 ? b[ib].First() : null;
            int? v;
            if (!deux) v = va;
            else if (a != null && b != null) v = va != null && vb != null && va == vb ? va : null;
            else if (a != null) v = va;
            else v = vb;
            if (v != null) sur[o.Id] = v.Value;
        }
        return sur;
    }

    /// <summary>Quand le pourcentage du jeu peut s'expliquer de 2 ou 3 façons, on les écrit en clair
    /// (« soit 1/3 pour …, soit 1/3 pour … ») pour que tu choisisses la bonne. Sinon null.</summary>
    public static string Possibles(QueteInfo q, int? texte, double? barre)
    {
        var objs = q.Objectifs.Where(o => o.Id != null && !o.Opt).ToList();
        if (objs.Count == 0 || objs.Count > 6) return null;
        var sol = new List<int[]>();
        var r = Resoudre(objs, texte, barre, sol);
        if (r == null || r.Length == 0 || sol.Count < 2 || sol.Count > 3) return null;
        string Court(string t) { t = (t ?? "").Trim(); return t.Length <= 38 ? t : t.Substring(0, 37).TrimEnd() + "…"; }
        string Une(int[] v)
        {
            var morceaux = new List<string>();
            for (int i = 0; i < objs.Count; i++)
            {
                if (v[i] == 0) continue;
                int max = Math.Max(1, objs[i].Nb);
                morceaux.Add((max > 1 ? v[i] + "/" + max + " pour « " : "fait : « ") + Court(objs[i].Texte) + " »");
            }
            return morceaux.Count == 0 ? "rien de fait" : string.Join(" et ", morceaux);
        }
        return "soit " + string.Join(" ; soit ", sol.Select(Une));
    }

    // ---------- Lecture d'une capture ----------
    internal static bool Attendre(string f)
    {
        // Le jeu peut encore être en train d'écrire l'image : on attend que sa taille ne bouge plus.
        long prec = -1;
        for (int i = 0; i < 25; i++)
        {
            try
            {
                using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long t = fs.Length;
                if (t > 0 && t == prec) return true;
                prec = t;
            }
            catch { }
            Thread.Sleep(300);
        }
        return File.Exists(f);
    }

    static string S(int n) => n > 1 ? "s" : "";

    static void Lire(string fichier)
    {
        // La capture vient du jeu : si un autre mode était choisi à la main, on revient à celui du jeu avant de ranger quoi que ce soit.
        try { Etat.RevenirAuModeDuJeu(File.GetCreationTime(fichier)); } catch { }
        if (!File.Exists(fichier)) return;
        DateTime t; try { t = File.GetCreationTime(fichier); } catch { t = DateTime.Now; }
        if (t > DateTime.Now || t.Year < 2020) t = DateTime.Now;
        string heure = t.ToString("HH:mm");
        lock (Etat.Verrou) { if (t > Etat.S.DerniereLecture) Etat.S.DerniereLecture = t; }
        string mode; lock (Etat.Verrou) mode = Etat.Mode;
        if (mode == "SPT") { Etat.InfoTaches = "SPT : ton profil est déjà lu tout seul, pas besoin de capture de la liste."; Etat.Publier(true); return; }
        if (!Attendre(fichier)) return;
        var lignes = Ocr(fichier, out int w, out int h, out string erreur);
        if (lignes == null) { Etat.InfoTaches = "Capture de " + heure + " : " + erreur + "."; Etat.Publier(true); return; }
        var taches = Reperer(lignes, w, h, fichier);
        if (taches == null)
        {
            // Pas la liste des quêtes annexes : c'est peut-être un chapitre de l'onglet Histoire.
            var chap = RepererHistoire(lignes, w, h, fichier);
            if (chap != null)
            {
                chap.T = t;
                lock (Etat.Verrou)
                {
                    if (Etat.Mode != mode) return;
                    if (Etat.S.Remises.TryGetValue(mode, out var remise0) && t < remise0) return;
                    if (!Etat.S.HistoireMode.TryGetValue(mode, out var hm)) Etat.S.HistoireMode[mode] = hm = new Dictionary<string, ChapitreLu>();
                    hm[Norm(chap.Nom)] = chap;
                    int no = chap.Objectifs.Count;
                    Etat.InfoTaches = "Chapitre de l'histoire lu sur la capture de " + heure + " : " + chap.Nom + " (" + no + " objectif" + S(no) + ").";
                    Etat.LectureT = DateTime.Now;
                    Etat.LectureTexte = "📖 Chapitre de l'histoire lu : " + chap.Nom + ".";
                }
                Etat.Publier(true);
                Voix.Dire("J'ai lu ton chapitre : " + chap.Nom + ".");
                Captures.JeterLue(fichier);
                return;
            }
            Etat.InfoTaches = "Capture hors raid de " + heure + " : je n'y vois ni la liste des quêtes (onglet Annexes) ni un chapitre (onglet Histoire). Dans le jeu : Personnage, puis Quêtes.";
            Etat.Publier(true);
            return;
        }
        int reconnues = 0, ajoutees = 0, changes = 0;
        var inconnues = new List<string>(); var details = new List<string>();
        // Une quête est peut-être ouverte sur l'image (on a cliqué dessus dans le jeu) : ses objectifs y sont écrits avec leur compteur exact.
        QueteOuverte ouv = null;
        try { ouv = RepererOuverte(lignes, w, h, fichier); } catch { ouv = null; }
        string nomOuverte = null, noteOuverte = null;
        lock (Etat.Verrou)
        {
            if (Etat.Mode != mode) return;
            if (Etat.S.Remises.TryGetValue(mode, out var remise) && t < remise) return;
            var quetes = Etat.QuetesMode(); var coches = Etat.CochesDuMode(); var compteurs = Etat.CompteursDuMode();
            if (!Etat.S.AvanceeMode.TryGetValue(mode, out var avancee)) Etat.S.AvanceeMode[mode] = avancee = new Dictionary<string, Avancee>();
            var actives = quetes.Where(kv => kv.Value.S == "active").Select(kv => kv.Key).ToHashSet();
            // Sur cette image, combien de lignes ont un chiffre écrit qui dit la même chose que la barre : la preuve que la mesure est juste.
            int accords = taches.Count(x => x.Barre != null && x.Texte != null && Math.Abs(x.Barre.Value - x.Texte.Value) <= 3);
            // On ne retire de l'avancée que d'après une capture toute fraîche, et jamais d'après une image d'avant le dernier raid.
            bool fraiche = (DateTime.Now - t).TotalMinutes < 20 && !(Etat.Debut != null && Etat.Debut.Value > t);
            double s = h / 1440.0;
            foreach (var tl in taches) tl.Id = Trouver(tl.Nom, actives);

            // La quête ouverte : la dernière ligne reconnue au-dessus du bloc « Objectif(s) ». On vérifie que c'est bien elle :
            // sa ligne est surlignée, ou le texte de description commence juste dessous.
            TacheLue ouverte = null;
            if (ouv != null)
            {
                var cand = taches.Where(x => x.Id != null && Donnees.Quetes.ContainsKey(x.Id) && x.Cy < ouv.Y).OrderByDescending(x => x.Cy).FirstOrDefault();
                bool desc = cand != null && ouv.DescY > 0 && ouv.DescY - cand.Cy > 55 * s && ouv.DescY - cand.Cy < 135 * s;
                if (cand != null && (cand.Surlignee || desc)) ouverte = cand;
                Journal.Ecrire("quête ouverte sur l'image : " + (cand == null ? "nom pas reconnu" : Donnees.Quetes[cand.Id].Nom + (cand.Surlignee ? " (ligne surlignée)" : "") + (desc ? " (description juste dessous)" : "") + (ouverte == null ? " -> pas sûr, je ne m'en sers pas" : ""))
                    + " | " + string.Join(" ; ", ouv.Objectifs.Select(x => "« " + x.T + " » " + (x.N != null ? x.N + "/" + x.M : "?") + " barre=" + (x.Pct?.ToString("0.0") ?? "?") + " fond=" + x.Bande)));
                if (ouverte == null) noteOuverte = "une quête est ouverte sur l'image, mais je ne suis pas sûr de laquelle : je n'ai pas touché à ses compteurs";
            }

            // Pose une valeur sur un objectif (0 = pas fait, le total = fait). Monter : toujours. Baisser : seulement si c'est permis.
            void Poser(QueteInfo q, ObjInfo o, int valeur, bool baisseOk, string source)
            {
                int max = Math.Max(1, o.Nb), v = Math.Clamp(valeur, 0, max);
                bool fait = v >= max, avant = coches.Contains(o.Id);
                int cAvant = avant ? max : compteurs.TryGetValue(o.Id, out var c0) ? Math.Min(c0, max) : 0;
                if (v < cAvant && !baisseOk) return;
                if (fait) coches.Add(o.Id); else coches.Remove(o.Id);
                if (o.Nb > 1) { if (v == 0) compteurs.Remove(o.Id); else compteurs[o.Id] = v; }
                if (fait != avant || (o.Nb > 1 && cAvant != v))
                {
                    changes++;
                    string val = o.Nb > 1 ? v + "/" + o.Nb : fait ? "fait" : "pas fait";
                    details.Add(q.Nom + " : " + val);
                    Journal.Ecrire(source + " : " + q.Nom + " -> « " + o.Texte + " » = " + val + " (avant : " + (o.Nb > 1 ? cAvant + "/" + o.Nb : avant ? "fait" : "pas fait") + ")");
                }
            }

            foreach (var tl in taches)
            {
                if (tl.Id == null || !Donnees.Quetes.TryGetValue(tl.Id, out var q))
                {
                    // Sous une quête ouverte, il y a sa description et ses récompenses : ce ne sont pas des noms de quête.
                    if (ouv == null || tl.Cy < (ouverte?.Cy ?? ouv.Y - 420 * s)) inconnues.Add(tl.Nom);
                    continue;
                }
                if (Norm(tl.Statut).Contains("echou")) continue;
                reconnues++;
                // La liste du jeu ne montre que les quêtes en cours : une quête qu'on ne connaissait pas est ajoutée.
                // Une quête que le programme croit finie n'est pas rouverte par une simple image.
                if (!quetes.TryGetValue(tl.Id, out var st)) { quetes[tl.Id] = new QStat { S = "active", T = t }; ajoutees++; }
                else if (st.S != "active") continue;

                // La quête ouverte : ses compteurs sont écrits en clair, on les recopie tels quels.
                Dictionary<string, int> connus = null;
                if (tl == ouverte)
                {
                    connus = Associer(q, ouv, out string pourquoi);
                    nomOuverte = q.Nom;
                    if (connus == null)
                    {
                        noteOuverte = "la quête ouverte (" + q.Nom + ") ne colle pas avec mes données (" + pourquoi + ") : je n'ai pas touché à ses compteurs";
                        Journal.Ecrire("quête ouverte : " + q.Nom + " pas utilisée : " + pourquoi);
                    }
                    else foreach (var kv in connus) if (Donnees.Objectifs.TryGetValue(kv.Key, out var oo)) Poser(q, oo, kv.Value, fraiche, "quête ouverte");
                }

                // La barre se mesure au point près ; le chiffre écrit peut être mal lu. On se fie donc à la barre,
                // et le chiffre écrit ne sert qu'à confirmer quand il dit la même chose.
                double? barre = tl.Barre; int? texte = tl.Texte;
                double? pct = barre ?? texte;
                if (pct == null) continue;
                bool accord = barre != null && texte != null && Math.Abs(barre.Value - texte.Value) <= 3;
                // Barre complètement vide : le « 0 % » écrit ne se lit jamais (le zéro barré du jeu). On la croit quand même
                // si, sur la même image, au moins une autre ligne prouve que la mesure des barres est juste.
                bool zeroSur = barre != null && barre.Value < 0.6 && texte == null && accords >= 1;
                var av = new Avancee { P = Math.Round(pct.Value, 1), T = t };
                avancee[tl.Id] = av;
                Journal.Ecrire("liste : " + q.Nom + " | écrit=" + (texte?.ToString() ?? "?") + " % | barre=" + (barre?.ToString("0.0") ?? "?") + " %" + (accord ? " | d'accord" : zeroSur ? " | zéro sûr" : ""));
                if (barre == null) continue;   // sans la barre, on affiche le chiffre mais on ne touche à aucun objectif
                // Ajouter de l'avancée : la barre suffit. En retirer (décocher, baisser un compteur) : seulement si le chiffre écrit
                // confirme la barre (ou barre vide sûre), et sur une capture toute fraîche. Sinon l'écran te le signale et c'est toi qui corriges.
                foreach (var kv in Certains(q, accord ? texte : null, barre, connus))
                    if (Donnees.Objectifs.TryGetValue(kv.Key, out var o)) Poser(q, o, kv.Value, (accord || zeroSur) && fraiche, "liste");
                // Ce qui est coché ne donne toujours pas le pourcentage du jeu : on écrit les explications possibles.
                var oblig = q.Objectifs.Where(x => x.Id != null && !x.Opt).ToList();
                double local = oblig.Count == 0 ? 0 : 100 * oblig.Sum(x => coches.Contains(x.Id) ? 1.0 : x.Nb > 1 && compteurs.TryGetValue(x.Id, out var cx) ? Math.Min(1.0, cx / (double)x.Nb) : 0) / oblig.Count;
                if (Math.Abs(local - barre.Value) > 3) av.Aide = Possibles(q, accord ? texte : null, barre);
            }
            bool ouverteLue = nomOuverte != null && noteOuverte == null;
            Etat.InfoTaches = "Liste des quêtes lue sur la capture de " + heure + " : " + reconnues + " quête" + S(reconnues)
                + (ajoutees > 0 ? ", " + ajoutees + " ajoutée" + S(ajoutees) : "")
                + (ouverteLue ? ", compteurs lus dans la quête ouverte (" + nomOuverte + ")" : "")
                + (changes > 0 ? ", " + changes + " objectif" + S(changes) + " mis à jour (" + string.Join(" ; ", details.Take(6)) + ")" : "")
                + (noteOuverte != null ? ". Attention : " + noteOuverte : "")
                + (inconnues.Count > 0 ? ". Pas reconnu : " + string.Join(", ", inconnues.Take(5)) : "") + ".";
            if (reconnues > 0)
            {
                if (t > Etat.S.DerniereListe) Etat.S.DerniereListe = t;
                Etat.LectureT = DateTime.Now;
                Etat.LectureTexte = "📷 Liste des quêtes lue : " + reconnues + " quête" + S(reconnues)
                    + (ajoutees > 0 ? ", " + ajoutees + " ajoutée" + S(ajoutees) : "")
                    + (ouverteLue ? ", compteurs de " + nomOuverte + " lus" : "")
                    + (changes > 0 ? ", " + changes + " objectif" + S(changes) + " mis à jour" : "") + ".";
            }
        }
        if (reconnues == 0)
        {
            Etat.InfoTaches = "Capture de " + heure + " : j'ai vu la liste des quêtes, mais aucun nom que je connais" + (inconnues.Count > 0 ? " (" + string.Join(", ", inconnues.Take(5)) + ")" : "") + ".";
            Etat.Publier(true);
            return;
        }
        Guide.Recalculer();
        Etat.Publier(true);
        Voix.Dire("J'ai lu ta liste : " + reconnues + " quête" + S(reconnues) + "."
            + (nomOuverte != null && noteOuverte == null ? " Compteurs lus pour " + nomOuverte + "." : "")
            + (changes > 0 ? " " + changes + " objectif" + S(changes) + " mis à jour." : ""));
        // L'image a servi : comme les autres captures, elle part si le ménage automatique est activé.
        Captures.JeterLue(fichier);
    }
}
