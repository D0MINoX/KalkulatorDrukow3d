using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed record KontoKalkulatora(string Id, string Email, string SklepUrl, string SklepLogin);
public sealed record RejestracjaKalkulatora(string Email, string Password, string ShopUrl, string ShopEmail, string ShopPassword);
public sealed record ZmianaStatusuZamowieniaApi(int Id, string Status);
public sealed record WynikZmianyStatusuApi(int Id, string Status, bool Success, string? Error);
public sealed record StanKolejkiApi(int Version, DateTimeOffset? UpdatedAt, List<Harmonogram> Harmonogramy);
public sealed record WynikZmianyStatusuPrzydzialuApi(int Version, DateTimeOffset UpdatedAt, List<Harmonogram> Harmonogramy, Drukarka? Drukarka);
public sealed record WynikAwariiDrukarkiApi(int Version, DateTimeOffset UpdatedAt, List<Harmonogram> Harmonogramy, Drukarka Drukarka, int Przeniesione, List<string> Nieprzydzielone);
public sealed record WpisHistoriiWydrukuApi(Guid Id, Guid DrukarkaId, string DrukarkaNazwa, string NumerZamowienia, string NazwaZadania, string Material, int LiczbaSztuk, int CzasMinut, StatusZadaniaDruku Status, DateTimeOffset Zakonczono);
public sealed record StatystykaDrukarkiApi(Guid DrukarkaId, string Nazwa, int Ukonczone, int Nieudane, double GodzinyDruku, double UdzialProcent);
public sealed record StatystykaMaterialuApi(string Material, int LiczbaWydrukow, double GodzinyDruku);
public sealed record StatystykiProdukcjiApi(int Dni, int LacznieWydrukow, int Ukonczone, int Nieudane, double SkutecznoscProcent, double LacznyCzasGodzin, int LacznaLiczbaSztuk, List<StatystykaDrukarkiApi> Drukarki, List<StatystykaMaterialuApi> Materialy, List<WpisHistoriiWydrukuApi> OstatnieWpisy);

public sealed class KalkulatorApiClient : IDisposable
{
    public const string AdresProdukcyjnyApi = "https://api-kalkulator.3dpstudio.pl/";

    private readonly HttpClient client;
    private readonly bool ownsClient;
    private readonly Uri baseAddress;
    private string? token;

    public KontoKalkulatora? CurrentUser { get; private set; }
    public bool IsLoggedIn => CurrentUser is not null;
    public Uri AdresBackendu => baseAddress;

    public event Action<string>? SessionExpired;

    public KalkulatorApiClient()
        : this(UtworzKlienta(), new Uri(AdresProdukcyjnyApi), ownsClient: true)
    {
    }

