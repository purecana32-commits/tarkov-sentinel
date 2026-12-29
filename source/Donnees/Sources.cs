using static BarakTracker.Js;

namespace BarakTracker;

/// <summary>
/// Où lire les données : le dossier « donnees » et, pendant une mise à jour, le dossier où attendent les fichiers
/// tout juste téléchargés (on les vérifie avant de remplacer les anciens).
/// </summary>
public class Sources
{
    readonly string dossier, neufs, jeu;
    /// <summary>jeu = "regular" : les quêtes et les cartes du PvP (rangées dans « brut\regular », seulement les fichiers
    /// qui changent d'un mode à l'autre). Sinon : celles du PvE, à la racine de « brut ».</summary>
    public Sources(string dossier, string neufs = null, string jeu = null) { this.dossier = dossier; this.neufs = neufs; this.jeu = jeu; }

    /// <summary>Un fichier téléchargé (quêtes, cartes, textes du jeu). Du plus précis au plus général : le fichier du PvP
    /// quand c'est lui qu'on demande, un fichier tout juste téléchargé avant celui déjà rangé.</summary>
    public string Telecharge(string nom)
    {
        var essais = new List<string>();
        if (jeu == "regular")
        {
            if (neufs != null) essais.Add(Path.Combine(neufs, "regular", nom));
            essais.Add(Path.Combine(dossier, "brut", "regular", nom));
        }
        if (neufs != null) essais.Add(Path.Combine(neufs, nom));
        essais.Add(Path.Combine(dossier, "brut", nom));
        foreach (var f in essais) if (File.Exists(f)) return f;
        // Nulle part : on rend l'endroit où il devrait être, pour que l'erreur dise lequel manque.
        return Path.Combine(neufs ?? Path.Combine(dossier, "brut"), nom);
    }
    /// <summary>Un fichier préparé à la main, rangé avec les fichiers téléchargés (mes traductions, la page de quêtes).</summary>
    public string Prepare(string nom) => Path.Combine(dossier, "brut", nom);
    /// <summary>Un fichier modifiable posé directement dans « donnees » (lieux, sorties, clés).</summary>
    public string Reglable(string nom) => Path.Combine(dossier, nom);
    /// <summary>Le plan d'une carte (dessin SVG), ou null s'il n'est pas là.</summary>
    public string Plan(string nom)
    {
        string f = neufs == null ? null : Path.Combine(neufs, "cartes", nom);
        if (f != null && File.Exists(f)) return f;
        f = Path.Combine(dossier, "cartes", nom);
        return File.Exists(f) ? f : null;
    }
}

/// <summary>Tous les textes français : noms des cartes, des quêtes, des objets, des marchands, des lieux, conditions des sorties.</summary>
public class Textes
{
    public readonly Dictionary<string, string> Cartes, Quetes, QuetesEn, Marchands, Objets, Lieux;
    /// <summary>Mes traductions des objectifs restés en anglais (texte anglais → français).</summary>
    public readonly Dictionary<string, string> Traductions = new();
    /// <summary>Conditions des sorties (sorties_fr.json, modifiable) : le texte, et si la sortie est « spéciale ».</summary>
    public readonly Dictionary<string, (string texte, bool speciale)> Sorties = new();

    public Textes(Sources src)
    {
        Cartes = Dico(src.Telecharge("maps_fr.json"));
        Quetes = Dico(src.Telecharge("tasks_fr.json"));
        QuetesEn = Dico(src.Telecharge("tasks_en.json"));
        Marchands = Dico(src.Telecharge("traders_fr.json"));
        Objets = Dico(src.Telecharge("items_fr.json"));
        // Les deux fichiers que tu peux modifier (lieux_fr.json, sorties_fr.json) : une virgule oubliée ne doit pas empêcher
        // le programme de démarrer. Fichier illisible : on le dit au journal et on prend les textes de départ.
        try { Lieux = Dico(src.Reglable("lieux_fr.json")); }
        catch (Exception ex) { Lieux = new(); Journal.Ecrire("ATTENTION : lieux_fr.json ne se lit pas (" + ex.Message.Split('\n')[0].Trim() + ") : je prends les noms de départ. Corrige le fichier, ou supprime-le : il sera reposé au prochain démarrage."); }
        // Les noms ajoutés par une version plus récente du programme (les salles du Labo…) : le fichier modifiable
        // d'une installation plus ancienne ne les a pas. Ce qui est écrit dans le fichier modifiable passe toujours avant.
        try { foreach (var kv in Dico(Path.Combine(AppContext.BaseDirectory, "depart", "lieux_fr.json"))) Lieux.TryAdd(kv.Key, kv.Value); }
        catch (Exception) { /* fichier de départ abîmé : ce n'est qu'un complément, on s'en passe */ }
        LireTraductions(src.Prepare("a_traduire.txt"), src.Prepare("trad.txt"));
        try { LireSorties(src.Reglable("sorties_fr.json")); }
        catch (Exception ex) { Journal.Ecrire("ATTENTION : sorties_fr.json ne se lit pas (" + ex.Message.Split('\n')[0].Trim() + ") : je prends les conditions de départ. Corrige le fichier, ou supprime-le : il sera reposé au prochain démarrage."); }
        // Pareil pour les conditions des sorties des cartes ajoutées par une version plus récente (Le labo, Brise-glace…).
        LireSorties(Path.Combine(AppContext.BaseDirectory, "depart", "sorties_fr.json"), completer: true);
    }

