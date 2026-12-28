namespace BarakTracker;

/// <summary>Le journal du programme (donnees\journal.txt) : ce qu'il a vu et fait, ligne par ligne, pour pouvoir vérifier après coup.
/// Il ne contient rien d'autre que les actions de Tarkov Sentinel.</summary>
public static class Journal
{
    static readonly object v = new();
    static string Fichier => Path.Combine(Program.DossierDonnees, "journal.txt");
    public static string Chemin => Fichier;

    public static void Ecrire(string texte)
    {
        try
        {
            lock (v)
            {
                var f = new FileInfo(Fichier);
                // Au-delà de 1 Mo, on ne garde que la deuxième moitié.
                if (f.Exists && f.Length > 1_000_000)
                {
                    var lignes = File.ReadAllLines(Fichier);
                    File.WriteAllLines(Fichier, lignes.Skip(lignes.Length / 2));
                }
                File.AppendAllText(Fichier, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + (texte ?? "").Replace("\r", " ").Replace("\n", " ") + Environment.NewLine);
            }
        }
        catch { }
    }

    static readonly Dictionary<string, (string texte, DateTime t)> erreursVues = new();

    /// <summary>Note une erreur du programme. La même erreur au même endroit n'est écrite qu'une fois toutes les dix minutes.</summary>
    public static void Erreur(string ou, Exception ex)
    {
        string texte = ex.GetType().Name + " : " + ex.Message;
        lock (erreursVues)
        {
            if (erreursVues.TryGetValue(ou, out var vu) && vu.texte == texte && (DateTime.Now - vu.t).TotalMinutes < 10) return;
            erreursVues[ou] = (texte, DateTime.Now);
        }
        Ecrire("ERREUR (" + ou + ") : " + texte);
    }

    /// <summary>Les dernières lignes, la plus récente en haut.</summary>
    public static string Dernieres(int n)
    {
        try
        {
            lock (v)
            {
                if (!File.Exists(Fichier)) return "Le journal est encore vide.";
                var l = File.ReadAllLines(Fichier);
                return string.Join("\n", l.Skip(Math.Max(0, l.Length - n)).Reverse());
            }
        }
        catch (Exception e) { return "Journal illisible : " + e.Message; }
    }

    public static string NomObjectif(string id)
    {
        try
        {
            var q = Donnees.Quetes.Values.FirstOrDefault(x => x.Objectifs.Any(o => o.Id == id));
            var ob = q?.Objectifs.First(o => o.Id == id);
            return q == null ? id : q.Nom + " : « " + ob.Texte + " »";
        }
        catch { return id; }
    }
}