    internal KalkulatorApiClient(HttpClient client, Uri baseAddress, bool ownsClient = false)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        this.baseAddress = baseAddress ?? throw new ArgumentNullException(nameof(baseAddress));
        this.ownsClient = ownsClient;
    }

    public async Task SprawdzZdrowieAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseAddress, "health"));
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new ApiException($"Serwer API ({baseAddress}) odpowiedział kodem HTTP {(int)response.StatusCode}.", response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new ApiException($"Nie można połączyć się z serwerem API ({baseAddress}). Sprawdź działanie usługi.", innerException: ex);
        }
    }

    public static Uri WyznaczAdresApi(string? configuredUrl, bool isAndroid)
    {
        if (!string.IsNullOrWhiteSpace(configuredUrl))
        {
            var trimmed = configuredUrl.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed) ||
                parsed.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(parsed.UserInfo) ||
                !string.IsNullOrEmpty(parsed.Query) ||
                !string.IsNullOrEmpty(parsed.Fragment))
                throw new InvalidOperationException($"Nieprawidłowy adres backendu KalkulatorApiBaseUrl: '{configuredUrl}'. Wymagany jest poprawny adres HTTPS.");
            return parsed.AbsoluteUri.EndsWith('/') ? parsed : new Uri(parsed.AbsoluteUri + "/");
        }

        _ = isAndroid;
        return new Uri(AdresProdukcyjnyApi);
    }

    public async Task ZarejestrujAsync(RejestracjaKalkulatora konto)
    {
        using var response = await WyslijAsync(HttpMethod.Post, "api/account/register", JsonContent.Create(konto));
    }

    public async Task ZalogujAsync(string email, string password)
    {
        using var response = await WyslijAsync(HttpMethod.Post, "api/account/login",
            JsonContent.Create(new { Email = email.Trim(), Password = password }));
        var sesja = await OdczytajAsync<TokenResponse>(response);
        if (string.IsNullOrWhiteSpace(sesja.AccessToken))
            throw new ApiException("Serwer nie zwrócił sesji.");
        using var profile = await WyslijAsync(HttpMethod.Get, "api/account/me", authorization: sesja.AccessToken);
        var konto = await OdczytajAsync<KontoKalkulatora>(profile);
        token = sesja.AccessToken;
        CurrentUser = konto;
    }

    public Task LogoutAsync()
    {
        token = null;
        CurrentUser = null;
        return Task.CompletedTask;
    }

    public Task<Uri> GetBaseAddressAsync()
    {
        var konto = CurrentUser ?? throw new ApiException("Zaloguj się do kalkulatora.");
        return Task.FromResult(new UriBuilder(konto.SklepUrl) { Path = $"/konta/{konto.Id}" }.Uri);
    }

    public async Task<IReadOnlyList<ZamowienieApi>> GetOrdersAsync(CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Get, "api/orders", cancellationToken: cancellationToken);
        return await OdczytajAsync<List<ZamowienieApi>>(response, cancellationToken);
    }

    public Task<IReadOnlyList<ZamowienieApi>> PobierzZamowieniaAsync(CancellationToken cancellationToken = default) =>
        GetOrdersAsync(cancellationToken);

    public async Task ZapiszDostepDoSklepuAsync(string url, string email, string password)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Put, "api/account/shop",
            JsonContent.Create(new { ShopUrl = url, ShopEmail = email, ShopPassword = password }));
        CurrentUser = await OdczytajAsync<KontoKalkulatora>(response);
    }

    public async Task ZmienStatusZamowieniaAsync(Uri sklep, int id, string status)
    {
        if (sklep != await GetBaseAddressAsync())
            throw new ApiException("Konto kalkulatora lub sklep uległy zmianie.");
        using var response = await WyslijZSesjaAsync(HttpMethod.Patch, $"api/orders/{id}/status",
            JsonContent.Create(new { Status = status }));
    }

    public Task AktualizujStatusAsync(Uri sklep, int id, string status) =>
        ZmienStatusZamowieniaAsync(sklep, id, status);

    public async Task<IReadOnlyList<WynikZmianyStatusuApi>> ZmienStatusyZamowienAsync(
        Uri sklep,
        IReadOnlyList<ZmianaStatusuZamowieniaApi> zmiany,
        CancellationToken cancellationToken = default)
    {
        if (sklep != await GetBaseAddressAsync())
            throw new ApiException("Konto kalkulatora lub sklep uległy zmianie.");
        using var response = await WyslijZSesjaAsync(HttpMethod.Post, "api/orders/status-batch",
            JsonContent.Create(new { Updates = zmiany }), cancellationToken);
        var batch = await OdczytajAsync<BatchStatusResponse>(response, cancellationToken);
        return batch.Results ?? [];
    }

    public async Task<IReadOnlyList<Drukarka>> PobierzDrukarkiAsync()
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Get, "api/printers");
        return await OdczytajAsync<List<Drukarka>>(response);
    }

    public async Task ZapiszDrukarkeAsync(Drukarka drukarka, bool import = false)
    {
        using var response = await WyslijZSesjaAsync(import ? HttpMethod.Post : HttpMethod.Put,
            import ? "api/printers/import" : $"api/printers/{drukarka.Id}", JsonContent.Create(drukarka));
    }

    public async Task UsunDrukarkeAsync(Guid id)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Delete, $"api/printers/{id}");
    }

    public async Task<StanKolejkiApi> PobierzKolejkeAsync(CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Get, "api/schedule", cancellationToken: cancellationToken);
        return await OdczytajAsync<StanKolejkiApi>(response, cancellationToken);
    }

    public async Task<StanKolejkiApi> ZapiszKolejkeAsync(
        int expectedVersion,
        IReadOnlyList<Harmonogram> harmonogramy,
        CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Put, "api/schedule",
            JsonContent.Create(new { ExpectedVersion = expectedVersion, Harmonogramy = harmonogramy }), cancellationToken);
        return await OdczytajAsync<StanKolejkiApi>(response, cancellationToken);
    }

    public async Task<WynikZmianyStatusuPrzydzialuApi> ZmienStatusPrzydzialuAsync(
        Guid przydzialId,
        int expectedVersion,
        StatusZadaniaDruku status,
        CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Patch, $"api/schedule/assignments/{przydzialId}/status",
            JsonContent.Create(new { ExpectedVersion = expectedVersion, Status = status }), cancellationToken);
        return await OdczytajAsync<WynikZmianyStatusuPrzydzialuApi>(response, cancellationToken);
    }

    public async Task<StanKolejkiApi> PrzesunPrzydzialWKolejceAsync(
        Guid przydzialId,
        int expectedVersion,
        int direction,
        CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Post, $"api/schedule/assignments/{przydzialId}/reorder",
            JsonContent.Create(new { ExpectedVersion = expectedVersion, Direction = direction }), cancellationToken);
        return await OdczytajAsync<StanKolejkiApi>(response, cancellationToken);
    }

    public async Task<StanKolejkiApi> PrzeniesPrzydzialAsync(
        Guid przydzialId,
        Guid targetPrinterId,
        int expectedVersion,
        CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Post, $"api/schedule/assignments/{przydzialId}/move",
            JsonContent.Create(new { ExpectedVersion = expectedVersion, TargetPrinterId = targetPrinterId }), cancellationToken);
        return await OdczytajAsync<StanKolejkiApi>(response, cancellationToken);
    }

    public async Task<WynikAwariiDrukarkiApi> ZglosAwarieDrukarkiAsync(
        Guid drukarkaId,
        int expectedVersion,
        CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Post, $"api/schedule/printers/{drukarkaId}/breakdown",
            JsonContent.Create(new { ExpectedVersion = expectedVersion }), cancellationToken);
        return await OdczytajAsync<WynikAwariiDrukarkiApi>(response, cancellationToken);
    }

    public async Task<StatystykiProdukcjiApi> PobierzStatystykiAsync(int days = 30, CancellationToken cancellationToken = default)
    {
        using var response = await WyslijZSesjaAsync(HttpMethod.Get, $"api/stats?days={days}", cancellationToken: cancellationToken);
        return await OdczytajAsync<StatystykiProdukcjiApi>(response, cancellationToken);
    }

    private async Task<HttpResponseMessage> WyslijZSesjaAsync(HttpMethod method, string path,
        HttpContent? content = null, CancellationToken cancellationToken = default)
    {
        var sesja = token;
        if (sesja is null)
        {
            content?.Dispose();
            throw new ApiException("Zaloguj się do kalkulatora.");
        }
        try
        {
            return await WyslijAsync(method, path, content, sesja, cancellationToken);
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized && token == sesja)
        {
            await LogoutAsync();
            const string komunikat = "Sesja wygasła. Zaloguj się ponownie.";
            SessionExpired?.Invoke(komunikat);
            throw new ApiException(komunikat, ex.StatusCode);
        }
    }

    private async Task<HttpResponseMessage> WyslijAsync(HttpMethod method, string path,
        HttpContent? content = null, string? authorization = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, new Uri(baseAddress, path)) { Content = content };
        if (authorization is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authorization);
        try
        {
            var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return response;
            using (response)
            {
                BladApi? error = null;
                try { error = await response.Content.ReadFromJsonAsync<BladApi>(ct); }
                catch (Exception ex) when (ex is JsonException or NotSupportedException) { }
                throw new ApiException(error?.Message ?? $"API kalkulatora odpowiedziało kodem HTTP {(int)response.StatusCode}.",
                    response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new ApiException($"Nie można połączyć się z API kalkulatora ({baseAddress}). Sprawdź, czy serwer działa.", innerException: ex);
        }
    }

    private static async Task<T> OdczytajAsync<T>(HttpResponseMessage response, CancellationToken ct = default)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ct)
                ?? throw new ApiException("API kalkulatora zwróciło pustą odpowiedź.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new ApiException("API kalkulatora zwróciło nieprawidłową odpowiedź.", innerException: ex);
        }
    }

    private static HttpClient UtworzKlienta()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
#if DEBUG
        handler.ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
            errors == System.Net.Security.SslPolicyErrors.None ||
            (request.RequestUri?.Host is "localhost" or "127.0.0.1" or "10.0.2.2" && request.RequestUri.Port == 7240);
#endif
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
    }

    public void Dispose()
    {
        if (ownsClient)
            client.Dispose();
    }

    private sealed record TokenResponse(string AccessToken);
    private sealed record BladApi(string Message);
    private sealed record BatchStatusResponse(List<WynikZmianyStatusuApi>? Results);
}
