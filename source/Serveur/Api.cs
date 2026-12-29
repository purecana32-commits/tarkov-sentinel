using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using QRCoder;

namespace BarakTracker;

/// <summary>
/// Ce que la page peut demander au programme (adresses /api/…), rangé par sujet.
/// Chaque geste est noté dans le journal avec sa provenance (écran du PC ou téléphone).
/// </summary>
public static class Api
{
    public static void Brancher(WebApplication app)
    {
        // Les données du jeu pour la page : grosses (près de 900 Ko) et rarement changées. Elles portent une empreinte :
        // tant qu'elles n'ont pas changé, le programme répond « rien de neuf » et la page reprend la copie qu'elle a déjà.
        app.MapGet("/api/base", (HttpContext ctx) =>
        {
            string json = Donnees.BaseJson, empreinte = Empreinte(json);
            ctx.Response.Headers["Cache-Control"] = "no-cache";
            ctx.Response.Headers["ETag"] = empreinte;
            return ctx.Request.Headers["If-None-Match"] == empreinte ? Results.StatusCode(304) : Json(json);
        });
        app.MapGet("/api/etat", () => Json(Etat.Json()));
        app.MapGet("/api/journal", () => Results.Text(Journal.Dernieres(400), "text/plain; charset=utf-8"));
        app.MapGet("/api/wiki/{id}", async (string id) => Json(await Wiki.Pour(id)));
        // « Tout est prêt ? » : le programme contrôle lui-même ce dont il a besoin (lecture seule).
        app.MapGet("/api/verification", () => Json(Verification.Calculer()));
        // La page signale une erreur d'affichage : elle est gardée dans le journal (30 par lancement au plus).
        app.MapPost("/api/erreur-page", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string texte = Txt(j, "texte");
            if (!string.IsNullOrWhiteSpace(texte) && Interlocked.Increment(ref erreursPage) <= 30)
                Journal.Ecrire("ERREUR (page, " + Qui(ctx) + ") : " + (texte.Length > 400 ? texte.Substring(0, 400) : texte));
            return Results.Ok();
        });
        Guidage(app);
        Quetes(app);
        Balles(app);
        ImagesDuJeu(app);
        Reglages(app);
        Telephone(app);
    }

    // ---------- Outils ----------
    static IResult Json(string s) => Results.Text(s, "application/json", Encoding.UTF8);
    static IResult Json(JsonObject o) => Json(o.ToJsonString());
    static IResult Interdit => Results.StatusCode(403);

    // L'empreinte des données du jeu, calculée une fois par jeu de données (le texte et son empreinte changent ensemble).
    static Tuple<string, string> empreinteBase;
    static string Empreinte(string json)
    {
        var e = empreinteBase;
        if (e == null || !ReferenceEquals(e.Item1, json))
            empreinteBase = e = Tuple.Create(json, "\"" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(json)), 0, 8) + "\"");
        return e.Item2;
    }

    static int erreursPage;

    /// <summary>Lit ce que la page envoie. Une demande trop grosse (plus de 64 Ko) ou mal écrite est ignorée.</summary>
    static async Task<JsonNode> Lire(HttpContext ctx)
    {
        if (ctx.Request.ContentLength > 65536) return new JsonObject();
        try { return await JsonNode.ParseAsync(ctx.Request.Body) ?? new JsonObject(); } catch { return new JsonObject(); }
    }
    static string Txt(JsonNode j, string p) { try { return j?[p]?.GetValue<string>(); } catch { return null; } }
    // Un nombre qui n'en est pas un (infini, démesuré) est refusé : il ne pourrait plus être écrit dans l'état ni dans le fichier.
    static double? Nb(JsonNode j, string p) { try { return j?[p]?.GetValue<double>() is double v && double.IsFinite(v) && Math.Abs(v) < 1e15 ? v : null; } catch { return null; } }
    static bool? Bo(JsonNode j, string p) { try { return j?[p]?.GetValue<bool>(); } catch { return null; } }

    /// <summary>Pour le journal : le geste vient-il de l'écran du PC ou du téléphone ?</summary>
    static string Qui(HttpContext ctx) => Serveur.DepuisLePc(ctx) ? "écran du PC" : "téléphone";

    /// <summary>Après un geste : le guide refait son calcul et toutes les pages reçoivent le nouvel état.</summary>
    static IResult Fait(bool sauver = true)
    {
        Guide.Recalculer();
        Etat.Publier(sauver);
        return Results.Ok();
    }

    // ---------- En raid : cible, endroits passés, bilan ----------
    static void Guidage(WebApplication app)
    {
        // Cible choisie à la main sur la carte (ou enlevée : le guide automatique reprend).
        app.MapPost("/api/cible", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string id = Txt(j, "id"); double? x = Nb(j, "x"), z = Nb(j, "z"), y = Nb(j, "y");
            lock (Etat.Verrou)
            {
                if (id == null || x == null || z == null) Etat.Cible = null;
                else
                {
                    string obj = Txt(j, "obj");
                    if (obj != null && obj.Length > 300) obj = obj.Substring(0, 300);
                    string nom = Txt(j, "nom") ?? "Cible";
                    if (nom.Length > 120) nom = nom.Substring(0, 120);
                    Etat.Cible = new CibleInfo { Type = Txt(j, "type") ?? "point", Id = id, Nom = nom, Obj = obj, X = x.Value, Z = z.Value, Y = y ?? 0, AY = y != null };
                }
                Journal.Ecrire(Qui(ctx) + " : " + (Etat.Cible == null ? "cible enlevée" : "cible choisie : " + Etat.Cible.Nom));
            }
            return Fait(false);
        });

        // « Passer » : le guide automatique laisse cet endroit de côté jusqu'à la fin du raid.
        app.MapPost("/api/passer", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            bool oublier = Bo(j, "oublier") == true; string voulu = Txt(j, "id");
            lock (Etat.Verrou)
            {
                var c = Etat.Cible;
                // La page dit quel endroit elle passe. Si le guide est déjà au suivant (double appui, ou le même bouton touché
                // sur le PC et sur le téléphone), on ne passe pas le suivant par erreur.
                if (!oublier && voulu != null && (c == null || c.Id != voulu))
                {
                    Journal.Ecrire(Qui(ctx) + " : endroit passé deux fois, le deuxième appui est ignoré");
                    return Results.Ok();
                }
                if (oublier) Etat.Passes.Clear();
                else if (c != null && (c.Type == "butin" || c.Type == "cle")) { Etat.Passes.Add(c.Id); if (!c.Auto) Etat.Cible = null; }   // « Fouillé » / « Pas là »
                else if (c != null && c.Auto && c.Type == "quete") Etat.Passes.Add(c.Id + "|" + Math.Round(c.X) + "|" + Math.Round(c.Z));
                Journal.Ecrire(Qui(ctx) + " : " + (oublier ? "endroits passés oubliés" : "endroit passé : " + (c?.Nom ?? "?")));
            }
            return Fait(false);
        });

        // Ta liste de sorties de ce raid, dite à la main (si la capture de la liste du jeu n'a pas pu être lue) :
        // { id, dans } ajoute ou retire une sortie ; { oublier: true } efface la liste.
        app.MapPost("/api/sorties", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            bool oublier = Bo(j, "oublier") == true; string id = Txt(j, "id"); bool? dans = Bo(j, "dans");
            lock (Etat.Verrou)
            {
                if (!Etat.RaidEnCours) return Results.StatusCode(409);
                if (oublier) { Etat.Sorties = null; Journal.Ecrire(Qui(ctx) + " : liste des sorties oubliée"); }
                else
                {
                    if (id == null || dans == null) return Results.BadRequest();
                    var s = Donnees.Cartes.TryGetValue(Etat.CarteId ?? "", out var carte) ? carte.Sorties.FirstOrDefault(x => x.Id == id) : null;
                    if (s == null) return Results.NotFound();
                    var avant = Etat.Sorties;
                    var ids = new List<string>(avant?.Ids ?? new()); var doute = new List<string>(avant?.Doute ?? new());
                    ids.Remove(id); doute.Remove(id);
                    if (dans.Value) ids.Add(id);
                    Etat.Sorties = ids.Count == 0 ? null : new ListeSorties { T = DateTime.Now, Main = true, Ids = ids, Doute = doute };
                    Journal.Ecrire(Qui(ctx) + " : sortie " + s.Nom + (dans.Value ? " ajoutée à ta liste de ce raid" : " retirée de ta liste de ce raid"));
                }
            }
            return Fait();
        });

        // Pour les essais seulement (programme lancé avec --sans-navigateur) : on donne des lignes de texte comme si elles
        // venaient d'une capture, et le programme répond ce qu'il y reconnaît. Rien n'est changé.
        if (Program.Test) app.MapPost("/api/essai/sorties", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            if (!Donnees.Cartes.TryGetValue(Txt(j, "carte") ?? "", out var carte)) return Results.NotFound();
            var lignes = new List<LigneOcr>();
            JsonArray recues = null;
            try { recues = j?["lignes"] as JsonArray; } catch { }
            foreach (var l in recues ?? new JsonArray())
                lignes.Add(new LigneOcr { T = Txt(l, "t") ?? "", X1 = Nb(l, "x1") ?? 0, X2 = Nb(l, "x2") ?? 0, Y1 = Nb(l, "y1") ?? 0, Y2 = Nb(l, "y2") ?? 0 });
            var v = LecteurSorties.Reperer(lignes, (int)(Nb(j, "w") ?? 2560), (int)(Nb(j, "h") ?? 1440), carte);
            var tab = new JsonArray();
            foreach (var l in v.Lignes)
                tab.Add(new JsonObject { ["texte"] = l.Texte, ["nom"] = l.Nom, ["ids"] = Js.Liste(l.Ids), ["doute"] = l.Doute, ["etiquette"] = l.Etiquette, ["ecart"] = l.Ecart });
            return Json(new JsonObject { ["vue"] = v.Vue, ["etiquettes"] = v.Etiquettes, ["horloge"] = v.Horloge, ["lignes"] = tab });
        });

        // Bilan du raid : ta réponse à « tu es sorti vivant ? ».
        app.MapPost("/api/bilan", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            if (Nb(j, "debut") is not double ms || Bo(j, "vivant") is not bool vivant) return Results.BadRequest();
            return Bilan.Repondre((long)ms, vivant, Qui(ctx)) ? Fait() : Results.NotFound();
        });
    }

    // ---------- Quêtes : cases, compteurs, clés, statut, mode de jeu ----------
    static void Quetes(WebApplication app)
    {
        app.MapPost("/api/cocher", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string id = Txt(j, "id"); bool fait = Bo(j, "fait") ?? true;
            if (id == null || id.Length > 64) return Results.BadRequest();
            lock (Etat.Verrou)
            {
                if (fait) Etat.CochesDuMode().Add(id); else Etat.CochesDuMode().Remove(id);
                Etat.OublierAvancee(id);
                Journal.Ecrire(Qui(ctx) + " : " + (fait ? "coché" : "décoché") + " : " + Journal.NomObjectif(id));
                // Tu as coché l'objectif vers lequel tu avais demandé à aller : la cible n'a plus lieu d'être.
                if (fait && Etat.Cible != null && Etat.Cible.Type == "quete" && Etat.Cible.Id == id) Etat.Cible = null;
            }
            return Fait();
        });

        // Compteur tenu à la main (exemple : 2 scavs tués sur 5). Arrivé au bout, l'objectif se coche.
        app.MapPost("/api/compteur", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string id = Txt(j, "id"); double? n = Nb(j, "n");
            if (id == null || n == null || !Donnees.Objectifs.TryGetValue(id, out var obj)) return Results.BadRequest();
            int v = (int)Math.Clamp(n.Value, 0, Math.Max(1, obj.Nb));
            lock (Etat.Verrou)
            {
                if (v == 0) Etat.CompteursDuMode().Remove(id); else Etat.CompteursDuMode()[id] = v;
                if (obj.Nb > 1 && v >= obj.Nb) Etat.CochesDuMode().Add(id); else Etat.CochesDuMode().Remove(id);
                Etat.OublierAvancee(id);
                Journal.Ecrire(Qui(ctx) + " : compteur " + v + "/" + obj.Nb + " : " + Journal.NomObjectif(id));
            }
            return Fait();
        });

        // Clé de quête : « je l'ai » (a = true), « je ne l'ai pas » (false), ou plus rien de dit (a absent).
        // Le programme ne voit pas ton inventaire : c'est toi qui le dis.
        app.MapPost("/api/cle", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string id = Txt(j, "id"); bool? a = Bo(j, "a");
            if (id == null || !Donnees.Cles.TryGetValue(id, out var cle)) return Results.BadRequest();
            lock (Etat.Verrou)
            {
                var d = Etat.ClesDuMode();
                if (a == null) d.Remove(id); else d[id] = a.Value;
                Journal.Ecrire(Qui(ctx) + " : clé « " + cle.Nom + " » : " + (a == null ? "plus rien de dit" : a.Value ? "je l'ai" : "je ne l'ai pas"));
                var c = Etat.Cible;
                // Tu l'as : plus besoin d'aller la chercher. Tu ne l'as pas : plus la peine d'aller devant la porte.
                if (c != null && c.Type == "cle" && a == true && (c.Id ?? "").StartsWith("k|" + id + "|", StringComparison.Ordinal)) Etat.Cible = null;
                if (c != null && c.Type == "quete" && a == false && Donnees.Objectifs.TryGetValue(c.Id ?? "", out var oc) && Etat.StatutCles(oc) < 0) Etat.Cible = null;
            }
            return Fait();
        });

        // Quête ajoutée, finie ou retirée à la main.
        app.MapPost("/api/quete", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string id = Txt(j, "id"), statut = Txt(j, "statut");
            if (id == null || !Donnees.Quetes.TryGetValue(id, out var quete)) return Results.BadRequest();
            if (statut != "active" && statut != "finie") statut = "retiree";
            lock (Etat.Verrou)
            {
                Etat.QuetesMode()[id] = new QStat { S = statut, T = DateTime.Now, M = true };
                Journal.Ecrire(Qui(ctx) + " : quête " + quete.Nom + " -> " + statut);
            }
            var r = Fait();
            if (statut == "active") Wiki.Prechauffer();
            return r;
        });

        // Retirer de l'écran un chapitre de l'histoire lu sur une capture.
        app.MapPost("/api/histoire", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string nom = Txt(j, "oublier");
            if (nom == null || nom.Length > 200) return Results.BadRequest();
            lock (Etat.Verrou) { if (Etat.S.HistoireMode.TryGetValue(Etat.Mode, out var hm)) hm.Remove(Lecteur.Norm(nom)); }
            Etat.Publier(true);
            return Results.Ok();
        });

        // Mode de jeu affiché : automatique (d'après le jeu), PvE ou PvP. Chaque mode a ses quêtes, ses cases et son niveau. Pas pendant un raid.
        app.MapPost("/api/mode", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            string m = Txt(j, "mode") ?? "";
            if (m == "auto") m = "";
            if (m != "" && m != "Pve" && m != "Regular" && m != "PvpSeason") return Results.BadRequest();
            lock (Etat.Verrou)
            {
                if (Etat.RaidEnCours || Etat.Chargement) return Results.StatusCode(409);
                Program.Cfg.ModeChoisi = m; Program.Cfg.ModeChoisiT = DateTime.Now;
                string voulu = m != "" ? m : Etat.ModeJeu;
                if (voulu != Etat.Mode) { Etat.Mode = voulu; Etat.Cible = null; Etat.Trajet = null; }
                Journal.Ecrire(Qui(ctx) + " : mode " + (m == "" ? "automatique (le jeu dit " + Etat.NomMode(Etat.ModeJeu) + ")" : "choisi à la main : " + Etat.NomMode(m)));
            }
            Program.Cfg.Sauver();
            return Fait();
        });

        // Nouveau wipe : le mode affiché repart de zéro (quêtes, cases, compteurs, clés, niveau 1). Depuis le PC seulement.
        app.MapPost("/api/nouveau-wipe", async (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            var j = await Lire(ctx);
            DateTime t = DateTime.Now;
            // « depuis » : une date d'après 2001 et pas dans le futur ; tout le reste veut dire « maintenant ».
            if (Nb(j, "depuis") is double ms && ms > 1e12 && ms < 1e14)
                try { var d = DateTimeOffset.FromUnixTimeMilliseconds((long)ms).LocalDateTime; if (d < t) t = d; } catch { }
            lock (Etat.Verrou)
            {
                if (Etat.RaidEnCours || Etat.Chargement) return Results.StatusCode(409);   // pas pendant un raid
                if (!Etat.RemiseAZero(Etat.Mode, t, complet: true, "demandé sur l'" + Qui(ctx))) return Results.Ok();
                // La cible du guide appartenait à l'ancien personnage.
                if (Etat.Cible != null && (Etat.Cible.Type == "quete" || Etat.Cible.Type == "cle")) Etat.Cible = null;
            }
            return Fait();
        });
    }

    // ---------- Balles : quoi acheter, niveau de tes marchands, ton arme ----------
    static void Balles(WebApplication app)
    {
        app.MapGet("/api/balles", () => { lock (Etat.Verrou) return Json(ConseilBalles.Json()); });

        // Le niveau d'un marchand : le programme ne peut pas le voir, c'est toi qui le dis (0 = pas encore ouvert).
        app.MapPost("/api/marchand", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            if (Nb(j, "niveau") is not double n || !ConseilBalles.ReglerMarchand(Txt(j, "id"), (int)Math.Clamp(n, 0, 4), Qui(ctx))) return Results.BadRequest();
            return Fait(false);
        });

        // Ton arme du moment (id absent = plus d'arme choisie) : le conseil de balles se cale dessus.
        app.MapPost("/api/mon-arme", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx);
            return ConseilBalles.ChoisirArme(Txt(j, "id"), Qui(ctx)) ? Fait(false) : Results.BadRequest();
        });

        // Télécharger les offres des marchands à jour (il faut Internet) : depuis le PC seulement.
        app.MapPost("/api/maj-balles", async (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            try
            {
                var b = await Donnees.MettreAJourBalles();
                Journal.Ecrire(Qui(ctx) + " : offres des marchands mises à jour : " + b.Balles.Count + " balles, " + b.Balles.Sum(x => x.Offres.Count) + " offres, "
                    + b.Balles.Sum(x => x.Trocs.Count) + " trocs, " + b.Armes.Count + " armes");
                Etat.Publier();
                return Json(new JsonObject { ["ok"] = true, ["balles"] = b.Balles.Count });
            }
            catch (Exception ex)
            {
                Journal.Erreur("mise à jour des balles", ex);
                return Json(new JsonObject { ["ok"] = false, ["erreur"] = ex.Message });
            }
        });
    }

    // ---------- Captures d'écran du jeu : compter, effacer, relire ----------
    static void ImagesDuJeu(WebApplication app)
    {
        app.MapGet("/api/captures", () =>
        {
            var (positions, menus, octets) = Captures.Compter();
            // sat = les images de la vue satellite gardées sur ce PC (rien à voir avec les captures : elles ne sont jamais effacées toutes seules).
            var (images, octetsSat) = ImagesSat.Compter();
            return Json(new JsonObject
            {
                ["n"] = positions + menus, ["menus"] = menus, ["mo"] = Math.Round(octets / 1048576.0, 1),
                ["sat"] = new JsonObject { ["n"] = images, ["mo"] = Math.Round(octetsSat / 1048576.0, 1) }
            });
        });

        // Effacer maintenant toutes les captures du jeu qui restent (depuis le PC seulement).
        app.MapPost("/api/nettoyer", (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            var (n, octets) = Captures.ToutJeter();
            Etat.Publier();
            return Json(new JsonObject { ["n"] = n, ["mo"] = Math.Round(octets / 1048576.0, 1), ["pourDeBon"] = Program.Cfg.CapturesDefinitif });
        });

        // Relire les captures faites dans les menus (liste des quêtes, chapitre de l'histoire) : depuis le PC seulement.
        app.MapPost("/api/relire", (HttpContext ctx) =>
            Serveur.DepuisLePc(ctx) ? Json(new JsonObject { ["n"] = Lecteur.Relire() }) : Interdit);
    }

    // ---------- Réglages et données ----------
    static void Reglages(WebApplication app)
    {
        app.MapPost("/api/reglages", async (HttpContext ctx) =>
        {
            var j = await Lire(ctx); var cfg = Program.Cfg;
            if (Bo(j, "voix") is bool v) cfg.Voix = v;
            if (Bo(j, "bip") is bool bi) cfg.Bip = bi;
            if (Nb(j, "bipSecondes") is double bs) cfg.BipSecondes = (int)Math.Clamp(bs, 20, 300);
            if (Bo(j, "voixCourtePvp") is bool vc) cfg.VoixCourtePvp = vc;
            if (Txt(j, "camp") is string ca) cfg.Camp = ca == "scav" ? "scav" : "pmc";
            if (Bo(j, "guide") is bool gu)
            {
                cfg.Guide = gu;
                if (!gu) lock (Etat.Verrou) { if (Etat.Cible != null && Etat.Cible.Auto) Etat.Cible = null; }
            }
            if (Bo(j, "farm") is bool fa)
            {
                cfg.Farm = fa;
                Journal.Ecrire(Qui(ctx) + " : mode farm " + (fa ? "activé" : "coupé"));
                // On coupe le mode farm : la cible « butin » choisie par le guide s'en va.
                if (!fa) lock (Etat.Verrou) { if (Etat.Cible != null && Etat.Cible.Type == "butin") Etat.Cible = null; }
            }
            if (Nb(j, "niveau") is double nv)
                lock (Etat.Verrou)
                {
                    int n = (int)Math.Clamp(nv, 0, 79);
                    cfg.Niveaux ??= new(); cfg.Niveaux[Etat.Mode] = n;
                    if (!Etat.Pvp) cfg.Niveau = n;
                }
            ReglagesCaptures(ctx, j);
            ReglagesDevant(ctx, j);
            ReglagesCaptureAuto(ctx, j);
            cfg.Sauver();
            if (Bo(j, "essai") == true) Voix.Dire("Tarkov Sentinel est prêt. Bonne chance.");
            return Fait(false);
        });

        // Même effet que la touche « carte devant le jeu » : la carte passe devant, ou retourne à sa place. Depuis le PC seulement.
        app.MapPost("/api/devant", (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            Devant.Demander();
            return Results.Ok();
        });

        // Quitter Tarkov Sentinel proprement (même effet que « Quitter » dans le menu de l'icône). Depuis le PC seulement.
        app.MapPost("/api/quitter", (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            Sante.Raison = "tu as choisi « Quitter » dans les réglages";
            _ = Task.Run(async () => { await Task.Delay(300); Etat.SauverMaintenant(); Tray.Quitter(); });
            return Results.Ok();
        });

        // Télécharger les données à jour (quêtes, cartes) : depuis le PC seulement.
        app.MapPost("/api/maj-donnees", async (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            try { string d = await Donnees.MettreAJour(); Etat.Publier(); return Json(new JsonObject { ["ok"] = true, ["date"] = d }); }
            catch (Exception ex) { return Json(new JsonObject { ["ok"] = false, ["erreur"] = ex.Message }); }
        });
    }

    /// <summary>Ménage des captures. Tout ce qui décide d'effacer des fichiers se règle depuis le PC, pas depuis le téléphone.</summary>
    static void ReglagesCaptures(HttpContext ctx, JsonNode j)
    {
        var cfg = Program.Cfg;
        bool? nettoyer = Bo(j, "nettoyer"), pourDeBon = Bo(j, "capturesDefinitif"); double? max = Nb(j, "capturesMaxMo");
        if (nettoyer == null && pourDeBon == null && max == null) return;
        if (!Serveur.DepuisLePc(ctx)) return;
        if (nettoyer is bool ne) cfg.Nettoyer = ne;
        if (max is double mo) cfg.CapturesMaxMo = mo <= 0 ? 0 : (int)Math.Clamp(mo, 100, 100000);
        if (pourDeBon is bool pb) cfg.CapturesDefinitif = pb;
        Journal.Ecrire(Qui(ctx) + " : captures : ménage automatique " + (cfg.Nettoyer ? "activé" : "coupé")
            + ", limite " + (cfg.CapturesMaxMo > 0 ? Captures.TexteTaille(cfg.CapturesMaxMo * 1048576L) : "aucune")
            + ", " + (cfg.CapturesDefinitif ? "effacées pour de bon" : "mises à la corbeille de Windows"));
        // Le nouveau réglage s'applique tout de suite, sans attendre la prochaine capture.
        Task.Run(() => { try { if (Captures.Menage().n + Captures.Limiter().n > 0) Etat.Publier(); } catch { } });
    }

    /// <summary>La touche « carte devant le jeu » et la place de la carte : cela concerne l'écran du PC, donc se règle sur le PC.</summary>
    static void ReglagesDevant(HttpContext ctx, JsonNode j)
    {
        string touche = Txt(j, "toucheDevant"), taille = Txt(j, "devantTaille");
        if ((touche == null && taille == null) || !Serveur.DepuisLePc(ctx)) return;
        var cfg = Program.Cfg;
        if (taille is "grand" or "moyen" or "petit") cfg.DevantTaille = taille;
        if (touche != null && (touche == "" || Devant.Connue(touche))) { cfg.ToucheDevant = touche; Devant.Regler(); }
    }

    /// <summary>« Régler la touche de capture tout seul » : c'est la seule écriture côté jeu, donc elle se décide sur le PC.</summary>
    static void ReglagesCaptureAuto(HttpContext ctx, JsonNode j)
    {
        if (Bo(j, "reglerCapture") is not bool b || !Serveur.DepuisLePc(ctx)) return;
        Program.Cfg.ReglerCapture = b;
        Journal.Ecrire(Qui(ctx) + " : régler la touche de capture tout seul : " + (b ? "activé" : "coupé"));
        if (b) Task.Run(() => { try { ToucheCapture.ReglerToutSeul(); } catch { } });
    }

    // ---------- Vue téléphone ----------
    static void Telephone(WebApplication app)
    {
        app.MapGet("/api/telephone", () =>
        {
            string ip = Serveur.IpLocale();
            return Json(new JsonObject { ["actif"] = Program.Cfg.Telephone, ["ip"] = ip, ["url"] = ip == null ? null : "http://" + ip + ":" + Program.Port + "/" });
        });

        // Le QR code contient la clé : il n'est montré que sur l'écran du PC.
        app.MapGet("/api/qr", (HttpContext ctx) =>
        {
            string ip = Serveur.IpLocale();
            if (ip == null || !Serveur.DepuisLePc(ctx)) return Results.NotFound();
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode("http://" + ip + ":" + Program.Port + "/?cle=" + Program.Cfg.Cle, QRCodeGenerator.ECCLevel.M);
            return Results.File(new PngByteQRCode(data).GetGraphic(9), "image/png");
        });

        // Activer ou couper la vue téléphone : le programme redémarre pour écouter (ou non) le réseau de la maison.
        app.MapPost("/api/telephone", async (HttpContext ctx) =>
        {
            if (!Serveur.DepuisLePc(ctx)) return Interdit;
            var j = await Lire(ctx);
            bool actif = Bo(j, "actif") ?? false;
            if (actif == Program.Cfg.Telephone) return Results.Ok();
            Program.Cfg.Telephone = actif; Program.Cfg.Sauver();
            _ = Task.Run(async () => { await Task.Delay(400); Program.Redemarrer(); });
            return Results.Ok();
        });
    }
}
