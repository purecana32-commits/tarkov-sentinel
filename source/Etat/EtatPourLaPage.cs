namespace BarakTracker;

/// <summary>
/// L'état tel que la page le reçoit (écran du PC et téléphone) : une photo complète, refaite à chaque changement.
/// Chaque morceau a sa petite fonction ; l'ordre des morceaux ne change rien pour la page.
/// </summary>
public static partial class Etat
{
    static long Ms(DateTime t) => new DateTimeOffset(t).ToUnixTimeMilliseconds();
    static JsonArray Tableau(IEnumerable<string> textes) { var a = new JsonArray(); foreach (var x in textes) a.Add(x); return a; }

    public static string Json()
    {
        lock (Verrou)
        {
            bool spt = Mode == "SPT";
            var o = new JsonObject { ["v"] = version, ["maintenant"] = Ms(DateTime.Now), ["mode"] = Mode, ["modeJeu"] = ModeJeu, ["modeChoisi"] = Program.Cfg.ModeChoisi ?? "" };
            o["raid"] = JsonRaid();
            if (Position != null) o["pos"] = JsonPosition();
            o["trace"] = JsonTrace();
            if (Cible != null) o["cible"] = JsonCible();
            AjouterQuetes(o, spt);
            // trajet = l'ordre conseillé pendant le raid.
            if (Trajet != null && RaidEnCours) o["trajet"] = JsonTrajet();
            // sorties = ta liste de sorties de ce raid (lue sur ta capture ou dite à la main) : ids = celles qui y sont, doute = marquées « ??? » par le jeu.
            var ls = Sorties;
            if (ls != null && RaidEnCours && ls.Ids.Count > 0)
                o["sorties"] = new JsonObject { ["t"] = Ms(ls.T), ["main"] = ls.Main, ["ids"] = Tableau(ls.Ids), ["doute"] = Tableau(ls.Doute), ["inconnues"] = Tableau(ls.PasReconnues) };
            // secours = la sortie de secours : si la sortie « de » (celle où tu vas) est fermée ou gardée, l'autre sortie utilisable la plus proche d'elle.
            var sec = Guide.Secours();
            if (sec != null)
            {
                var sc = sec.Value.Secours;
                o["secours"] = new JsonObject { ["de"] = sec.Value.De, ["id"] = sc.Id, ["nom"] = sc.Nom, ["x"] = Math.Round(sc.X, 1), ["y"] = Math.Round(sc.Y, 1), ["z"] = Math.Round(sc.Z, 1), ["d"] = Math.Round(sec.Value.Metres) };
            }
            AjouterConseils(o);
            // alerte = danger vu sur ta dernière capture.
            if (AlerteT != null && !string.IsNullOrEmpty(AlerteTexte) && RaidEnCours) o["alerte"] = new JsonObject { ["t"] = Ms(AlerteT.Value), ["texte"] = AlerteTexte };
            o["avancee"] = JsonAvancee(spt);
            o["histoire"] = JsonHistoire(spt);
            if (LectureT != null) o["lecture"] = new JsonObject { ["t"] = Ms(LectureT.Value), ["texte"] = LectureTexte };
            o["reglages"] = JsonReglages();
            o["build"] = Program.Demarrage;
            // donnees = quelles données du jeu sont en service (PvE ou PvP) : si ça change, la page les redemande.
            o["donnees"] = Donnees.Id;
            o["touche"] = new JsonObject { ["nom"] = ToucheNom, ["defaut"] = ToucheDefaut };
            o["diag"] = new JsonObject
            {
                ["journaux"] = InfoJournaux, ["captures"] = InfoCaptures, ["nb"] = NbCaptures, ["inconnu"] = DernierNomInconnu,
                ["profil"] = spt ? InfoProfil : "", ["nettoyage"] = InfoNettoyage, ["taches"] = InfoTaches, ["sauvegarde"] = Sauvegardes.Info,
                // version du programme ; soucis = vrais problèmes vus par le contrôle « Tout est prêt ? » ; reprise = fichier de quêtes repris d'une copie
                ["version"] = Program.Version, ["soucis"] = Verification.Problemes, ["reprise"] = InfoReprise
            };
            return o.ToJsonString();
        }
    }

