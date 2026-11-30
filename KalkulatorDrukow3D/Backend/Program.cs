using System.Net;
using System.Net.Mail;
using System.Net.Security;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAuthentication("Kalkulator").AddBearerToken("Kalkulator", options =>
    options.BearerTokenExpiration = TimeSpan.FromHours(8));
builder.Services.AddAuthorization();

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Kalkulator3D");
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    Directory.CreateDirectory(keysPath);
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddHttpClient(Sklep.ClientStandard, client =>
    {
        client.Timeout = TimeSpan.FromSeconds(15);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("KalkulatorDrukow3D/1.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });
builder.Services.AddHttpClient(Sklep.ClientDevLoopback, client =>
    {
        client.Timeout = TimeSpan.FromSeconds(15);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("KalkulatorDrukow3D/1.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() =>
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        if (builder.Environment.IsDevelopment())
        {
            handler.ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
                errors == SslPolicyErrors.None || request.RequestUri?.IsLoopback == true;
        }
        return handler;
    });

var forwardedEnabled = builder.Configuration.GetValue<bool>("ForwardedHeaders:Enabled");
if (forwardedEnabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").GetChildren())
        {
            if (IPAddress.TryParse(proxy.Value, out var ip))
                options.KnownProxies.Add(ip);
        }
        foreach (var network in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(network.Value) && System.Net.IPNetwork.TryParse(network.Value, out var parsed))
                options.KnownIPNetworks.Add(parsed);
        }
    });
}

builder.Services.AddSingleton<PasswordHasher<Konto>>();
builder.Services.AddSingleton<KompatybilnoscService>();
builder.Services.AddSingleton<Baza>();
builder.Services.AddSingleton<Sklep>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("logowanie", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (forwardedEnabled)
    app.UseForwardedHeaders();
app.UseExceptionHandler(error => error.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { message = "Wystąpił błąd serwera kalkulatora." });
}));
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
var accounts = app.MapGroup("/api/account").RequireRateLimiting("logowanie");
accounts.MapPost("/register", async (Rejestracja input, Baza db, Sklep shop, IDataProtectionProvider protection,
    PasswordHasher<Konto> hasher, CancellationToken ct) =>
{
    var email = input.Email?.Trim().ToLowerInvariant();
    var shopLogin = input.ShopEmail?.Trim();
    if (!EmailPoprawny(email) || !EmailPoprawny(shopLogin) ||
        input.Password is not { Length: >= 12 and <= 128 } ||
        input.ShopPassword is not { Length: >= 1 and <= 256 })
        return Blad(400, "Podaj poprawne e-maile, hasło konta kalkulatora (12–128 znaków) i hasło sklepu.");
    var url = shop.DozwolonyAdres(input.ShopUrl ?? "");
    if (url is null)
        return Blad(400, "Wpisz dozwolony adres HTTPS sklepu. Adres lokalny to https://localhost:7109/.");

    try
    {
        var sesja = await shop.ZalogujAsync(url, shopLogin!, input.ShopPassword, ct);
        await Sklep.PotwierdzOdczytAsync(sesja, ct);
        var konto = new Konto(Guid.NewGuid().ToString(), email!, "", url, shopLogin!,
            protection.CreateProtector("ShopPassword.v1").Protect(input.ShopPassword));
        await db.DodajKontoAsync(konto with { HasloHash = hasher.HashPassword(konto, input.Password) }, ct);
        return Results.Created("/api/account/me", (object?)null);
    }
    catch (MySqlException ex) when (ex.Number == 1062) { return Blad(409, "Konto z tym adresem e-mail już istnieje."); }
    catch (BladSklepu ex) { return Blad(400, ex.Message); }
    catch (Exception ex) when (BladPolaczenia(ex, ct)) { return Blad(502, "Nie można zweryfikować połączenia ze sklepem."); }
});

accounts.MapPost("/login", async (Logowanie input, Baza db, PasswordHasher<Konto> hasher, CancellationToken ct) =>
{
    var email = input.Email?.Trim().ToLowerInvariant();
    if (!EmailPoprawny(email) || input.Password is not { Length: >= 1 and <= 128 })
        return Blad(401, "Nieprawidłowy e-mail lub hasło.");
    var konto = await db.KontoAsync(email!, true, ct);
    if (konto is null || hasher.VerifyHashedPassword(konto, konto.HasloHash, input.Password) == PasswordVerificationResult.Failed)
        return Blad(401, "Nieprawidłowy e-mail lub hasło.");
    var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, konto.Id)], "Kalkulator");
    return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: "Kalkulator");
});

