using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

sealed class BladSklepu(string message) : Exception(message);

sealed class SklepSesja(HttpClient client, Uri baseAddress, CookieContainer cookies)
{
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string relativePath, object? jsonBody, CancellationToken ct)
    {
        var requestUri = new Uri(baseAddress, relativePath);
        using var request = new HttpRequestMessage(method, requestUri);
        var cookieHeader = cookies.GetCookieHeader(requestUri);
        if (!string.IsNullOrEmpty(cookieHeader))
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        if (jsonBody is not null)
            request.Content = JsonContent.Create(jsonBody);

        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        ZapiszCiasteczka(requestUri, response);
        return response;
    }

    internal void ZapiszCiasteczka(Uri requestUri, HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            return;
        foreach (var header in setCookies)
            cookies.SetCookies(requestUri, header);
    }
}

sealed class Sklep(IConfiguration configuration, IWebHostEnvironment environment, IHttpClientFactory httpClientFactory)
{
    public const string ClientStandard = "Sklep";
    public const string ClientDevLoopback = "SklepDevLoopback";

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

    public async Task<SklepSesja> ZalogujAsync(string url, string login, string haslo, CancellationToken ct)
    {
        var allowedUrl = DozwolonyAdres(url)
            ?? throw new BladSklepu("Adres sklepu nie znajduje się na liście dozwolonych adresów.");
        var baseAddress = PobierzAdresDocelowy(allowedUrl);
        var clientName = environment.IsDevelopment() && baseAddress.IsLoopback
            ? ClientDevLoopback
            : ClientStandard;
        var client = httpClientFactory.CreateClient(clientName);
        var sesja = new SklepSesja(client, baseAddress, new CookieContainer());

        using var result = await sesja.SendAsync(HttpMethod.Post, "api/auth/login", new { Email = login, Password = haslo }, ct);
        if (!result.IsSuccessStatusCode)
            throw new BladSklepu("Sklep odmówił logowania. Sprawdź adres, login i hasło sklepu.");
        var session = await result.Content.ReadFromJsonAsync<ShopLogin>(ct);
        if (session?.User?.IsAdmin != true)
            throw new BladSklepu("Konto sklepu musi mieć dostęp administratora do zamówień.");
        return sesja;
    }

    private Uri PobierzAdresDocelowy(string allowedUrl)
    {
        foreach (var entry in configuration.GetSection("Shop:LocalRewrites").GetChildren())
        {
            var from = entry["PublicUrl"];
            var to = entry["LocalUrl"];
            if (Uri.TryCreate(from, UriKind.Absolute, out var publicUri) &&
                publicUri.AbsoluteUri.Equals(allowedUrl, StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(to, UriKind.Absolute, out var localUri) &&
                localUri.IsLoopback && localUri.AbsolutePath == "/")
            {
                return localUri;
            }
        }
        return new Uri(allowedUrl);
    }

    public static async Task PotwierdzOdczytAsync(SklepSesja sesja, CancellationToken ct)
    {
        using var response = await sesja.SendAsync(HttpMethod.Get, "api/admin/orders", null, ct);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new BladSklepu("Sklep odmówił dostępu do listy zamówień.");
    }

    private sealed record ShopLogin(ShopUser? User);
    private sealed record ShopUser(bool IsAdmin);
}
