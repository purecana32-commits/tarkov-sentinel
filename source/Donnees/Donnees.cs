using System.Net;
using System.Net.Http;
using static BarakTracker.Js;

namespace BarakTracker;

/// <summary>
/// Les données du jeu que le programme connaît : cartes, quêtes, objectifs, clés (fichiers publics de tarkov.dev,
/// rangés dans le dossier « donnees »). La lecture elle-même est faite par ChargeurCartes, ChargeurQuetes et ChargeurCles.
/// Le jeu n'a pas les mêmes quêtes ni les mêmes cartes en PvE et en PvP (des quêtes en plus, des sorties et des boss
/// qui changent) : il y a donc deux jeux de données, et on charge celui du mode affiché.
/// </summary>
public static class Donnees
{
    public static string Dossier;
    /// <summary>Les mêmes données, prêtes pour la page (carte, liste des quêtes).</summary>
    public static volatile string BaseJson = "{}";
    public static Dictionary<string, CarteInfo> Cartes = new();
    public static Dictionary<string, QueteInfo> Quetes = new();
    public static Dictionary<string, ObjInfo> Objectifs = new();
    public static Dictionary<string, CleInfo> Cles = new();
    /// <summary>Les balles, les offres des marchands et les armes (vide tant que « balles.json » n'a pas été téléchargé).</summary>
    public static BallesInfo Balles = new();
    public static Dictionary<string, string> Scenes = new(StringComparer.OrdinalIgnoreCase);
    public static Dictionary<string, int> Durees = new();
    public static string DateDonnees = "";
    /// <summary>Le jeu de données en service : "pve", ou "regular" (les quêtes et les cartes du PvP).</summary>
    public static volatile string Jeu = "pve";
    /// <summary>Change chaque fois que les données en service changent : la page s'en sert pour savoir qu'elle doit les redemander.</summary>
    public static volatile string Id = "pve-0";
    /// <summary>Essais : un dossier où prendre les fichiers au lieu de les télécharger (mêmes noms que dans « brut »).</summary>
    public static string Source;

    /// <summary>Deux identifiants de carte qui désignent le même lieu (exemple : Usine de jour et de nuit).</summary>
    public static bool MemeCarte(string a, string b)
    {
        if (a == null || b == null) return false;
        if (a == b) return true;
        var c = Cartes;
        return c.TryGetValue(a, out var ca) && c.TryGetValue(b, out var cb) && ca.Groupe == cb.Groupe;
    }

    /// <summary>Une lecture complète des fichiers de données.</summary>
    record Lues(CartesLues Cartes, QuetesLues Quetes, ClesLues Cles, BallesInfo Balles, string Date);

    // ---------- Les deux jeux de données : PvE et PvP ----------
    /// <summary>Les fichiers qui ne sont pas les mêmes en PvP : rangés à part, dans « brut\regular ».</summary>
    static readonly Dictionary<string, string> AdressesPvp = new()
    {
        ["tasks.json"] = "https://json.tarkov.dev/regular/tasks", ["tasks_fr.json"] = "https://json.tarkov.dev/regular/tasks_fr", ["tasks_en.json"] = "https://json.tarkov.dev/regular/tasks_en",
        ["maps.json"] = "https://json.tarkov.dev/regular/maps", ["maps_fr.json"] = "https://json.tarkov.dev/regular/maps_fr"
    };
    static volatile bool pvpLa;
    static volatile string jeuRate;
    static int serie, changeEnCours;
    static string DossierPvp => Path.Combine(Dossier, "brut", "regular");
    static string Memo => Path.Combine(Dossier, "brut", "jeu.txt");
    static bool PvpSurDisque() => AdressesPvp.Keys.All(n => File.Exists(Path.Combine(DossierPvp, n)));
    /// <summary>Les données du PvP sont-elles sur ce PC ? (Sinon on se sert de celles du PvE, comme avant.)</summary>
    public static bool PvpLa => pvpLa;
    /// <summary>Les données du PvP sont sur ce PC mais illisibles (fichier abîmé) : on se sert de celles du PvE en attendant.</summary>
    public static bool PvpEnPanne => jeuRate == "regular";
    public static string NomJeu(string jeu) => jeu == "regular" ? "PvP" : "PvE";

