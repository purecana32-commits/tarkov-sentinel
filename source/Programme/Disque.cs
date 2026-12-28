namespace BarakTracker;

/// <summary>Écrire sur le disque sans jamais abîmer ce qui y est déjà.</summary>
public static class Disque
{
    /// <summary>
    /// Écrit un fichier en trois temps : à côté d'abord (« .tmp »), bien posé sur le disque, puis à la place de l'ancien.
    /// L'ancien reste une fois sous le nom « .bak » : si le fichier s'abîme (coupure de courant, disque plein),
    /// le programme reprend celui-là au démarrage suivant.
    /// </summary>
    public static void Ecrire(string fichier, string texte)
    {
        string tmp = fichier + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var octets = new UTF8Encoding(false).GetBytes(texte);
            fs.Write(octets, 0, octets.Length);
            fs.Flush(true);
        }
        if (File.Exists(fichier))
        {
            try { File.Replace(tmp, fichier, fichier + ".bak", true); return; }
            catch { /* remplacement refusé (fichier tenu par un autre programme) : on essaie plus simplement */ }
        }
        File.Move(tmp, fichier, true);
    }

    /// <summary>Lit un fichier de données du programme. null = il n'existe pas ; une erreur = il est vide ou abîmé.</summary>
    public static T Lire<T>(string fichier) where T : class
    {
        if (!File.Exists(fichier)) return null;
        string texte = File.ReadAllText(fichier);
        if (string.IsNullOrWhiteSpace(texte.Trim('\0'))) throw new InvalidDataException("le fichier est vide");
        return JsonSerializer.Deserialize<T>(texte) ?? throw new InvalidDataException("le fichier est vide");
    }

    /// <summary>La place libre sur le disque où est ce dossier, en octets (-1 si on ne peut pas le savoir).</summary>
    public static long Libre(string dossier)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dossier))).AvailableFreeSpace; }
        catch { return -1; }
    }
}
