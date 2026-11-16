using System.Net;
using System.Net.Http.Json;

sealed class BladSklepu(string message) : Exception(message);

sealed class Sklep(IConfiguration configuration, IWebHostEnvironment environment)
{
    public string? DozwolonyAdres(string url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || address.AbsolutePath != "/" ||
            address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
            return null;
        return configuration.GetSection("Shop:AllowedUrls").GetChildren().Any(entry =>
            Uri.TryCreate(entry.Value, UriKind.Absolute, out var allowed) && allowed == address)
            ? address.AbsoluteUri : null;
    }

    public async Task<HttpClient> ZalogujAsync(string url, string login, string haslo, CancellationToken ct)
    {
        if (DozwolonyAdres(url) is null)
            throw new BladSklepu("Adres sklepu nie znajduje się na liście dozwolonych adresów.");
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true };
        if (environment.IsDevelopment() && new Uri(url).IsLoopback)
            handler.ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
                errors == System.Net.Security.SslPolicyErrors.None || request.RequestUri?.IsLoopback == true;
        var client = new HttpClient(handler) { BaseAddress = new(url), Timeout = TimeSpan.FromSeconds(15) };
        try
        {
            using var result = await client.PostAsJsonAsync("api/auth/login", new { Email = login, Password = haslo }, ct);
            if (!result.IsSuccessStatusCode)
                throw new BladSklepu("Sklep odmówił logowania. Sprawdź adres, login i hasło sklepu.");
            var session = await result.Content.ReadFromJsonAsync<ShopLogin>(ct);
            if (session?.User?.IsAdmin != true)
                throw new BladSklepu("Konto sklepu musi mieć dostęp administratora do zamówień.");
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public static async Task PotwierdzOdczytAsync(HttpClient client, CancellationToken ct)
    {
        using var response = await client.GetAsync("api/admin/orders", HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new BladSklepu("Sklep odmówił dostępu do listy zamówień.");
    }

    private sealed record ShopLogin(ShopUser? User);
    private sealed record ShopUser(bool IsAdmin);
}
