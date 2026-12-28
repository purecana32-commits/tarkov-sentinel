namespace BarakTracker;

/// <summary>
/// Ton rythme en raid, appris sur tes propres raids : combien de mètres tu fais par minute entre ta première et ta
/// dernière capture (combats et fouilles compris). Il sert à calculer ce qui tient dans le temps qui reste et quand
/// te dire de partir. Sans assez de raids, on garde la valeur d'origine. Le rythme appris ne fait jamais partir plus tard.
/// </summary>
public static class Rythme
{
    /// <summary>Valeur d'origine : 120 mètres par minute (2 mètres par seconde).</summary>
    public const double Defaut = 120;
    const double Mini = 45;
    const int RaidsMini = 3, RaidsMaxi = 12;

    /// <summary>Un raid compte s'il a duré assez et s'il a assez de captures pour mesurer quelque chose.</summary>
    public static bool Mesurable(RaidFait r) => r.SecondesTrace >= 180 && r.Captures >= 4 && r.Metres >= 100;

    /// <summary>Le rythme du mode affiché, en mètres par minute, et sur combien de raids il est appris. À appeler sous le verrou.</summary>
    public static (double mParMin, int raids) Appris()
    {
        var l = (Etat.S.Raids ?? new()).Where(r => r.Mode == Etat.Mode && Mesurable(r))
            .Reverse().Take(RaidsMaxi).Select(r => r.Metres / (r.SecondesTrace / 60.0)).OrderBy(x => x).ToList();
        if (l.Count < RaidsMini) return (Defaut, l.Count);
        double mediane = l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2;
        return (Math.Clamp(mediane, Mini, Defaut), l.Count);
    }

    /// <summary>Quand tu files droit vers la sortie, tu vas plus vite que ta moyenne du raid : une fois et demie, sans dépasser la valeur d'origine. À appeler sous le verrou.</summary>
    public static double VersLaSortie()
    {
        var (v, n) = Appris();
        return n < RaidsMini ? Defaut : Math.Clamp(v * 1.5, 60, Defaut);
    }
}