    /// <summary>Le jeu de données qui va avec ce mode : celui du PvP pour « PvP » et « PvP saison », s'il est sur ce PC.
    /// SPT garde les données du PvE, comme avant.</summary>
    public static string JeuPour(string mode) => Etat.EstPvp(mode) && pvpLa ? "regular" : "pve";

    /// <summary>Au démarrage. On ne connaît pas encore le mode (il est lu ensuite dans les journaux du jeu) :
    /// on reprend le jeu de données de la dernière fois, pour ne pas charger deux fois.</summary>
    public static void Charger()
    {
        pvpLa = PvpSurDisque(); jeuRate = null;
        string jeu = "pve";
        try { if (pvpLa && File.Exists(Memo) && File.ReadAllText(Memo).Trim() == "regular") jeu = "regular"; } catch { }
        try { Appliquer(Lire(new Sources(Dossier, null, jeu)), jeu); }
        catch (Exception ex) when (jeu == "regular")
        {
            // Les données du PvP sont abîmées : on démarre quand même, avec celles du PvE.
            Journal.Erreur("données du PvP illisibles, je me sers de celles du PvE", ex);
            jeuRate = "regular";
            Appliquer(Lire(new Sources(Dossier)), "pve");
        }
    }

    /// <summary>
    /// Le mode affiché a peut-être changé (PvE ↔ PvP) : si oui, on charge les quêtes et les cartes de ce mode-là.
    /// Ne bloque pas : la lecture se fait à part, puis tout est remplacé d'un coup. Appelé à chaque changement d'état.
    /// </summary>
    public static void SuivreMode()
    {
        // Au démarrage, tant que les journaux du jeu n'ont pas été lus, le mode affiché n'est pas encore le vrai : on attend.
        if (!Etat.ModeConnu) return;
        string voulu = JeuPour(Etat.Mode);
        if (voulu == Jeu || voulu == jeuRate || Interlocked.Exchange(ref changeEnCours, 1) == 1) return;
        Task.Run(() =>
        {
            bool change = false;
            try
            {
                voulu = JeuPour(Etat.Mode);
                if (voulu != Jeu && voulu != jeuRate)
                {
                    Appliquer(Lire(new Sources(Dossier, null, voulu)), voulu);
                    change = true;
                    Journal.Ecrire("données : quêtes et cartes du " + NomJeu(voulu) + " chargées (" + Quetes.Count + " quêtes, " + Cartes.Count + " cartes)");
                }
            }
            catch (Exception ex)
            {
                // Une seule fois : on ne réessaie pas à chaque changement d'état. La prochaine mise à jour des données remettra tout d'aplomb.
                jeuRate = voulu;
                Journal.Erreur("données du " + NomJeu(voulu) + " illisibles, je garde celles du " + NomJeu(Jeu), ex);
            }
            finally { Interlocked.Exchange(ref changeEnCours, 0); }
            if (change) { Guide.Recalculer(); Etat.Publier(); }
        });
    }

    /// <summary>
    /// Vrai tant que les fichiers sans lesquels rien ne marche (cartes, quêtes) ne sont pas là : c'est un premier lancement,
    /// il faut les télécharger (MettreAJour). Au passage, les dossiers sont créés et les fichiers de départ
    /// (conditions des sorties, noms des lieux, où trouver les clés) sont posés s'ils manquent : ils restent modifiables.
    /// </summary>
    public static bool Manquent()
    {
        Directory.CreateDirectory(Path.Combine(Dossier, "brut"));
        Directory.CreateDirectory(Path.Combine(Dossier, "cartes"));
        string depart = Path.Combine(AppContext.BaseDirectory, "depart");
        foreach (var nom in new[] { "sorties_fr.json", "lieux_fr.json", "cles_fr.json" })
        {
            string d = Path.Combine(depart, nom), f = Path.Combine(Dossier, nom);
            try { if (!File.Exists(f) && File.Exists(d)) File.Copy(d, f); } catch { }
        }
        return !new[] { "cartes_def.json", "maps.json", "tasks.json" }.All(n => File.Exists(Path.Combine(Dossier, "brut", n)));
    }

