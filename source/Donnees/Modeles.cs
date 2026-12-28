namespace BarakTracker;

/// <summary>Une sortie. Nom = en français ; NomDonnees = son nom dans les données (en anglais), pour la reconnaître sur une capture.</summary>
public class SortieInfo { public string Id, Nom, NomDonnees, Faction; public double X, Y, Z; public bool Simple, Spec; }

public class RepereInfo { public string Nom; public double X, Z; }

/// <summary>Zone dangereuse d'une carte. Type : "mines", "sniper" (tireur d'élite possible) ou "danger".</summary>
public class DangerInfo { public string Type; public double X, Z, Haut, Bas; public double[][] Contour; }

/// <summary>Boss possible sur une carte. Chance en pour cent (chiffres des données PvE).</summary>
public class BossInfo { public string Nom; public int Chance; }

/// <summary>Un endroit à fouiller (mode farm) : un ou plusieurs contenants de valeur tout proches. Score = intérêt.</summary>
public class ButinInfo { public string Id, Nom, Cat; public double X, Y, Z; public int Score; }

/// <summary>Un endroit où une clé peut apparaître (N = nombre d'objets possibles à cet endroit : moins il y en a, plus elle a de chances d'y être).</summary>
public class ClePoint { public string Id, Carte; public double X, Y, Z; public int N; }

/// <summary>Une clé demandée par une quête. Sol = les endroits où elle peut apparaître ; Textes = ce qu'en dit le wiki, par carte.</summary>
public class CleInfo
{
    public string Id, Nom;
    public List<ClePoint> Sol = new();
    public Dictionary<string, List<string>> Textes = new();
}

public class CarteInfo
{
    public string Id, Nom, Groupe; public int Duree;
    public List<SortieInfo> Sorties = new(); public List<RepereInfo> Reperes = new();
    public List<DangerInfo> Dangers = new(); public List<BossInfo> Boss = new(); public List<ButinInfo> Butin = new();
}

/// <summary>Un endroit d'objectif. Contour = la zone au sol (x, z), entre les hauteurs Bas et Haut.</summary>
public class PtInfo { public string Carte; public double X, Y, Z, Haut, Bas; public double[][] Contour; }

public class ObjInfo
{
    /// <summary>Fir = l'objet doit avoir été trouvé en raid (on ne peut pas l'acheter pour finir la quête).</summary>
    public string Id, Type, Texte, Apporter; public int Nb; public bool Opt, Sortie, Fir;
    public List<PtInfo> Pts = new(); public List<string> Cartes = new(), Cles = new();
    /// <summary>Les clés qu'il faut pour cet objectif : une de chaque groupe (identifiants du jeu).</summary>
    public List<string[]> ClesIds = new();
}

/// <summary>Une balle vendue contre de l'argent. Prix = en roubles pour une balle ; PrixMonnaie = dans la monnaie du marchand.
/// Quete = la quête à finir avant (ou null). Limite = combien on peut en prendre à chaque réassort (0 = pas dit).</summary>
public class OffreInfo { public string Marchand, Quete, Monnaie = "RUB"; public int Niveau = 1, Limite; public double Prix, PrixMonnaie; }

/// <summary>Un troc : Nb balles contre des objets (leur nom français, leur nombre).</summary>
public class TrocInfo { public string Marchand, Quete; public int Niveau = 1; public double Nb = 1; public List<(string Nom, double Nb)> Contre = new(); }

/// <summary>Une balle. Type : "bullet" (balle) ou "buckshot" (chevrotine : Plombs projectiles de Degats chacun).
/// Usure = ce qu'elle enlève au gilet. Puces = on peut l'acheter au marché aux puces.</summary>
public class BalleInfo
{
    public string Id, Calibre, Type, Nom, Court;
    public int Degats, Penetration, Usure, Plombs = 1, Vitesse;
    public bool Tracante, Puces;
    public List<OffreInfo> Offres = new(); public List<TrocInfo> Trocs = new();
}

/// <summary>Une arme et le calibre des balles qu'elle tire.</summary>
public class ArmeInfo { public string Id, Nom, Court, Calibre; }

/// <summary>Un marchand qui vend ou troque des balles. Cle = son nom dans les données ("prapor", "jaeger"…).
/// Niveaux = ce que le jeu demande pour chaque niveau du marchand (ton niveau, ta réputation chez lui).</summary>
public class MarchandInfo
{
    public string Id, Cle, Nom;
    public List<(int Niveau, int Joueur, double Reputation)> Niveaux = new();
    public int NiveauMax => Niveaux.Count == 0 ? 1 : Math.Clamp(Niveaux.Max(n => n.Niveau), 1, 4);
}

/// <summary>Tout ce que le conseiller de balles sait : les balles, qui les vend, les armes. Date = jour du téléchargement.</summary>
public class BallesInfo
{
    public DateTime? Date;
    public Dictionary<string, MarchandInfo> Marchands = new();
    public List<BalleInfo> Balles = new();
    public List<ArmeInfo> Armes = new();
    public bool Pret => Balles.Count > 0;
}

/// <summary>Prerequis = les quêtes à avoir (finies, ou seulement prises) avant celle-ci. Suite = celles qu'elle débloque une fois finie.
/// Ce qu'elle rapporte : Xp = l'expérience ; Ouvre = les marchands qu'elle ouvre ; Offres = combien d'achats elle ouvre chez les marchands
/// (Achats = le nom des premiers). Echec = les quêtes qui, une fois finies, font échouer celle-ci (un choix à faire).</summary>
public class QueteInfo
{
    public string Id, Nom, Wiki, Marchand = "", Faction = "Any";
    public int Niveau, NiveauMarchand, Ordre = int.MaxValue, Xp, Offres;
    public bool Kappa;
    public List<ObjInfo> Objectifs = new();
    public List<(string Id, string[] Statuts)> Prerequis = new();
    public List<string> Suite = new(), Ouvre = new(), Achats = new(), Echec = new();
}
