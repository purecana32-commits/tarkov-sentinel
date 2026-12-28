namespace BarakTracker;

/// <summary>
/// Petits outils pour lire les fichiers de données (JSON) sans se soucier de ce qui manque :
/// une valeur absente donne null, 0, false ou une liste vide, jamais une erreur.
/// </summary>
static class Js
{
    /// <summary>Le contenu d'un fichier, sans la marque d'encodage du début s'il y en a une.</summary>
    public static byte[] Octets(string fichier)
    {
        var o = File.ReadAllBytes(fichier);
        if (o.Length >= 3 && o[0] == 0xEF && o[1] == 0xBB && o[2] == 0xBF) return o.AsSpan(3).ToArray();
        return o;
    }

    /// <summary>Un fichier de textes « identifiant → texte ». Vide si le fichier n'est pas là.</summary>
    public static Dictionary<string, string> Dico(string fichier)
    {
        var d = new Dictionary<string, string>();
        if (!File.Exists(fichier)) return d;
        using var doc = JsonDocument.Parse(Octets(fichier));
        var r = doc.RootElement;
        if (r.ValueKind == JsonValueKind.Object && r.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object) r = data;
        if (r.ValueKind != JsonValueKind.Object) return d;
        foreach (var p in r.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.String) d[p.Name] = p.Value.GetString();
        return d;
    }

    /// <summary>Un texte.</summary>
    public static string S(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    /// <summary>Un nombre.</summary>
    public static double N(JsonElement e, string p, double def = 0) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : def;
    /// <summary>Un oui / non.</summary>
    public static bool B(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.True;
    /// <summary>Un objet.</summary>
    public static bool O(JsonElement e, string p, out JsonElement v) { v = default; return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out v) && v.ValueKind == JsonValueKind.Object; }
    /// <summary>Une liste.</summary>
    public static List<JsonElement> A(JsonElement e, string p)
    {
        var l = new List<JsonElement>();
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Array)
            foreach (var x in v.EnumerateArray()) l.Add(x);
        return l;
    }
    /// <summary>Les textes d'une liste (ce qui n'est pas un texte est laissé de côté).</summary>
    public static IEnumerable<string> Chaines(JsonElement e, string p) => A(e, p).Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString());

    public static string Str(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString() : e.ValueKind == JsonValueKind.Null || e.ValueKind == JsonValueKind.Undefined ? "" : e.ToString();

    /// <summary>Arrondi au dixième : bien assez précis pour la page, et un fichier plus léger.</summary>
    public static double R(double v) => Math.Round(v, 1);

    /// <summary>Position (x, y, z) arrondie, ajoutée à un objet destiné à la page.</summary>
    public static JsonObject Place(this JsonObject j, double x, double y, double z) { j["x"] = R(x); j["y"] = R(y); j["z"] = R(z); return j; }
    public static JsonObject Place(this JsonObject j, JsonElement position) => j.Place(N(position, "x"), N(position, "y"), N(position, "z"));

    /// <summary>Le contour au sol d'une zone, pour la page (rien si la zone n'en a pas, ou s'il est trop compliqué).</summary>
    public static JsonArray Contour(JsonElement e)
    {
        var pts = A(e, "outline");
        if (pts.Count < 3 || pts.Count > 24) return null;
        var a = new JsonArray();
        foreach (var p in pts) { var q = new JsonArray(); q.Add(R(N(p, "x"))); q.Add(R(N(p, "z"))); a.Add(q); }
        return a;
    }

    /// <summary>Le même contour pour les calculs du programme (rien s'il a moins de trois points).</summary>
    public static double[][] ContourExact(JsonElement e)
    {
        var bord = A(e, "outline");
        return bord.Count >= 3 ? bord.Select(q => new[] { N(q, "x"), N(q, "z") }).ToArray() : null;
    }

    public static JsonArray Arr(params double[] v) { var a = new JsonArray(); foreach (var x in v) a.Add(Math.Round(x, 5)); return a; }
    public static JsonArray Liste(IEnumerable<string> textes) { var a = new JsonArray(); foreach (var t in textes) a.Add(t); return a; }
}
