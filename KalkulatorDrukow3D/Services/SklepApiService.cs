using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class SklepApiService(ApiConfigurationService configurationService) : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ApiConfigurationService configurationService = configurationService;
    private HttpClient? client;
    private Uri? activeBaseAddress;

    public bool IsLoggedIn { get; private set; }
    public UzytkownikApi? CurrentUser { get; private set; }

    public async Task<Uri> GetBaseAddressAsync() =>
        (await configurationService.LoadAsync()).AdresApi
        ?? throw new ApiException("Nie skonfigurowano adresu API.");

    public async Task<WynikLogowaniaApi> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            throw new ArgumentException("Podaj e-mail i hasło administratora.");

        var httpClient = await GetClientAsync();
        HttpResponseMessage response;
        try
        {
            response = await httpClient.PostAsJsonAsync(
                "api/auth/login",
                new { Email = email.Trim(), Password = password },
                JsonOptions,
                cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw CreateConnectionException(ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new ApiException("Nieprawidłowy e-mail lub hasło.", response.StatusCode);
            if (!response.IsSuccessStatusCode)
                throw new ApiException($"Logowanie nie powiodło się (HTTP {(int)response.StatusCode}).", response.StatusCode);

            var result = await response.Content.ReadFromJsonAsync<WynikLogowaniaApi>(JsonOptions, cancellationToken)
                ?? throw new ApiException("API zwróciło pustą odpowiedź logowania.");

            if (result.User?.IsAdmin != true)
            {
                await LogoutAsync(cancellationToken);
                throw new ApiException("To konto nie ma uprawnień administratora.", HttpStatusCode.Forbidden);
            }

            IsLoggedIn = true;
            CurrentUser = result.User;
            return result;
        }
    }

    public async Task<IReadOnlyList<ZamowienieApi>> GetOrdersAsync(CancellationToken cancellationToken = default)
    {
        var httpClient = await GetClientAsync();
        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync("api/admin/orders", cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw CreateConnectionException(ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                IsLoggedIn = false;
                CurrentUser = null;
                throw new ApiException("Sesja wygasła. Zaloguj się ponownie.", response.StatusCode);
            }
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new ApiException("Konto nie ma dostępu do zamówień administratora.", response.StatusCode);
            if (!response.IsSuccessStatusCode)
                throw new ApiException($"Nie udało się pobrać zamówień (HTTP {(int)response.StatusCode}).", response.StatusCode);

            return await response.Content.ReadFromJsonAsync<List<ZamowienieApi>>(JsonOptions, cancellationToken) ?? [];
        }
    }

    public async Task<HttpStatusCode> CheckConnectionAsync(CancellationToken cancellationToken = default)
    {
        var httpClient = await GetClientAsync();
        try
        {
            using var response = await httpClient.GetAsync("api/admin/orders", cancellationToken);
            return response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw CreateConnectionException(ex);
        }
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        if (client is not null && IsLoggedIn)
        {
            try
            {
                using var response = await client.PostAsync("api/auth/logout", null, cancellationToken);
            }
            catch (HttpRequestException)
            {
                // Lokalna sesja i tak zostanie usunięta poniżej.
            }
        }

        ResetClient();
    }

    public void ConfigurationChanged() => ResetClient();

    private async Task<HttpClient> GetClientAsync()
    {
        var configuration = await configurationService.LoadAsync();
        ApiConfigurationService.Validate(configuration);
        var baseAddress = EnsureTrailingSlash(configuration.AdresApi!);

        if (client is not null && activeBaseAddress == baseAddress)
            return client;

        ResetClient();
        var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };

#if DEBUG
        handler.ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
            errors == System.Net.Security.SslPolicyErrors.None || IsLocalDevelopmentHost(request.RequestUri?.Host);
#endif

        client = new HttpClient(handler)
        {
            BaseAddress = baseAddress,
            Timeout = TimeSpan.FromSeconds(30)
        };
        activeBaseAddress = baseAddress;
        return client;
    }

    private static Uri EnsureTrailingSlash(Uri address) =>
        address.AbsoluteUri.EndsWith('/') ? address : new Uri(address.AbsoluteUri + "/");

    private static bool IsLocalDevelopmentHost(string? host) =>
        host is "localhost" or "127.0.0.1" or "10.0.2.2";

    private static ApiException CreateConnectionException(Exception innerException) =>
        new("Nie można połączyć się z API. Sprawdź adres i upewnij się, że sklep jest uruchomiony.", null, innerException);

    private void ResetClient()
    {
        client?.Dispose();
        client = null;
        activeBaseAddress = null;
        IsLoggedIn = false;
        CurrentUser = null;
    }

    public void Dispose() => ResetClient();
}
