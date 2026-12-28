namespace BarakTracker;

/// <summary>Petits calculs sur la carte : distances, directions, zones.</summary>
public static class Geo
{
    /// <summary>Distance au sol entre deux points, en mètres.</summary>
    public static double Distance(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>Où est le point (tx, tz) par rapport à ton regard : « tout droit », « devant à gauche », « derrière toi »…
    /// Vide si la capture ne dit pas où tu regardes.</summary>
    public static string Direction(Pos p, double tx, double tz)
    {
        if (double.IsNaN(p.Cap)) return "";
        double th = p.Cap * Math.PI / 180, fx = Math.Sin(th), fz = Math.Cos(th), dx = tx - p.X, dz = tz - p.Z;
        double rel = Math.Atan2(dx * fz - dz * fx, dx * fx + dz * fz) * 180 / Math.PI;
        double a = Math.Abs(rel); string cote = rel > 0 ? "droite" : "gauche";
        if (a <= 22.5) return "tout droit";
        if (a <= 67.5) return "devant à " + cote;
        if (a <= 112.5) return "à " + cote;
        if (a <= 157.5) return "derrière à " + cote;
        return "derrière toi";
    }

    public static bool Dedans(double[][] c, double x, double z)
    {
        if (c == null || c.Length < 3) return false;
        bool d = false;
        for (int i = 0, j = c.Length - 1; i < c.Length; j = i++)
            if ((c[i][1] > z) != (c[j][1] > z) && x < (c[j][0] - c[i][0]) * (z - c[i][1]) / (c[j][1] - c[i][1]) + c[i][0]) d = !d;
        return d;
    }

    /// <summary>Le point du bord le plus proche de (x, z), et sa distance.</summary>
    public static (double x, double z, double d) PlusProche(double[][] c, double x, double z)
    {
        double mx = x, mz = z, md = double.MaxValue;
        for (int i = 0, j = c.Length - 1; i < c.Length; j = i++)
        {
            double ax = c[j][0], az = c[j][1], bx = c[i][0], bz = c[i][1];
            double vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz;
            double t = l2 <= 0 ? 0 : Math.Clamp(((x - ax) * vx + (z - az) * vz) / l2, 0, 1);
            double qx = ax + t * vx, qz = az + t * vz, d = Math.Sqrt((x - qx) * (x - qx) + (z - qz) * (z - qz));
            if (d < md) { md = d; mx = qx; mz = qz; }
        }
        return (mx, mz, md);
    }

    static double Sens(double ax, double az, double bx, double bz, double cx, double cz) => (bx - ax) * (cz - az) - (bz - az) * (cx - ax);

    /// <summary>Le trait droit de A à B traverse-t-il le bord de cette zone ?</summary>
    public static bool Coupe(double[][] c, double ax, double az, double bx, double bz)
    {
        for (int i = 0, j = c.Length - 1; i < c.Length; j = i++)
        {
            double d1 = Sens(ax, az, bx, bz, c[j][0], c[j][1]), d2 = Sens(ax, az, bx, bz, c[i][0], c[i][1]);
            double d3 = Sens(c[j][0], c[j][1], c[i][0], c[i][1], ax, az), d4 = Sens(c[j][0], c[j][1], c[i][0], c[i][1], bx, bz);
            if (((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0))) return true;
        }
        return false;
    }
}