    /// <summary>Deux fichiers qui vont ensemble : les phrases anglaises (une par ligne) et « numéro de ligne|traduction ».</summary>
    void LireTraductions(string anglais, string francais)
    {
        if (!File.Exists(anglais) || !File.Exists(francais)) return;
        var lignes = File.ReadAllLines(anglais, Encoding.UTF8);
        foreach (var l in File.ReadAllLines(francais, Encoding.UTF8))
        {
            int i = l.IndexOf('|');
            if (i > 0 && int.TryParse(l.Substring(0, i), out int n) && n >= 1 && n <= lignes.Length) Traductions[lignes[n - 1].Trim()] = l.Substring(i + 1).Trim();
        }
    }

    /// <summary>« completer » : on n'ajoute que les sorties que le fichier modifiable ne connaît pas (il passe toujours avant).</summary>
    void LireSorties(string fichier, bool completer = false)
    {
        if (!File.Exists(fichier)) return;
        try
        {
            using var doc = JsonDocument.Parse(Octets(fichier));
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Object && !(completer && Sorties.ContainsKey(p.Name))) Sorties[p.Name] = (S(p.Value, "c"), B(p.Value, "s"));
        }
        // Le fichier de départ, dans le dossier du programme, n'est qu'un complément : abîmé, on s'en passe.
        catch (Exception) when (completer) { }
    }

    static string Rempli(Dictionary<string, string> d, string cle) => d.TryGetValue(cle, out var t) && !string.IsNullOrWhiteSpace(t) ? t : null;

    /// <summary>Le nom français d'un objet du jeu, ou null si on ne le connaît pas.</summary>
    public string NomObjet(string id) => id == null ? null : Rempli(Objets, id + " Name");
    /// <summary>Le nom court d'un objet, celui écrit sous son image dans le jeu (« AKM », « T-45M1 »), ou null.</summary>
    public string NomCourt(string id) => id == null ? null : Rempli(Objets, id + " ShortName");
    /// <summary>Le nom français d'un marchand (ou « sinon »).</summary>
    public string NomMarchand(string id, string sinon) => (id == null ? null : Rempli(Marchands, id + " Nickname")) ?? sinon;
    /// <summary>Le nom français d'une carte (ou « sinon »).</summary>
    public string NomCarte(string id, string sinon) => Rempli(Cartes, id + " Name") ?? sinon;
    /// <summary>Le nom français d'une sortie (ou son nom dans les données).</summary>
    public string NomSortie(string nom) => Rempli(Cartes, nom) ?? nom;
    /// <summary>Le nom d'une quête : en français, sinon en anglais, sinon son identifiant.</summary>
    public string NomQuete(string id) => Rempli(Quetes, id + " name") ?? (QuetesEn.TryGetValue(id + " name", out var en) ? en : id);

    /// <summary>Le texte d'un objectif : celui de la page de quêtes, sinon celui du jeu en français, sinon l'anglais (traduit si je l'ai fait).</summary>
    public string Objectif(string id, string texteDeLaPage)
    {
        string texte = texteDeLaPage;
        if (string.IsNullOrWhiteSpace(texte)) texte = Rempli(Quetes, id ?? "");
        if (texte == null && QuetesEn.TryGetValue(id ?? "", out var en)) texte = Traductions.TryGetValue(en.Trim(), out var fr) ? fr : en;
        return texte;
    }

    /// <summary>Le nom français d'un repère de la carte.</summary>
    public string Lieu(string t)
    {
        t = (t ?? "").Replace("\n", " ").Trim();
        if (Lieux.TryGetValue(t, out var f)) return f;
        var m = Regex.Match(t, "^Warehouse (\\d+)$");
        return m.Success ? "Entrepôt " + m.Groups[1].Value : t;
    }
}