    static Lues Lire(Sources src)
    {
        var tx = new Textes(src);
        var cartes = ChargeurCartes.Lire(src, tx);
        var quetes = ChargeurQuetes.Lire(src, tx);
        var cles = ChargeurCles.Lire(src, tx, cartes, quetes);
        var balles = ChargeurBalles.Lire(src, tx);
        string date = File.GetLastWriteTime(src.Telecharge("tasks.json")).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return new Lues(cartes, quetes, cles, balles, date);
    }

    /// <summary>Met en service ce qui vient d'être lu, d'un seul coup : personne ne voit un mélange d'anciennes et de nouvelles données.</summary>
    static void Appliquer(Lues l, string jeu)
    {
        string id = jeu + "-" + Interlocked.Increment(ref serie);
        var racine = new JsonObject
        {
            ["cartes"] = l.Cartes.Json, ["ordreCartes"] = Liste(l.Cartes.Ordre), ["sansCarte"] = l.Cartes.SansCarte,
            ["quetes"] = l.Quetes.Json, ["cles"] = l.Cles.Json, ["dateDonnees"] = l.Date,
            // jeu = "pve" ou "regular" (PvP) ; id = pour que la page sache quand redemander ces données.
            ["jeu"] = jeu, ["id"] = id
        };
        string json = racine.ToJsonString();
        lock (Etat.Verrou)
        {
            DateDonnees = l.Date;
            Cartes = l.Cartes.Cartes; Scenes = l.Cartes.Scenes; Durees = l.Cartes.Durees;
            Quetes = l.Quetes.Quetes; Objectifs = l.Quetes.Objectifs; Cles = l.Cles.Cles; Balles = l.Balles;
            BaseJson = json; Jeu = jeu; Id = id;
        }
        try { File.WriteAllText(Memo, jeu); } catch { }
    }

    // ---------- Mise à jour depuis Internet ----------
    static readonly Dictionary<string, string> Adresses = new()
    {
        ["tasks.json"] = "https://json.tarkov.dev/pve/tasks", ["tasks_fr.json"] = "https://json.tarkov.dev/pve/tasks_fr", ["tasks_en.json"] = "https://json.tarkov.dev/pve/tasks_en",
        ["maps.json"] = "https://json.tarkov.dev/pve/maps", ["maps_fr.json"] = "https://json.tarkov.dev/pve/maps_fr", ["items_fr.json"] = "https://json.tarkov.dev/pve/items_fr",
        ["traders_fr.json"] = "https://json.tarkov.dev/pve/traders_fr", ["cartes_def.json"] = "https://raw.githubusercontent.com/the-hideout/tarkov-dev/main/src/data/maps.json"
    };
    static int majEnCours;