    static JsonObject JsonRaid()
    {
        int duree = Mode != "SPT" && CarteId != null && Donnees.Durees.TryGetValue(CarteId, out var c) ? c : 0;
        var raid = new JsonObject { ["carte"] = CarteId, ["chargement"] = Chargement, ["duree"] = duree };
        raid["debut"] = Debut == null ? null : Ms(Debut.Value);
        raid["fin"] = Fin == null ? null : Ms(Fin.Value);
        return raid;
    }

    /// <summary>Où tu es d'après ta dernière capture (cap = vers où tu regardes, s'il est connu).</summary>
    static JsonObject JsonPosition()
    {
        var p = new JsonObject { ["x"] = Math.Round(Position.X, 2), ["y"] = Math.Round(Position.Y, 2), ["z"] = Math.Round(Position.Z, 2), ["t"] = Ms(Position.T), ["carte"] = Position.Carte };
        if (!double.IsNaN(Position.Cap)) p["cap"] = Math.Round(Position.Cap, 1);
        return p;
    }

    /// <summary>Le chemin déjà parcouru pendant ce raid.</summary>
    static JsonArray JsonTrace()
    {
        var tr = new JsonArray();
        foreach (var t in Trace) { var a = new JsonArray(); a.Add(Math.Round(t[0], 1)); a.Add(Math.Round(t[1], 1)); tr.Add(a); }
        return tr;
    }

    static JsonObject JsonCible()
    {
        var jc = new JsonObject { ["type"] = Cible.Type, ["id"] = Cible.Id, ["nom"] = Cible.Nom, ["x"] = Cible.X, ["z"] = Cible.Z };
        if (Cible.AY) jc["y"] = Cible.Y;
        if (Cible.Auto) jc["auto"] = true;
        if (!string.IsNullOrEmpty(Cible.Obj)) jc["obj"] = Cible.Obj;
        // Objectif de quête avec une zone connue : dans la zone (dans, vz = plus haut ou plus bas), ou mètres jusqu'à son bord.
        if (Position != null && RaidEnCours)
        {
            var zone = Guide.Zone(Cible, Position);
            if (zone.Sol) { jc["dans"] = true; if (zone.Vertical != 0) jc["vz"] = zone.Vertical; }
            else if (zone.Bord != null) jc["bord"] = Math.Round(zone.Bord.Value, 1);
        }
        return jc;
    }

    /// <summary>Où tu en es dans tes quêtes pour le mode affiché : statuts, cases cochées, compteurs, endroits passés, clés.</summary>
    static void AjouterQuetes(JsonObject o, bool spt)
    {
        var q = new JsonObject();
        foreach (var kv in QuetesMode()) q[kv.Key] = kv.Value.S;
        o["quetes"] = q;
        var coches = Tableau(CochesDuMode());
        if (spt) foreach (var x in CochesAuto) if (!CochesDuMode().Contains(x)) coches.Add(x);
        o["coches"] = coches;
        // auto = ce que le jeu a validé lui-même (lu dans le profil SPT) ; compteurs = où tu en es (3 sur 5).
        o["auto"] = spt ? Tableau(CochesAuto) : new JsonArray();
        o["arendre"] = spt ? Tableau(ARendre) : new JsonArray();
        var cp = new JsonObject();
        foreach (var kv in CompteursDuMode()) cp[kv.Key] = kv.Value;
        if (spt) foreach (var kv in CompteursAuto) cp[kv.Key] = kv.Value;
        o["compteurs"] = cp;
        o["passes"] = Tableau(Passes);
        // cles = ce que tu as dit pour chaque clé de quête : true = je l'ai, false = je ne l'ai pas.
        var cles = new JsonObject(); foreach (var kv in ClesDuMode()) cles[kv.Key] = kv.Value;
        o["cles"] = cles;
    }

    static JsonObject JsonTrajet()
    {
        var etapes = new JsonArray();
        foreach (var e in Trajet.Etapes)
        {
            var je = new JsonObject { ["type"] = e.Type, ["id"] = e.Id, ["nom"] = e.Nom, ["x"] = Math.Round(e.X, 1), ["y"] = Math.Round(e.Y, 1), ["z"] = Math.Round(e.Z, 1), ["d"] = Math.Round(e.D) };
            if (e.Quete != null) je["quete"] = e.Quete;
            if (!string.IsNullOrEmpty(e.Obj)) je["obj"] = e.Obj;
            if (e.Autres > 0) je["autres"] = e.Autres;
            etapes.Add(je);
        }
        return new JsonObject { ["etapes"] = etapes, ["total"] = Math.Round(Trajet.Total), ["laisses"] = Tableau(Trajet.Laisses) };
    }

