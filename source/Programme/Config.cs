namespace BarakTracker;

/// <summary>Les réglages du programme, gardés dans donnees\config.json.</summary>
public class Config
{
    public int Port { get; set; } = 7420;
    /// <summary>Vue téléphone : le programme répond aussi aux appareils du réseau de la maison (avec la clé du QR code).</summary>
    public bool Telephone { get; set; }
    public string Cle { get; set; } = "";
    public bool Voix { get; set; } = true;
    public bool Bip { get; set; } = true;
    public int BipSecondes { get; set; } = 60;

    /// <summary>Dossiers à imposer. Vide = trouvé tout seul (jeu officiel : Steam ou lanceur BSG ; captures : Documents).</summary>
    public string DossierJournaux { get; set; } = "";
    public string DossierJournauxSpt { get; set; } = "";
    public string DossierCaptures { get; set; } = "";
    /// <summary>Dossier des profils SPT (vide = trouvé tout seul à côté des journaux SPT).</summary>
    public string DossierProfilsSpt { get; set; } = "";

    /// <summary>Guide automatique : en raid, le programme choisit tout seul le prochain endroit où aller.</summary>
    public bool Guide { get; set; } = true;
    /// <summary>"pmc" ou "scav" : sert à choisir les bonnes sorties.</summary>
    public string Camp { get; set; } = "pmc";
    /// <summary>Mode farm (option) : en raid, le guide passe aussi par les coffres, caisses, ordinateurs et caches.</summary>
    public bool Farm { get; set; }
    /// <summary>En PvP, la voix ne dit que l'essentiel (le son du jeu compte plus).</summary>
    public bool VoixCourtePvp { get; set; } = true;

    /// <summary>Touche qui fait passer la carte devant le jeu ("" = aucune). Les touches possibles sont dans Devant.Touches.</summary>
    public string ToucheDevant { get; set; } = "F9";
    /// <summary>Place de la carte quand elle est devant le jeu : "grand" (au milieu), "moyen" (à droite) ou "petit" (en haut à droite).</summary>
    public string DevantTaille { get; set; } = "grand";

    /// <summary>Régler la touche de capture tout seul : si la capture d'écran du jeu n'a pas de touche qui marche, le programme
    /// met F10 dans le fichier des commandes du jeu (jeu fermé, copie d'avant gardée). C'est la seule chose qu'il écrit côté jeu.</summary>
    public bool ReglerCapture { get; set; } = true;

    /// <summary>Ménage automatique : les captures du jeu partent toutes seules dès qu'elles ont servi.</summary>
    public bool Nettoyer { get; set; } = true;
    /// <summary>Place maximale des captures du jeu, en Mo (0 = pas de limite). Au-delà, les plus vieilles partent.</summary>
    public int CapturesMaxMo { get; set; } = 2048;
    /// <summary>Effacer les captures pour de bon, au lieu de les mettre à la corbeille de Windows. À choisir soi-même.</summary>
    public bool CapturesDefinitif { get; set; }

    /// <summary>Ton niveau dans le jeu (0 = pas dit). Ancien réglage unique : vaut pour le PvE et SPT.</summary>
    public int Niveau { get; set; }
    /// <summary>Ton niveau par mode de jeu (le PvE et le PvP n'ont pas le même personnage).</summary>
    public Dictionary<string, int> Niveaux { get; set; } = new();
    /// <summary>Le niveau de tes marchands, par mode de jeu puis par marchand ("prapor", "skier"… ; 0 = pas encore ouvert).
    /// Le programme ne peut pas le voir : c'est toi qui le dis dans « Quelles balles acheter ? ».</summary>
    public Dictionary<string, Dictionary<string, int>> Marchands { get; set; } = new();
    /// <summary>Ton arme du moment, par mode de jeu (identifiant du jeu) : le conseiller de balles s'ouvre dessus.</summary>
    public Dictionary<string, string> Armes { get; set; } = new();
    /// <summary>Mode choisi à la main : "" = automatique (d'après le jeu), "Pve", "Regular" (le PvP) ou "PvpSeason" (PvP saison). ModeChoisiT = quand.</summary>
    public string ModeChoisi { get; set; } = "";
    public DateTime ModeChoisiT { get; set; }