var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/account/me", async (ClaimsPrincipal user, Baza db, CancellationToken ct) =>
{
    var konto = await db.KontoAsync(Id(user), false, ct);
    return konto is null ? Results.Unauthorized() :
        Results.Ok(new { konto.Id, konto.Email, konto.SklepUrl, konto.SklepLogin });
});
api.MapPut("/account/shop", async (KonfiguracjaSklepu input, ClaimsPrincipal user, Baza db, Sklep shop,
    IDataProtectionProvider protection, CancellationToken ct) =>
{
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    var login = input.ShopEmail?.Trim();
    var url = shop.DozwolonyAdres(input.ShopUrl ?? "");
    if (url is null || !EmailPoprawny(login) || input.ShopPassword is not { Length: >= 1 and <= 256 })
        return Blad(400, "Podaj dozwolony adres HTTPS oraz e-mail i hasło administratora sklepu.");
    try
    {
        var sesja = await shop.ZalogujAsync(url, login!, input.ShopPassword, ct);
        await Sklep.PotwierdzOdczytAsync(sesja, ct);
        var secret = protection.CreateProtector("ShopPassword.v1").Protect(input.ShopPassword);
        await db.ZapiszSklepAsync(konto.Id, url, login!, secret, ct);
        return Results.Ok(new { konto.Id, konto.Email, SklepUrl = url, SklepLogin = login });
    }
    catch (BladSklepu ex) { return Blad(400, ex.Message); }
    catch (Exception ex) when (BladPolaczenia(ex, ct)) { return Blad(502, "Nie można zweryfikować połączenia ze sklepem."); }
});
api.MapGet("/printers", async (ClaimsPrincipal user, Baza db, CancellationToken ct) =>
    Results.Ok(await db.DrukarkiAsync(Id(user), ct)));
api.MapPut("/printers/{id:guid}", (Guid id, Drukarka d, ClaimsPrincipal user, Baza db, CancellationToken ct) =>
    ZapiszDrukarke(id, d, false, user, db, ct));
api.MapPost("/printers/import", (Drukarka d, ClaimsPrincipal user, Baza db, CancellationToken ct) =>
    ZapiszDrukarke(d.Id, d, true, user, db, ct));
api.MapDelete("/printers/{id:guid}", async (Guid id, ClaimsPrincipal user, Baza db, CancellationToken ct) =>
{
    await db.UsunDrukarkeAsync(Id(user), id, ct);
    return Results.NoContent();
});
api.MapGet("/orders", (ClaimsPrincipal user, Baza db, Sklep shop, IDataProtectionProvider protection, CancellationToken ct) =>
    PrzekazDoSklepu(user, db, shop, protection, HttpMethod.Get, "api/admin/orders", null, ct));
api.MapPatch("/orders/{id:int}/status", (int id, StatusZamowienia input, ClaimsPrincipal user, Baza db,
    Sklep shop, IDataProtectionProvider protection, CancellationToken ct) =>
    id <= 0 || input.Status is not ("Printing" or "Ready")
        ? Task.FromResult(Blad(400, "Dozwolone statusy to W druku i Gotowe."))
        : PrzekazDoSklepu(user, db, shop, protection, HttpMethod.Patch, $"api/admin/orders/{id}/status", input, ct));
api.MapPost("/orders/status-batch", (BatchStatusZamowien input, ClaimsPrincipal user, Baza db,
    Sklep shop, IDataProtectionProvider protection, CancellationToken ct) =>
    ZmienStatusyWsadowo(input, user, db, shop, protection, ct));
