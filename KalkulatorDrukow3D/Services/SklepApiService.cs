using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed record KontoKalkulatora(string Id, string Email, string SklepUrl, string SklepLogin);
public sealed record RejestracjaKalkulatora(string Email, string Password, string ShopUrl, string ShopEmail, string ShopPassword);

public sealed class SklepApiService : IDisposable
{
    private readonly HttpClient client = UtworzKlienta();
    private string? token;
    public KontoKalkulatora? CurrentUser { get; private set; }
    public bool IsLoggedIn => CurrentUser is not null;

    private static readonly Uri AdresApiKalkulatora =
#if ANDROID
        new("https://10.0.2.2:7240/");
#else
        new("https://localhost:7240/");
#endif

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
            throw new ApiException("Sesja wygasła. Zaloguj się ponownie.", ex.StatusCode);
        }
    }

    private async Task<HttpResponseMessage> WyslijAsync(HttpMethod method, string path,
        HttpContent? content = null, string? authorization = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, new Uri(AdresApiKalkulatora, path)) { Content = content };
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
            throw new ApiException($"Nie można połączyć się z API kalkulatora ({AdresApiKalkulatora}). Sprawdź, czy serwer działa.", innerException: ex);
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

    public void Dispose() => client.Dispose();
    private sealed record TokenResponse(string AccessToken);
    private sealed record BladApi(string Message);
}
