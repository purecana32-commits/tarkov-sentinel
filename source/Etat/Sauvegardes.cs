namespace BarakTracker;

/// <summary>Une copie par jour du fichier où Tarkov Sentinel note tes quêtes (dossier « sauvegardes »), pour ne rien perdre.</summary>
public static class Sauvegardes
{
    const int Garder = 14;
    public static string Info = "";
    static string Dossier => Path.Combine(Program.DossierDonnees, "sauvegardes");

    public static void Faire()
    {
        try
        {
            string source = Path.Combine(Program.DossierDonnees, "etat.json");
            if (!File.Exists(source) || new FileInfo(source).Length < 20) return;
            Directory.CreateDirectory(Dossier);
            string cible = Path.Combine(Dossier, "etat-" + DateTime.Now.ToString("yyyy-MM-dd") + ".json");
            if (!File.Exists(cible))
            {
                // Un fichier abîmé ne doit pas prendre la place d'une bonne copie : on ne garde que ce qui se lit.
                try { using var _ = JsonDocument.Parse(File.ReadAllText(source)); }
                catch { Info = "Sauvegarde du jour pas faite : le fichier de quêtes ne se lisait pas (il est repris d'une copie)."; return; }
                File.Copy(source, cible);
                Journal.Ecrire("sauvegarde du jour faite : " + Path.GetFileName(cible));
                // On garde les plus récentes ; les plus vieilles copies du programme sont retirées.
                foreach (var vieux in Directory.GetFiles(Dossier, "etat-????-??-??.json").OrderByDescending(f => f).Skip(Garder))
                    try { File.Delete(vieux); } catch { }
            }
            int n = Directory.GetFiles(Dossier, "etat-????-??-??.json").Length;
            Info = "Sauvegarde de tes quêtes : " + n + " copie" + (n > 1 ? "s" : "") + " (une par jour, les " + Garder + " dernières), dossier donnees\\sauvegardes.";
        }
        catch (Exception ex) { Info = "Sauvegarde impossible : " + ex.Message; }
    }

    /// <summary>Copie de secours faite juste avant un grand changement (nouveau wipe) : l'état tel qu'il était, dans un fichier à part.</summary>
    public static void CopieAvant(string quoi, string etat)
    {
        try
        {
            Directory.CreateDirectory(Dossier);
            File.WriteAllText(Path.Combine(Dossier, "etat-avant-" + quoi + "-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".json"), etat);
        }
        catch (Exception ex) { Journal.Erreur("copie de secours avant " + quoi, ex); }
    }

    public static void Demarrer()
    {
        new Thread(() => { while (true) { Thread.Sleep(TimeSpan.FromHours(1)); Faire(); } }) { IsBackground = true, Name = "sauvegardes" }.Start();
    }
}