    /// <summary>
    /// Retélécharge les données publiques (à faire après une mise à jour du jeu) : celles du PvE et celles du PvP.
    /// Les fichiers neufs sont d'abord rangés à part et lus en entier : s'ils sont abîmés ou incomplets,
    /// rien n'est remplacé et le programme garde ses anciennes données.
    /// </summary>
    public static async Task<string> MettreAJour()
    {
        if (Interlocked.Exchange(ref majEnCours, 1) == 1) throw new InvalidOperationException("Une mise à jour est déjà en cours.");
        string neufs = Path.Combine(Dossier, "brut_tmp");
        try
        {
            if (Directory.Exists(neufs)) Directory.Delete(neufs, true);
            Directory.CreateDirectory(Path.Combine(neufs, "cartes"));
            Directory.CreateDirectory(Path.Combine(neufs, "regular"));
            using var http = Client();
            await Telecharger(http, neufs);
            await TelechargerPvp(http, Path.Combine(neufs, "regular"));
            // Les offres des marchands sur les balles, par la même occasion. Si cette partie rate, le reste se met à jour quand même.
            // (Pendant les essais sans Internet, seulement si les fichiers des marchands sont fournis eux aussi.)
            if (Source == null || ChargeurBalles.Force != null)
            {
                try { await File.WriteAllTextAsync(Path.Combine(neufs, ChargeurBalles.Fichier), await ChargeurBalles.Preparer(), new UTF8Encoding(false)); }
                catch (Exception ex) { Journal.Erreur("mise à jour des balles", ex); }
            }
            var pve = Lire(new Sources(Dossier, neufs));
            var pvp = Lire(new Sources(Dossier, neufs, "regular"));
            if (pve.Cartes.Cartes.Count == 0 || pve.Quetes.Quetes.Count == 0 || pvp.Cartes.Cartes.Count == 0 || pvp.Quetes.Quetes.Count == 0)
                throw new InvalidDataException("Les données reçues sont vides : je garde les anciennes.");
            Directory.CreateDirectory(Path.Combine(Dossier, "cartes")); Directory.CreateDirectory(DossierPvp);
            foreach (var f in Directory.GetFiles(Path.Combine(neufs, "cartes"))) Poser(f, Path.Combine(Dossier, "cartes", Path.GetFileName(f)));
            foreach (var f in Directory.GetFiles(neufs)) Poser(f, Path.Combine(Dossier, "brut", Path.GetFileName(f)));
            foreach (var f in Directory.GetFiles(Path.Combine(neufs, "regular"))) Poser(f, Path.Combine(DossierPvp, Path.GetFileName(f)));
            pvpLa = true; jeuRate = null;
            string jeu = JeuPour(Etat.Mode);
            Appliquer(jeu == "regular" ? pvp : pve, jeu);
            Journal.Ecrire("données du jeu mises à jour : " + pve.Quetes.Quetes.Count + " quêtes en PvE, " + pvp.Quetes.Quetes.Count + " en PvP ; en service : celles du " + NomJeu(jeu));
            return DateDonnees;
        }
        finally
        {
            try { if (Directory.Exists(neufs)) Directory.Delete(neufs, true); } catch { }
            Interlocked.Exchange(ref majEnCours, 0);
        }
    }

    /// <summary>
    /// Une installation d'avant la version 1.4 n'a que les données du PvE. On va chercher celles du PvP une fois,
    /// sans rien bloquer ; si ça rate (pas d'Internet), le programme continue avec celles du PvE et le dit au journal.
    /// </summary>
    public static void CompleterPvp()
    {
        // Pendant les essais, jamais d'Internet : seulement si un dossier source est donné.
        if (pvpLa || (Program.Test && Source == null)) return;
        Task.Run(async () =>
        {
            if (Interlocked.Exchange(ref majEnCours, 1) == 1) return;
            string neufs = Path.Combine(Dossier, "brut_tmp_pvp");
            try
            {
                if (Directory.Exists(neufs)) Directory.Delete(neufs, true);
                Directory.CreateDirectory(Path.Combine(neufs, "regular"));
                using (var http = Client()) await TelechargerPvp(http, Path.Combine(neufs, "regular"));
                var pvp = Lire(new Sources(Dossier, neufs, "regular"));
                if (pvp.Cartes.Cartes.Count == 0 || pvp.Quetes.Quetes.Count == 0) throw new InvalidDataException("les données reçues sont vides");
                Directory.CreateDirectory(DossierPvp);
                foreach (var f in Directory.GetFiles(Path.Combine(neufs, "regular"))) Poser(f, Path.Combine(DossierPvp, Path.GetFileName(f)));
                pvpLa = true; jeuRate = null;
                Journal.Ecrire("données du PvP téléchargées (" + pvp.Quetes.Quetes.Count + " quêtes, " + pvp.Cartes.Cartes.Count + " cartes) : en PvP, le programme s'en sert maintenant");
            }
            catch (Exception ex)
            {
                Journal.Ecrire("données du PvP : pas pu les télécharger (" + ex.Message.Split('\n')[0] + "). Je me sers de celles du PvE. Pour réessayer : Réglages, partie Données, « Mettre à jour ».");
            }
            finally
            {
                try { if (Directory.Exists(neufs)) Directory.Delete(neufs, true); } catch { }
                Interlocked.Exchange(ref majEnCours, 0);
            }
            SuivreMode();
        });
    }