api.MapGet("/schedule", async (ClaimsPrincipal user, Baza db, CancellationToken ct) =>
{
    var konto = await db.KontoAsync(Id(user), false, ct);
    return konto is null
        ? Results.Unauthorized()
        : Results.Ok(await db.PobierzKolejkeAsync(konto.Id, konto.SklepUrl, ct));
});
api.MapPut("/schedule", async (ZapisKolejki input, ClaimsPrincipal user, Baza db, CancellationToken ct) =>
{
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        var znormalizowane = KolejkaLogika.WalidujHarmonogramy(input.Harmonogramy);
        var zapisany = await db.ZapiszKolejkeAsync(konto.Id, konto.SklepUrl, input.ExpectedVersion, znormalizowane, ct);
        return Results.Ok(zapisany);
    }
    catch (BladKolejkiException ex) { return Blad(400, ex.Message); }
    catch (KonfliktWersjiException ex) { return Blad(409, ex.Message); }
});
api.MapPatch("/schedule/assignments/{id:guid}/status", async (Guid id, ZmianaStatusuPrzydzialu input,
    ClaimsPrincipal user, Baza db, KompatybilnoscService kompatybilnosc, CancellationToken ct) =>
{
    if (id == Guid.Empty)
        return Blad(400, "Nieprawidłowy identyfikator przydziału.");
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        var wynik = await db.ZmienStatusPrzydzialuAsync(
            konto.Id, konto.SklepUrl, id, input.ExpectedVersion, input.Status, kompatybilnosc, ct);
        return Results.Ok(wynik);
    }
    catch (BladKolejkiException ex) { return Blad(400, ex.Message); }
    catch (NieZnalezionoException ex) { return Blad(404, ex.Message); }
    catch (KonfliktWersjiException ex) { return Blad(409, ex.Message); }
});
api.MapPost("/schedule/assignments/{id:guid}/reorder", async (Guid id, PrzesunieciePrzydzialu input,
    ClaimsPrincipal user, Baza db, CancellationToken ct) =>
{
    if (id == Guid.Empty)
        return Blad(400, "Nieprawidłowy identyfikator przydziału.");
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        return Results.Ok(await db.PrzesunWKolejceAsync(konto.Id, konto.SklepUrl, id, input.ExpectedVersion, input.Direction, ct));
    }
    catch (BladKolejkiException ex) { return Blad(400, ex.Message); }
    catch (NieZnalezionoException ex) { return Blad(404, ex.Message); }
    catch (KonfliktWersjiException ex) { return Blad(409, ex.Message); }
});
api.MapPost("/schedule/assignments/{id:guid}/move", async (Guid id, PrzeniesieniePrzydzialu input,
    ClaimsPrincipal user, Baza db, KompatybilnoscService kompatybilnosc, CancellationToken ct) =>
{
    if (id == Guid.Empty || input.TargetPrinterId == Guid.Empty)
        return Blad(400, "Podaj prawidłowy identyfikator przydziału oraz docelowej drukarki.");
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        return Results.Ok(await db.PrzeniesPrzydzialAsync(
            konto.Id, konto.SklepUrl, id, input.TargetPrinterId, input.ExpectedVersion, kompatybilnosc, ct));
    }
    catch (BladKolejkiException ex) { return Blad(400, ex.Message); }
    catch (NieZnalezionoException ex) { return Blad(404, ex.Message); }
    catch (KonfliktWersjiException ex) { return Blad(409, ex.Message); }
});
api.MapPost("/schedule/printers/{id:guid}/breakdown", async (Guid id, AwariaDrukarkiRequest input,
    ClaimsPrincipal user, Baza db, KompatybilnoscService kompatybilnosc, CancellationToken ct) =>
{
    if (id == Guid.Empty)
        return Blad(400, "Nieprawidłowy identyfikator drukarki.");
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        return Results.Ok(await db.ObsluzAwarieDrukarkiAsync(
            konto.Id, konto.SklepUrl, id, input.ExpectedVersion, kompatybilnosc, ct));
    }
    catch (BladKolejkiException ex) { return Blad(400, ex.Message); }
    catch (NieZnalezionoException ex) { return Blad(404, ex.Message); }
    catch (KonfliktWersjiException ex) { return Blad(409, ex.Message); }
});
api.MapGet("/stats", async (int? days, ClaimsPrincipal user, Baza db, CancellationToken ct) =>
{
    var zakres = days ?? 30;
    if (zakres is < 1 or > 365)
        return Blad(400, "Zakres statystyk musi wynosić od 1 do 365 dni.");
    var konto = await db.KontoAsync(Id(user), false, ct);
    return konto is null
        ? Results.Unauthorized()
        : Results.Ok(await db.PobierzStatystykiAsync(konto.Id, konto.SklepUrl, zakres, ct));
});
app.Run();

static string Id(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;
static IResult Blad(int status, string message) => Results.Json(new { message }, statusCode: status);
static bool EmailPoprawny(string? email) => email is { Length: > 0 and <= 254 } &&
    MailAddress.TryCreate(email, out var address) && address.Address == email;
static bool BladPolaczenia(Exception ex, CancellationToken ct) =>
    ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested);

static async Task<IResult> ZapiszDrukarke(Guid id, Drukarka d, bool import, ClaimsPrincipal user, Baza db, CancellationToken ct)
{
    if (id == Guid.Empty || id != d.Id || string.IsNullOrWhiteSpace(d.Nazwa) || d.Nazwa.Length > 100 ||
        d.Model is not { Length: <= 150 } || d.Notatki is not { Length: <= 2000 } ||
        d.Parametry is null || !Enum.IsDefined(d.Status))
        return Blad(400, "Nieprawidłowe dane drukarki.");
    var parametry = new ParametryDrukarki();
    try { parametry.AktualizujParametry(d.Parametry); }
    catch (ArgumentException ex) { return Blad(400, ex.Message); }
    await db.ZapiszDrukarkeAsync(Id(user), d with { Parametry = parametry }, import, ct);
    return Results.NoContent();
}

