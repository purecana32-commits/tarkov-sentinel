namespace BarakTracker;

/// <summary>Bilan de chaque raid et historique. Le programme ne sait pas si tu es sorti vivant : il te le demande.</summary>
public static class Bilan
{
    static HashSet<string> cochesDebut; static DateTime? pour;

    /// <summary>Début de raid : on retient ce qui était déjà coché. À appeler sous le verrou.</summary>
    public static void Debut(DateTime? debut)
    {
        pour = debut;
        cochesDebut = debut == null ? null : new HashSet<string>(Etat.CochesDuMode());
    }

    /// <summary>Fin de raid : on range le raid dans l'historique (une seule fois).</summary>
    public static void Fin(List<string> sortieObjs)
    {
        lock (Etat.Verrou)
        {
            if (Etat.Debut == null || Etat.Fin == null) return;
            var s = Etat.S; s.Raids ??= new();
            if (s.Raids.Any(x => x.Debut == Etat.Debut.Value)) return;
            var r = new RaidFait { Debut = Etat.Debut.Value, Fin = Etat.Fin.Value, Carte = Etat.CarteId, Mode = Etat.Mode, Captures = Etat.Trace.Count };
            double m = 0;
            for (int i = 1; i < Etat.Trace.Count; i++) m += Math.Sqrt(Math.Pow(Etat.Trace[i][0] - Etat.Trace[i - 1][0], 2) + Math.Pow(Etat.Trace[i][1] - Etat.Trace[i - 1][1], 2));
            r.Metres = (int)Math.Round(m);
            if (Etat.TraceDebut != null && Etat.TraceFin != null) r.SecondesTrace = (int)Math.Max(0, (Etat.TraceFin.Value - Etat.TraceDebut.Value).TotalSeconds);
            if (cochesDebut != null && pour == Etat.Debut) r.Faits = Etat.CochesDuMode().Where(id => !cochesDebut.Contains(id)).Select(Journal.NomObjectif).ToList();
            r.SortieObjs = sortieObjs?.Distinct().ToList() ?? new();
            s.Raids.Add(r);
            while (s.Raids.Count > 80) s.Raids.RemoveAt(0);
            Journal.Ecrire("bilan : raid de " + Math.Round((r.Fin - r.Debut).TotalMinutes) + " min, " + r.Captures + " capture(s), environ " + r.Metres + " m, " + r.Faits.Count + " objectif(s) coché(s)");
            if (Rythme.Mesurable(r))
            {
                var (v, n) = Rythme.Appris();
                Journal.Ecrire("rythme : " + Math.Round(r.Metres / (r.SecondesTrace / 60.0)) + " m par minute pendant ce raid ; "
                    + (n >= 3 ? "rythme appris : " + Math.Round(v) + " m par minute sur " + n + " raid(s)" : "pas encore assez de raids pour apprendre ton rythme (" + n + " sur 3)"));
            }
        }
    }

    /// <summary>Ta réponse à « tu es sorti vivant ? ». Mort : la sortie comptée toute seule est retirée.</summary>
    public static bool Repondre(long debutMs, bool vivant, string qui)
    {
        lock (Etat.Verrou)
        {
            var r = (Etat.S.Raids ?? new()).LastOrDefault(x => new DateTimeOffset(x.Debut).ToUnixTimeMilliseconds() == debutMs);
            if (r == null) return false;
            if (!vivant && r.Vivant != false && r.Mode == Etat.Mode && !r.SortieRetiree)
            {
                r.SortieRetiree = true;
                foreach (var id in r.SortieObjs)
                {
                    if (!Donnees.Objectifs.TryGetValue(id, out var o)) continue;
                    var cp = Etat.CompteursDuMode();
                    if (o.Nb > 1 && cp.TryGetValue(id, out var n)) { if (n <= 1) cp.Remove(id); else cp[id] = n - 1; }
                    Etat.CochesDuMode().Remove(id);
                    Etat.OublierAvancee(id);
                    Journal.Ecrire("bilan : sortie retirée (mort) : " + Journal.NomObjectif(id));
                }
            }
            // Tu avais répondu « Mort » par erreur, puis « Sorti vivant » : la sortie retirée est comptée de nouveau.
            else if (vivant && r.SortieRetiree && r.Mode == Etat.Mode)
            {
                r.SortieRetiree = false;
                foreach (var id in r.SortieObjs)
                {
                    if (!Donnees.Objectifs.TryGetValue(id, out var o) || Etat.EstCoche(id)) continue;
                    if (o.Nb > 1)
                    {
                        var cp = Etat.CompteursDuMode(); int n = (cp.TryGetValue(id, out var n0) ? n0 : 0) + 1;
                        cp[id] = Math.Min(n, o.Nb);
                        if (n >= o.Nb) Etat.CochesDuMode().Add(id);
                    }
                    else Etat.CochesDuMode().Add(id);
                    Etat.OublierAvancee(id);
                    Journal.Ecrire("bilan : sortie comptée de nouveau (sorti vivant) : " + Journal.NomObjectif(id));
                }
            }
            r.Vivant = vivant;
            Journal.Ecrire(qui + " : raid de " + r.Debut.ToString("HH:mm") + " -> " + (vivant ? "sorti vivant" : "mort"));
            return true;
        }
    }

    /// <summary>Pour l'écran : le dernier raid et les chiffres du mode affiché. À appeler sous le verrou.</summary>
    public static JsonObject Json()
    {
        var tous = (Etat.S.Raids ?? new()).Where(r => r.Mode == Etat.Mode).ToList();
        if (tous.Count == 0) return null;
        static long Ms(DateTime t) => new DateTimeOffset(t).ToUnixTimeMilliseconds();
        string Nom(string id) => id != null && Donnees.Cartes.TryGetValue(id, out var c) ? c.Nom : "Carte inconnue";
        JsonObject Fiche(RaidFait r, bool detail)
        {
            var j = new JsonObject { ["debut"] = Ms(r.Debut), ["carte"] = Nom(r.Carte), ["minutes"] = (int)Math.Round((r.Fin - r.Debut).TotalMinutes) };
            if (r.Vivant != null) j["vivant"] = r.Vivant.Value;
            if (!detail) return j;
            j["fin"] = Ms(r.Fin); j["captures"] = r.Captures; j["metres"] = r.Metres; j["sortie"] = r.SortieObjs.Count > 0;
            var f = new JsonArray(); foreach (var x in r.Faits) f.Add(x);
            j["faits"] = f;
            return j;
        }
        var liste = new JsonArray();
        foreach (var r in Enumerable.Reverse(tous).Take(10)) liste.Add(Fiche(r, false));
        return new JsonObject
        {
            ["dernier"] = Fiche(tous[^1], true), ["total"] = tous.Count,
            ["vivants"] = tous.Count(r => r.Vivant == true), ["morts"] = tous.Count(r => r.Vivant == false), ["liste"] = liste
        };
    }
}
