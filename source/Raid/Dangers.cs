namespace BarakTracker;

public static class Dangers
{
    /// <summary>Phrase d'alerte si ta capture te place dans une zone minée, tout près d'une, ou si le trait droit
    /// vers ta cible en traverse une. Les zones viennent des données publiques des cartes. Sinon : rien.</summary>
    public static string Phrase(Pos p, CibleInfo cible, CarteInfo carte)
    {
        if (p == null || carte == null || carte.Dangers.Count == 0) return null;
        DangerInfo pres = null; double dPres = double.MaxValue, qx = 0, qz = 0;
        foreach (var d in carte.Dangers)
        {
            if (d.Type == "sniper" || d.Contour == null) continue;
            if (d.Haut > d.Bas && (p.Y < d.Bas - 3 || p.Y > d.Haut + 3)) continue;
            if (Geo.Dedans(d.Contour, p.X, p.Z))
                return d.Type == "mines" ? "Attention ! Tu es dans une zone minée. Fais demi-tour tout de suite." : "Attention ! Zone dangereuse. Ne reste pas ici.";
            var (x, z, dist) = Geo.PlusProche(d.Contour, p.X, p.Z);
            // Une zone minée s'annonce à 35 mètres. Un piège (Le labyrinthe en est plein) seulement de tout près :
            // sinon on en parlerait à chaque capture.
            if (dist > (d.Type == "mines" ? 35 : 8)) continue;
            if (dist < dPres) { dPres = dist; pres = d; qx = x; qz = z; }
        }
        if (pres != null)
        {
            string dir = Geo.Direction(p, qx, qz);
            return "Attention : " + (pres.Type == "mines" ? "zone minée" : "zone dangereuse") + " à " + Math.Max(5, (int)(Math.Round(dPres / 5) * 5)) + " mètres"
                + (dir.Length > 0 ? ", " + dir : "") + ". N'y va pas.";
        }
        if (cible != null)
            foreach (var d in carte.Dangers)
            {
                if (d.Type != "mines" || d.Contour == null || Geo.Dedans(d.Contour, cible.X, cible.Z)) continue;
                if (Geo.Coupe(d.Contour, p.X, p.Z, cible.X, cible.Z))
                    return "Attention : une zone minée est entre toi et " + (cible.Type == "sortie" ? "ta sortie" : "ton objectif") + ". Contourne-la, regarde la carte.";
            }
        return null;
    }
}
