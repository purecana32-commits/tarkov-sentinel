namespace BarakTracker;

/// <summary>SPT seulement : lit le fichier de profil du serveur SPT pour savoir où tu en es dans tes quêtes
/// (objectifs validés, compteurs, quêtes à rendre). Le fichier est ouvert en lecture seule, jamais modifié.
/// Le jeu officiel n'a pas de fichier de ce genre sur le PC.</summary>
public static class ProfilSpt
{
    public static string Force;   // pour les essais : chemin d'un fichier de profil
    static DateTime vu; static string fichierVu; static bool vide = true;

    static string Fichier()
    {
        if (!string.IsNullOrEmpty(Force)) return File.Exists(Force) ? Force : null;
        string dossier = Program.Cfg.DossierProfilsSpt;
        if (string.IsNullOrWhiteSpace(dossier)) dossier = Installation.DansSpt(@"SPT_Runtime\user\profiles", @"user\profiles", @"SPT\user\profiles");
        if (dossier == null || !Directory.Exists(dossier)) return null;
        // Plusieurs profils : on prend celui qui a servi en dernier.
        return new DirectoryInfo(dossier).EnumerateFiles("*.json").OrderByDescending(f => f.LastWriteTime).Select(f => f.FullName).FirstOrDefault();
    }

    static string Statut(JsonElement q)
    {
        if (!q.TryGetProperty("status", out var s)) return null;
        string t = s.ValueKind == JsonValueKind.Number ? s.GetInt32().ToString() : s.ValueKind == JsonValueKind.String ? s.GetString() : "";
        switch (t)
        {
            case "2": case "Started": return "active";
            case "3": case "AvailableForFinish": return "arendre";
            case "4": case "Success": return "finie";
            case "5": case "Fail": return "echouee";
            default: return null;
        }
    }

    /// <summary>Renvoie true si quelque chose a changé à l'écran.</summary>
    public static bool Lire()
    {
        string mode; lock (Etat.Verrou) mode = Etat.Mode;
        string f = mode == "SPT" ? Fichier() : null;
        if (f == null)
        {
            if (mode == "SPT") Etat.InfoProfil = "Profil SPT introuvable";
            fichierVu = null;
            if (vide) return false;
            lock (Etat.Verrou) { Etat.CochesAuto = new(); Etat.CompteursAuto = new(); Etat.ARendre = new(); }
            vide = true;
            return true;
        }
        var t = File.GetLastWriteTime(f);
        if (f == fichierVu && t == vu) return false;

        byte[] octets;
        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var ms = new MemoryStream()) { fs.CopyTo(ms); octets = ms.ToArray(); }
        var coches = new HashSet<string>(); var arendre = new HashSet<string>(); var compteurs = new Dictionary<string, int>();
        var evenements = new List<(string id, string statut, DateTime t)>();
        using (var doc = JsonDocument.Parse(octets))
        {
            if (!doc.RootElement.TryGetProperty("characters", out var ch) || !ch.TryGetProperty("pmc", out var pmc) || pmc.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("pas de personnage dans le profil");
            if (pmc.TryGetProperty("Quests", out var qs) && qs.ValueKind == JsonValueKind.Array)
                foreach (var q in qs.EnumerateArray())
                {
                    string id = q.TryGetProperty("qid", out var qi) && qi.ValueKind == JsonValueKind.String ? qi.GetString() : null;
                    string st = Statut(q);
                    if (id == null || st == null || !Donnees.Quetes.ContainsKey(id)) continue;
                    // L'heure du dernier changement d'état de la quête, notée par le serveur SPT.
                    long sec = 0;
                    if (q.TryGetProperty("statusTimers", out var tm) && tm.ValueKind == JsonValueKind.Object)
                        foreach (var x in tm.EnumerateObject()) if (x.Value.ValueKind == JsonValueKind.Number) sec = Math.Max(sec, (long)x.Value.GetDouble());
                    if (sec == 0 && q.TryGetProperty("startTime", out var stt) && stt.ValueKind == JsonValueKind.Number) sec = (long)stt.GetDouble();
                    var quand = sec > 0 ? DateTimeOffset.FromUnixTimeSeconds(sec).LocalDateTime : t;
                    evenements.Add((id, st == "arendre" ? "active" : st, quand));
                    if (st == "arendre") arendre.Add(id);
                    if (st != "active" && st != "arendre") continue;
                    if (q.TryGetProperty("completedConditions", out var cc) && cc.ValueKind == JsonValueKind.Array)
                        foreach (var c in cc.EnumerateArray()) if (c.ValueKind == JsonValueKind.String) coches.Add(c.GetString());
                }
            if (pmc.TryGetProperty("TaskConditionCounters", out var tc) && tc.ValueKind == JsonValueKind.Object)
                foreach (var c in tc.EnumerateObject())
                {
                    var v = c.Value;
                    if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("value", out var val) || val.ValueKind != JsonValueKind.Number) continue;
                    string id = v.TryGetProperty("id", out var ci) && ci.ValueKind == JsonValueKind.String ? ci.GetString() : c.Name;
                    if (Donnees.Objectifs.ContainsKey(id)) compteurs[id] = (int)val.GetDouble();
                }
        }
        // Une quête à rendre : tous ses objectifs sont faits.
        foreach (var id in arendre) foreach (var o in Donnees.Quetes[id].Objectifs) if (o.Id != null) coches.Add(o.Id);

        bool change = false;
        foreach (var e in evenements) change |= Etat.EvenementQuete("SPT", e.id, e.statut, e.t);
        lock (Etat.Verrou)
        {
            if (!coches.SetEquals(Etat.CochesAuto) || !arendre.SetEquals(Etat.ARendre) || compteurs.Count != Etat.CompteursAuto.Count
                || compteurs.Any(kv => !Etat.CompteursAuto.TryGetValue(kv.Key, out var n) || n != kv.Value)) change = true;
            Etat.CochesAuto = coches; Etat.CompteursAuto = compteurs; Etat.ARendre = arendre;
        }
        vide = false; fichierVu = f; vu = t;
        Etat.InfoProfil = "Profil SPT lu (" + t.ToString("dd/MM HH:mm") + ") : " + coches.Count + " objectifs validés, " + compteurs.Count + " compteurs";
        return change;
    }
}