    static int majBallesEnCours;

    /// <summary>
    /// Retélécharge seulement les offres des marchands sur les balles (les prix bougent plus souvent que les quêtes).
    /// Le fichier neuf est lu en entier avant de remplacer l'ancien : s'il est abîmé ou incomplet, rien ne change.
    /// </summary>
    public static async Task<BallesInfo> MettreAJourBalles()
    {
        if (Interlocked.Exchange(ref majBallesEnCours, 1) == 1) throw new InvalidOperationException("Une mise à jour est déjà en cours.");
        try
        {
            string texte = await ChargeurBalles.Preparer();
            var src = new Sources(Dossier);
            var lues = ChargeurBalles.DepuisTexte(texte, new Textes(src));
            if (!lues.Pret) throw new InvalidDataException("Les données reçues sont vides : je garde les anciennes.");
            Disque.Ecrire(src.Prepare(ChargeurBalles.Fichier), texte);
            lock (Etat.Verrou) Balles = lues;
            return lues;
        }
        finally { Interlocked.Exchange(ref majBallesEnCours, 0); }
    }

    static HttpClient Client()
    {
        var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(90) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TarkovSentinel/" + Program.Version);
        return http;
    }

    /// <summary>Met un fichier neuf à sa place : copié à côté d'abord, puis mis d'un seul coup. Une coupure de courant au
    /// mauvais moment ne laisse jamais un fichier de données à moitié écrit (le programme ne démarrerait plus).</summary>
    static void Poser(string neuf, string place)
    {
        string aCote = place + ".tmp";
        File.Copy(neuf, aCote, true);
        File.Move(aCote, place, true);
    }

    /// <summary>Un fichier de données : sur Internet, ou dans le dossier source pendant les essais.</summary>
    static async Task<byte[]> Prendre(HttpClient http, string adresse, string dansLaSource)
    {
        if (Source == null) return await http.GetByteArrayAsync(adresse);
        if (File.Exists(Path.Combine(Source, "panne.txt"))) throw new HttpRequestException("pas d'Internet (essai)");
        return await File.ReadAllBytesAsync(Path.Combine(Source, dansLaSource));
    }

    static async Task Telecharger(HttpClient http, string neufs)
    {
        foreach (var kv in Adresses)
        {
            var o = await Prendre(http, kv.Value, kv.Key);
            using (JsonDocument.Parse(o)) { }
            await File.WriteAllBytesAsync(Path.Combine(neufs, kv.Key), o);
        }
        // Les plans des cartes (dessins SVG) que ces données citent : seulement ceux de tarkov.dev, et sans rien d'exécutable dedans.
        using var dDef = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(neufs, "cartes_def.json")));
        foreach (var g in dDef.RootElement.EnumerateArray())
            foreach (var m in A(g, "maps"))
            {
                string sp = S(m, "svgPath");
                if (string.IsNullOrEmpty(sp) || !sp.StartsWith("https://assets.tarkov.dev/")) continue;
                string nom = sp.Substring(sp.LastIndexOf('/') + 1);
                if (!Regex.IsMatch(nom, "^[A-Za-z0-9_-]+\\.svg$")) continue;
                // Pendant les essais, un plan absent du dossier source est simplement sauté.
                if (Source != null && !File.Exists(Path.Combine(Source, "cartes", nom))) continue;
                var o = await Prendre(http, sp, Path.Combine("cartes", nom));
                string txt = Encoding.UTF8.GetString(o);
                if (!txt.Contains("<svg") || txt.Contains("<script")) continue;
                await File.WriteAllBytesAsync(Path.Combine(neufs, "cartes", nom), o);
            }
    }

    /// <summary>Les fichiers du PvP (quêtes et cartes de ce mode), dans leur dossier à part.</summary>
    static async Task TelechargerPvp(HttpClient http, string dossier)
    {
        foreach (var kv in AdressesPvp)
        {
            var o = await Prendre(http, kv.Value, Path.Combine("regular", kv.Key));
            using (JsonDocument.Parse(o)) { }
            await File.WriteAllBytesAsync(Path.Combine(dossier, kv.Key), o);
        }
    }
}