    static string Fichier => Path.Combine(Program.DossierDonnees, "config.json");
    static readonly JsonSerializerOptions Lisible = new() { WriteIndented = true };

    public static Config Charger()
    {
        Config c = null; bool repris = false;
        try
        {
            c = Disque.Lire<Config>(Fichier);
            if (c == null && File.Exists(Fichier + ".bak")) throw new FileNotFoundException("le fichier manque");
        }
        catch (Exception ex)
        {
            // Réglages abîmés (coupure de courant, fichier modifié à la main) : on met le fichier de côté sans l'effacer,
            // et on reprend les réglages d'avant s'ils se lisent encore. Sinon, les réglages d'origine.
            string cote = "config.illisible-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".json";
            try { if (File.Exists(Fichier)) File.Move(Fichier, Path.Combine(Program.DossierDonnees, cote), true); }
            catch { try { File.Copy(Fichier, Path.Combine(Program.DossierDonnees, cote), true); } catch { } }
            try { c = Disque.Lire<Config>(Fichier + ".bak"); } catch { }
            Journal.Ecrire("ATTENTION : config.json illisible (" + ex.Message + ") : " + (c != null ? "réglages repris depuis la copie d'avant (config.json.bak)" : "réglages d'origine remis")
                + ". Le fichier abîmé est gardé sous le nom " + cote + "."
                + " Par prudence, deux réglages sont coupés : « régler la touche de capture tout seul » et « effacer les captures pour de bon ». Rallume-les dans les réglages si tu les veux.");
            repris = true;
        }
        c ??= new Config();
        // On ne sait plus ce que tu avais choisi en dernier : dans le doute, le programme n'écrit pas dans les réglages du jeu
        // et n'efface rien pour de bon. (La copie d'avant date d'avant ton dernier changement : elle peut dire le contraire.)
        if (repris) { c.ReglerCapture = false; c.CapturesDefinitif = false; }
        c.Niveaux ??= new(); c.ModeChoisi ??= ""; c.ToucheDevant ??= ""; c.DevantTaille ??= "grand"; c.Cle ??= ""; c.Camp ??= "pmc";
        // Un fichier modifié à la main ne doit pas pouvoir donner une valeur impossible.
        if (c.Port < 1024 || c.Port > 65535) c.Port = 7420;
        c.BipSecondes = Math.Clamp(c.BipSecondes, 20, 300);
        if (c.CapturesMaxMo < 0) c.CapturesMaxMo = 0;
        if (c.Niveau < 0 || c.Niveau > 79) c.Niveau = 0;
        if (c.DevantTaille is not ("grand" or "moyen" or "petit")) c.DevantTaille = "grand";
        if (c.ToucheDevant != "" && !Devant.Connue(c.ToucheDevant)) c.ToucheDevant = "";
        if (c.ModeChoisi is not ("" or "Pve" or "Regular" or "PvpSeason")) c.ModeChoisi = "";
        c.Armes ??= new(); c.Marchands ??= new();
        foreach (var mode in c.Marchands.Keys.ToList())
        {
            var d = c.Marchands[mode] ??= new();
            foreach (var m in d.Keys.ToList()) d[m] = Math.Clamp(d[m], 0, 4);
        }
        if (repris) c.Sauver();   // un bon fichier est réécrit tout de suite
        return c;
    }

    /// <summary>Écrit d'abord à côté, puis remplace : une coupure de courant ne laisse jamais un fichier à moitié écrit.
    /// Les réglages d'avant restent une fois dans config.json.bak.</summary>
    public void Sauver()
    {
        try { lock (Lisible) Disque.Ecrire(Fichier, JsonSerializer.Serialize(this, Lisible)); }
        catch (Exception ex) { Journal.Erreur("écriture de config.json", ex); }
    }

    /// <summary>Ton niveau dans le mode affiché (0 = pas dit).</summary>
    public int NiveauDuMode()
    {
        string m = Etat.Mode;
        if (Niveaux != null && Niveaux.TryGetValue(m, out var n)) return n;
        return Etat.EstPvp(m) ? 0 : Niveau;
    }
}
