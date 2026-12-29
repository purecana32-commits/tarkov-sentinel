using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BarakTracker;

/// <summary>Les pages ouvertes (écran du PC, téléphone) : chacune reçoit le nouvel état dès qu'il change.</summary>
public static class Flux
{
    static readonly List<Channel<string>> clients = new();

    public static Channel<string> Ajouter()
    {
        // Une page lente ne retient personne, et seul le dernier état compte : on ne lui garde que celui-là.
        var c = Channel.CreateBounded<string>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (clients) clients.Add(c);
        return c;
    }
    public static void Retirer(Channel<string> c) { lock (clients) clients.Remove(c); }
    public static bool Personne { get { lock (clients) return clients.Count == 0; } }
    public static void Diffuser(string s) { lock (clients) foreach (var c in clients) c.Writer.TryWrite(s); }
}

/// <summary>
/// Le petit serveur web du programme : il sert la page (carte, quêtes) et répond à ses demandes.
/// Par défaut il n'écoute que ce PC. Avec la vue téléphone, il répond aussi au réseau de la maison, et seulement
/// à qui a la clé du QR code.
/// </summary>
public static class Serveur
{
    static WebApplication app;

    public static void Demarrer()
    {
        // La page s'ouvre à l'adresse « localhost », que les navigateurs essaient d'abord en IPv6 : si le programme n'y écoute
        // pas, la première ouverture attend pour rien. On écoute donc aussi là (toujours ce PC seulement). Si ce PC n'a pas
        // d'IPv6, ou si l'adresse est prise : on écoute comme avant, en IPv4 seul.
        try { Lancer(true); }
        catch { Arreter(); app = null; Lancer(false); }
    }

