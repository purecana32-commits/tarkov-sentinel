namespace BarakTracker;

/// <summary>Où en est une quête : S = "active", "finie", "echouee" ou "retiree" ; T = depuis quand ;
/// M = c'est toi qui l'as dit sur l'écran (pas le jeu).</summary>
public class QStat { public string S { get; set; } public DateTime T { get; set; } public bool M { get; set; } }

public class Sauvegarde
{
    public Dictionary<string, Dictionary<string, QStat>> Quetes { get; set; } = new();
    public HashSet<string> Coches { get; set; } = new();   // ancien format, repris dans CochesMode
    public Dictionary<string, HashSet<string>> CochesMode { get; set; } = new();
    /// <summary>Par mode de jeu : les compteurs que tu tiens toi-même (exemple : 2 scavs tués sur 5).</summary>
    public Dictionary<string, Dictionary<string, int>> CompteursMode { get; set; } = new();
    /// <summary>Par mode de jeu : les clés de quête que tu as dit avoir (true) ou ne pas avoir (false). Le programme ne voit pas ton inventaire.</summary>
    public Dictionary<string, Dictionary<string, bool>> ClesMode { get; set; } = new();
    /// <summary>Par mode de jeu : date du dernier nouveau départ (wipe). Ce qui est plus vieux est oublié.</summary>
    public Dictionary<string, DateTime> Remises { get; set; } = new();
    /// <summary>Par mode de jeu : le pourcentage de chaque quête lu sur ta capture de la liste des quêtes du jeu.</summary>
    public Dictionary<string, Dictionary<string, Avancee>> AvanceeMode { get; set; } = new();
    /// <summary>Par mode de jeu : les chapitres de l'histoire lus sur tes captures de l'onglet Histoire.</summary>
    public Dictionary<string, Dictionary<string, ChapitreLu>> HistoireMode { get; set; } = new();
    /// <summary>Heure de la dernière capture de menu déjà regardée (pour ne pas la relire à chaque démarrage).</summary>
    public DateTime DerniereLecture { get; set; }
    /// <summary>Heure de la dernière capture de la liste des quêtes (onglet Annexes) lue.</summary>
    public DateTime DerniereListe { get; set; }
    /// <summary>Raid en cours : ta cible choisie à la main et les endroits passés, pour les retrouver si le programme redémarre.</summary>
    public DateTime? RaidDebut { get; set; }
    public List<string> RaidPasses { get; set; } = new();
    public CibleSauvee RaidCible { get; set; }
    /// <summary>Raid en cours : ta liste de sorties (lue sur ta capture ou dite à la main), pour la retrouver si le programme redémarre.</summary>
    public ListeSorties RaidSorties { get; set; }
    /// <summary>Tes raids finis (bilan et historique), tous modes confondus ; chaque raid porte son mode.</summary>
    public List<RaidFait> Raids { get; set; } = new();
}

public class CibleSauvee
{
    public string Type { get; set; } public string Id { get; set; } public string Nom { get; set; } public string Obj { get; set; }
    public double X { get; set; } public double Y { get; set; } public double Z { get; set; } public bool AY { get; set; }
}

/// <summary>Ta liste de sorties pour un raid : celles que le jeu affiche quand tu appuies deux fois sur O.
/// Ids = les sorties de la carte qui y sont ; Doute = celles que le jeu marque « ??? » (pas sûres d'être ouvertes) ;
/// PasReconnues = lignes de la liste dont je n'ai pas retrouvé le nom ; Main = tu l'as dite toi-même sur l'écran.
/// Une liste n'est jamais modifiée : chaque changement en fabrique une nouvelle.</summary>
public class ListeSorties
{
    public DateTime T { get; set; }
    public bool Main { get; set; }
    public List<string> Ids { get; set; } = new();
    public List<string> Doute { get; set; } = new();
    public List<string> PasReconnues { get; set; } = new();
}

public class Avancee { public double P { get; set; } public DateTime T { get; set; } public string Aide { get; set; } }

/// <summary>Un raid fini, pour le bilan et l'historique.</summary>
public class RaidFait
{
    public DateTime Debut { get; set; }
    public DateTime Fin { get; set; }
    public string Carte { get; set; }
    public string Mode { get; set; }
    public int Captures { get; set; }
    public int Metres { get; set; }
    /// <summary>Secondes entre ta première et ta dernière capture du raid (0 = pas mesuré) : avec Metres, cela donne ton rythme.</summary>
    public int SecondesTrace { get; set; }
    /// <summary>Objectifs cochés pendant ce raid (texte prêt à lire).</summary>
    public List<string> Faits { get; set; } = new();
    /// <summary>Objectifs « sors vivant » comptés tout seuls à la fin (pour les retirer si tu dis que tu es mort).</summary>
    public List<string> SortieObjs { get; set; } = new();
    /// <summary>Ta réponse à « tu es sorti vivant ? » (vide = pas encore répondu).</summary>
    public bool? Vivant { get; set; }
    /// <summary>La sortie comptée toute seule a déjà été retirée (réponse « mort ») : on ne la retire pas une deuxième fois.</summary>
    public bool SortieRetiree { get; set; }
}