static async Task<IResult> PrzekazDoSklepu(ClaimsPrincipal user, Baza db, Sklep shop, IDataProtectionProvider protection,
    HttpMethod method, string path, StatusZamowienia? input, CancellationToken ct)
{
    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        var haslo = protection.CreateProtector("ShopPassword.v1").Unprotect(konto.SklepHaslo);
        var sesja = await shop.ZalogujAsync(konto.SklepUrl, konto.SklepLogin, haslo, ct);
        using var response = await sesja.SendAsync(method, path, input, ct);
        if (response.StatusCode == HttpStatusCode.NotFound && input is not null)
            return Blad(404, "Zamówienie nie istnieje w sklepie.");
        if (!response.IsSuccessStatusCode)
            return Blad(502, $"Sklep odrzucił żądanie (HTTP {(int)response.StatusCode}).");
        if (input is not null) return Results.NoContent();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        return json.RootElement.ValueKind == JsonValueKind.Array
            ? Results.Json(json.RootElement.Clone())
            : Blad(502, "Sklep zwrócił nieprawidłową listę zamówień.");
    }
    catch (BladSklepu ex) { return Blad(502, ex.Message); }
    catch (CryptographicException) { return Blad(500, "Serwer nie może odczytać zapisanego hasła sklepu."); }
    catch (Exception ex) when (BladPolaczenia(ex, ct)) { return Blad(502, "Nie można pobrać odpowiedzi ze sklepu."); }
}

static async Task<IResult> ZmienStatusyWsadowo(BatchStatusZamowien input, ClaimsPrincipal user, Baza db, Sklep shop,
    IDataProtectionProvider protection, CancellationToken ct)
{
    if (input.Updates is not { Count: > 0 and <= 100 } ||
        input.Updates.Any(u => u.Id <= 0 || u.Status is not ("Printing" or "Ready")) ||
        input.Updates.Select(u => u.Id).Distinct().Count() != input.Updates.Count)
        return Blad(400, "Podaj od 1 do 100 unikalnych zmian statusu (W druku lub Gotowe).");

    var konto = await db.KontoAsync(Id(user), false, ct);
    if (konto is null) return Results.Unauthorized();
    try
    {
        var haslo = protection.CreateProtector("ShopPassword.v1").Unprotect(konto.SklepHaslo);
        var sesja = await shop.ZalogujAsync(konto.SklepUrl, konto.SklepLogin, haslo, ct);
        var wyniki = new List<WynikZmianyStatusu>(input.Updates.Count);
        for (var i = 0; i < input.Updates.Count; i++)
        {
            var item = input.Updates[i];
            try
            {
                using var response = await sesja.SendAsync(HttpMethod.Patch,
                    $"api/admin/orders/{item.Id}/status", new StatusZamowienia(item.Status), ct);
                if (response.IsSuccessStatusCode)
                    wyniki.Add(new(item.Id, item.Status!, true, null));
                else if (response.StatusCode == HttpStatusCode.NotFound)
                    wyniki.Add(new(item.Id, item.Status!, false, "Zamówienie nie istnieje w sklepie."));
                else
                    wyniki.Add(new(item.Id, item.Status!, false, $"Sklep odrzucił żądanie (HTTP {(int)response.StatusCode})."));
            }
            catch (Exception ex) when (BladPolaczenia(ex, ct))
            {
                for (var j = i; j < input.Updates.Count; j++)
                    wyniki.Add(new(input.Updates[j].Id, input.Updates[j].Status!, false, "Utracono połączenie ze sklepem."));
                break;
            }
        }
        return Results.Ok(new WynikBatchStatusow(wyniki));
    }
    catch (BladSklepu ex) { return Blad(502, ex.Message); }
    catch (CryptographicException) { return Blad(500, "Serwer nie może odczytać zapisanego hasła sklepu."); }
    catch (Exception ex) when (BladPolaczenia(ex, ct)) { return Blad(502, "Nie można pobrać odpowiedzi ze sklepu."); }
}

sealed record Rejestracja(string? Email, string? Password, string? ShopUrl, string? ShopEmail, string? ShopPassword);
sealed record Logowanie(string? Email, string? Password);
sealed record KonfiguracjaSklepu(string? ShopUrl, string? ShopEmail, string? ShopPassword);
sealed record StatusZamowienia(string? Status);
sealed record ZmianaStatusuZamowienia(int Id, string? Status);
sealed record BatchStatusZamowien(List<ZmianaStatusuZamowienia>? Updates);
sealed record WynikZmianyStatusu(int Id, string Status, bool Success, string? Error);
sealed record WynikBatchStatusow(List<WynikZmianyStatusu> Results);
sealed record ZapisKolejki(int ExpectedVersion, List<Harmonogram>? Harmonogramy);
sealed record ZmianaStatusuPrzydzialu(int ExpectedVersion, StatusZadaniaDruku Status);
sealed record PrzesunieciePrzydzialu(int ExpectedVersion, int Direction);
sealed record PrzeniesieniePrzydzialu(int ExpectedVersion, Guid TargetPrinterId);
sealed record AwariaDrukarkiRequest(int ExpectedVersion);