    /// <summary>conseil = quelle quête d'abord, quelle carte lancer ; briefing = ce qu'il faut savoir sur la carte du raid ; bilan = tes derniers raids.
    /// Une erreur dans un de ces calculs ne doit pas priver la page du reste : elle est notée au journal.</summary>
    static void AjouterConseils(JsonObject o)
    {
        JsonObject conseil = null;
        try { o["conseil"] = conseil = Conseil.Json(); }
        catch (Exception ex) { o["conseil"] = new JsonObject { ["erreur"] = ex.Message }; Journal.Erreur("conseiller", ex); }
        try
        {
            if ((Chargement || RaidEnCours) && CarteId != null) { var bi = Briefing.Calculer(CarteId, conseil); if (bi != null) o["briefing"] = bi.Json(); }
            var bl = Bilan.Json(); if (bl != null) o["bilan"] = bl;
        }
        catch (Exception ex) { Journal.Erreur("briefing ou bilan", ex); }
    }

    /// <summary>avancee = le pourcentage que le jeu affichait sur ta dernière capture de la liste des quêtes.</summary>
    static JsonObject JsonAvancee(bool spt)
    {
        var av = new JsonObject();
        if (spt || !S.AvanceeMode.TryGetValue(Mode, out var am)) return av;
        foreach (var kv in am)
        {
            var ja = new JsonObject { ["p"] = kv.Value.P, ["t"] = Ms(kv.Value.T) };
            if (!string.IsNullOrEmpty(kv.Value.Aide)) ja["aide"] = kv.Value.Aide;
            av[kv.Key] = ja;
        }
        return av;
    }

    /// <summary>histoire = les chapitres lus sur tes captures de l'onglet Histoire (une photo de ce que le jeu affichait).</summary>
    static JsonArray JsonHistoire(bool spt)
    {
        var hi = new JsonArray();
        if (spt || !S.HistoireMode.TryGetValue(Mode, out var hm)) return hi;
        foreach (var ch in hm.Values.OrderBy(x => x.T))
        {
            var objs = new JsonArray();
            foreach (var ob in ch.Objectifs)
            {
                var jo = new JsonObject { ["t"] = ob.T, ["opt"] = ob.Opt };
                if (ob.Fait != null) jo["fait"] = ob.Fait.Value;
                if (ob.Pct != null) jo["pct"] = ob.Pct.Value;
                if (!string.IsNullOrEmpty(ob.Compte)) jo["compte"] = ob.Compte;
                objs.Add(jo);
            }
            hi.Add(new JsonObject { ["nom"] = ch.Nom, ["statut"] = ch.Statut, ["t"] = Ms(ch.T), ["objectifs"] = objs });
        }
        return hi;
    }

    static JsonObject JsonReglages()
    {
        var c = Program.Cfg;
        return new JsonObject
        {
            ["voix"] = c.Voix, ["bip"] = c.Bip, ["bipSecondes"] = c.BipSecondes, ["telephone"] = c.Telephone,
            ["guide"] = c.Guide, ["camp"] = c.Camp == "scav" ? "scav" : "pmc", ["nettoyer"] = c.Nettoyer,
            ["niveau"] = c.NiveauDuMode(), ["farm"] = c.Farm, ["voixCourtePvp"] = c.VoixCourtePvp,
            ["capturesMaxMo"] = c.CapturesMaxMo, ["capturesDefinitif"] = c.CapturesDefinitif, ["reglerCapture"] = c.ReglerCapture,
            ["toucheDevant"] = c.ToucheDevant ?? "", ["toucheDevantPrise"] = Devant.Prise, ["devantTaille"] = c.DevantTaille ?? "grand",
            // Parmi les touches proposées pour « carte devant le jeu », celles qui servent déjà dans le jeu.
            ["touchesJeu"] = new JsonArray(Devant.Touches.Where(t => ToucheCapture.Prises.Contains(t.Id)).Select(t => (JsonNode)t.Id).ToArray())
        };
    }
}