    static void Lancer(bool avecIpv6)
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, WebRootPath = Path.Combine(AppContext.BaseDirectory, "web") });
        b.Logging.ClearProviders();
        var adresses = new List<string> { (Program.Cfg.Telephone ? "http://0.0.0.0:" : "http://127.0.0.1:") + Program.Port };
        if (avecIpv6) adresses.Add("http://[::1]:" + Program.Port);
        b.WebHost.UseUrls(adresses.ToArray());
        // La page n'envoie que de petites demandes : tout ce qui dépasse 256 Ko est refusé d'office.
        b.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 262144);
        // La page, ses textes et les données du jeu partent compressés (4 à 7 fois plus petits) : le téléphone les reçoit
        // plus vite par le Wi-Fi. Les images (déjà compressées) et le flux d'état en direct ne sont pas touchés.
        b.Services.AddResponseCompression(o => o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[] { "image/svg+xml" }));
        b.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Optimal);
        b.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Optimal);
        app = b.Build();
        app.Use(Garde);
        app.UseResponseCompression();
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers["Cache-Control"] = "no-cache" });
        app.MapGet("/api/flux", EnvoyerFlux);
        app.MapGet("/cartes/{nom}", (string nom) =>
        {
            if (!Regex.IsMatch(nom ?? "", "^[A-Za-z0-9_-]+\\.svg$")) return Results.NotFound();
            string f = Path.Combine(Program.DossierDonnees, "cartes", nom);
            return File.Exists(f) ? Results.File(f, "image/svg+xml") : Results.NotFound();
        });
        // Les images de la vue satellite : gardées sur ce PC, cherchées chez tarkov.dev la première fois seulement.
        app.MapGet("/sat/{cle}/{z:int}/{x:int}/{fichier}", (string cle, int z, int x, string fichier, HttpContext ctx) => ImagesSat.Servir(cle, z, x, fichier, ctx));
        Api.Brancher(app);
        app.StartAsync().GetAwaiter().GetResult();
    }

    public static void Arreter() { try { app?.StopAsync().Wait(2000); } catch { } }

    // ---------- Qui a le droit de parler au programme ----------
    static IPAddress Adresse(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        return ip != null && ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
    }

    /// <summary>La demande vient-elle de ce PC (et pas du téléphone) ? Les gestes qui effacent ou règlent le PC l'exigent.</summary>
    public static bool DepuisLePc(HttpContext ctx)
    {
        try { var ip = Adresse(ctx); return ip != null && IPAddress.IsLoopback(ip); }
        catch { return false; }
    }

    static bool EstPrive(IPAddress ip)
    {
        var o = ip.GetAddressBytes();
        if (o.Length != 4) return false;
        return o[0] == 10 || (o[0] == 172 && o[1] >= 16 && o[1] <= 31) || (o[0] == 192 && o[1] == 168) || (o[0] == 169 && o[1] == 254);
    }

    static async Task Garde(HttpContext ctx, RequestDelegate suite)
    {
        // Refuse les pages web extérieures qui essaieraient de parler à Tarkov Sentinel.
        string hote = ctx.Request.Host.Host ?? "";
        bool hoteOk = hote == "localhost" || IPAddress.TryParse(hote, out _);
        string origine = ctx.Request.Headers["Origin"];
        if (hoteOk && !string.IsNullOrEmpty(origine))
            hoteOk = Uri.TryCreate(origine, UriKind.Absolute, out var uo) && uo.Host == hote && uo.Port == (ctx.Request.Host.Port ?? 80);
        // Une image ou un script posé dans la page d'un autre site n'envoie pas d'« Origin », mais le navigateur dit quand même
        // que la demande vient d'ailleurs : refusée aussi. Seul un lien suivi par toi vers la page (une navigation) passe.
        string dOu = ctx.Request.Headers["Sec-Fetch-Site"];
        if (hoteOk && dOu == "cross-site" && !(ctx.Request.Headers["Sec-Fetch-Mode"] == "navigate" && ctx.Request.Headers["Sec-Fetch-Dest"] == "document")) hoteOk = false;
        if (!hoteOk) { ctx.Response.StatusCode = 403; return; }
        // La page ne s'affiche jamais à l'intérieur d'un autre site, et un fichier est toujours servi sous son vrai type.
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Response.Headers["X-Frame-Options"] = "DENY";

        // Téléphone : seulement le réseau de la maison, et seulement avec la clé du QR code.
        var ip = Adresse(ctx);
        if (ip != null && !IPAddress.IsLoopback(ip))
        {
            bool ok = EstPrive(ip);
            if (ok)
            {
                string cle = ctx.Request.Query["cle"];
                if (!string.IsNullOrEmpty(cle) && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(cle), Encoding.UTF8.GetBytes(Program.Cfg.Cle)))
                    ctx.Response.Cookies.Append("bt", Program.Cfg.Cle, new CookieOptions { MaxAge = TimeSpan.FromDays(60), HttpOnly = true, SameSite = SameSiteMode.Lax });
                else if (ctx.Request.Cookies["bt"] != Program.Cfg.Cle) ok = false;
            }
            if (!ok)
            {
                ctx.Response.StatusCode = 403;
                ctx.Response.ContentType = "text/html; charset=utf-8";
                await ctx.Response.WriteAsync("<meta name=viewport content='width=device-width'><body style='font-family:sans-serif;background:#14181d;color:#eee;padding:2em'><h2>Tarkov Sentinel</h2><p>Scanne le QR code affiché sur le PC (bouton Téléphone).</p>");
                return;
            }
        }
        await suite(ctx);
    }

    /// <summary>L'adresse de ce PC sur le réseau de la maison (pour le QR code du téléphone).</summary>
    public static string IpLocale()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var p = ni.GetIPProperties();
                if (!p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                foreach (var a in p.UnicastAddresses) if (a.Address.AddressFamily == AddressFamily.InterNetwork) return a.Address.ToString();
            }
        }
        catch { }
        return null;
    }

    // ---------- Le flux d'état vers les pages ----------
    static async Task EnvoyerFlux(HttpContext ctx)
    {
        ctx.Response.Headers["Content-Type"] = "text/event-stream";
        ctx.Response.Headers["Cache-Control"] = "no-cache";
        ctx.Response.Headers["X-Accel-Buffering"] = "no";
        var ch = Flux.Ajouter();
        try
        {
            await ctx.Response.WriteAsync("data: " + Etat.Json() + "\n\n");
            await ctx.Response.Body.FlushAsync();
            while (!ctx.RequestAborted.IsCancellationRequested)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
                cts.CancelAfter(15000);
                try
                {
                    if (!await ch.Reader.WaitToReadAsync(cts.Token)) break;
                    while (ch.Reader.TryRead(out var s)) await ctx.Response.WriteAsync("data: " + s + "\n\n");
                }
                catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
                {
                    // Rien à dire depuis 15 secondes : un petit signe. Il garde la liaison ouverte, et la page sait ainsi que
                    // le programme est toujours là (sans signe pendant 40 secondes, elle rouvre la liaison toute seule).
                    await ctx.Response.WriteAsync("event: ping\ndata: 1\n\n");
                }
                await ctx.Response.Body.FlushAsync();
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally { Flux.Retirer(ch); }
    }
}
