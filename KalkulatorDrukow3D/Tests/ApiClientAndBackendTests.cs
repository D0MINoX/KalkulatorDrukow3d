using System.Net;
using System.Net.Http.Json;
using KalkulatorDrukow3D.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace KalkulatorDrukow3D.Tests;

public sealed class ApiClientAndBackendTests
{
    [Fact]
    public void WyznaczAdresApi_ResolvesDefaultsAndValidatesOverrides()
    {
        Assert.Equal(new Uri("https://10.0.2.2:7240/"), KalkulatorApiClient.WyznaczAdresApi(null, isAndroid: true));
        Assert.Equal(new Uri("https://localhost:7240/"), KalkulatorApiClient.WyznaczAdresApi(null, isAndroid: false));
        Assert.Equal(new Uri("https://api.example.com/"), KalkulatorApiClient.WyznaczAdresApi("https://api.example.com", isAndroid: false));
        Assert.Equal(new Uri("https://api.example.com/v1/"), KalkulatorApiClient.WyznaczAdresApi("https://api.example.com/v1/", isAndroid: true));

        Assert.Throws<InvalidOperationException>(() => KalkulatorApiClient.WyznaczAdresApi("http://api.example.com/", isAndroid: false));
        Assert.Throws<InvalidOperationException>(() => KalkulatorApiClient.WyznaczAdresApi("https://api.example.com/?x=1", isAndroid: false));
        Assert.Throws<InvalidOperationException>(() => KalkulatorApiClient.WyznaczAdresApi("not-a-url", isAndroid: false));
    }

    [Fact]
    public async Task KalkulatorApiClient_FiresSessionExpiredOnUnauthorized()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/account/login")
                return JsonResponse(HttpStatusCode.OK, new { accessToken = "tok-123" });
            if (request.RequestUri.AbsolutePath == "/api/account/me")
                return JsonResponse(HttpStatusCode.OK, new { id = "u1", email = "a@b.pl", sklepUrl = "https://shop.example/", sklepLogin = "admin@b.pl" });
            if (request.RequestUri.AbsolutePath == "/api/orders")
                return JsonResponse(HttpStatusCode.Unauthorized, new { message = "Expired" });
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new KalkulatorApiClient(http, new Uri("https://calc.example/"));
        string? expiredMessage = null;
        client.SessionExpired += msg => expiredMessage = msg;

        await client.ZalogujAsync("a@b.pl", "haslo12345678");
        Assert.True(client.IsLoggedIn);

        var ex = await Assert.ThrowsAsync<ApiException>(() => client.GetOrdersAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.False(client.IsLoggedIn);
        Assert.NotNull(expiredMessage);
    }

    [Fact]
    public async Task KalkulatorApiClient_SendsBatchStatusUpdatesAndReturnsPerOrderResults()
    {
        string? capturedPath = null;
        string? capturedAuth = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/account/login")
                return JsonResponse(HttpStatusCode.OK, new { accessToken = "tok-batch" });
            if (request.RequestUri.AbsolutePath == "/api/account/me")
                return JsonResponse(HttpStatusCode.OK, new { id = "u1", email = "a@b.pl", sklepUrl = "https://shop.example/", sklepLogin = "admin@b.pl" });
            if (request.RequestUri.AbsolutePath == "/api/orders/status-batch")
            {
                capturedPath = request.RequestUri.AbsolutePath;
                capturedAuth = request.Headers.Authorization?.ToString();
                return JsonResponse(HttpStatusCode.OK, new
                {
                    results = new object[]
                    {
                        new { id = 10, status = "Printing", success = true, error = (string?)null },
                        new { id = 11, status = "Ready", success = false, error = "Zamówienie nie istnieje w sklepie." }
                    }
                });
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new KalkulatorApiClient(http, new Uri("https://calc.example/"));
        await client.ZalogujAsync("a@b.pl", "haslo12345678");
        var shopUri = await client.GetBaseAddressAsync();

        var results = await client.ZmienStatusyZamowienAsync(shopUri,
            [new(10, "Printing"), new(11, "Ready")]);

        Assert.Equal("/api/orders/status-batch", capturedPath);
        Assert.Equal("Bearer tok-batch", capturedAuth);
        Assert.Equal(2, results.Count);
        Assert.True(results[0].Success);
        Assert.False(results[1].Success);
        Assert.Equal("Zamówienie nie istnieje w sklepie.", results[1].Error);
    }

    [Fact]
    public void Sklep_DozwolonyAdres_EnforcesHttpsAndAllowlist()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Shop:AllowedUrls:0"] = "https://localhost:7109/",
                ["Shop:AllowedUrls:1"] = "https://sklep.example.com/"
            })
            .Build();
        var sklep = new Sklep(config, new FakeWebHostEnvironment("Production"), new StubHttpClientFactory(new HttpClient()));

        Assert.Equal("https://localhost:7109/", sklep.DozwolonyAdres("https://localhost:7109/"));
        Assert.Equal("https://sklep.example.com/", sklep.DozwolonyAdres(" https://sklep.example.com "));
        Assert.Null(sklep.DozwolonyAdres("http://localhost:7109/"));
        Assert.Null(sklep.DozwolonyAdres("https://evil.example.com/"));
        Assert.Null(sklep.DozwolonyAdres("https://sklep.example.com/admin"));
        Assert.Null(sklep.DozwolonyAdres("https://sklep.example.com/?a=1"));
        Assert.Null(sklep.DozwolonyAdres("https://user:pass@sklep.example.com/"));
    }

    [Fact]
    public async Task SklepSesja_IsolatesSessionCookiesAcrossRequestsAndUsers()
    {
        var loginCounter = 0;
        var seenCookies = new List<string?>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/auth/login")
            {
                var id = Interlocked.Increment(ref loginCounter);
                var response = JsonResponse(HttpStatusCode.OK, new { user = new { isAdmin = true } });
                response.Headers.Add("Set-Cookie", $"sid=session-{id}; Path=/; HttpOnly");
                return response;
            }

            request.Headers.TryGetValues("Cookie", out var values);
            seenCookies.Add(values is null ? null : string.Join("; ", values));
            return JsonResponse(HttpStatusCode.OK, Array.Empty<object>());
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Shop:AllowedUrls:0"] = "https://sklep.example.com/" })
            .Build();
        using var sharedClient = new HttpClient(handler);
        var sklep = new Sklep(config, new FakeWebHostEnvironment("Production"), new StubHttpClientFactory(sharedClient));

        var sesja1 = await sklep.ZalogujAsync("https://sklep.example.com/", "admin1@example.com", "secret1", CancellationToken.None);
        var sesja2 = await sklep.ZalogujAsync("https://sklep.example.com/", "admin2@example.com", "secret2", CancellationToken.None);

        await Sklep.PotwierdzOdczytAsync(sesja1, CancellationToken.None);
        await Sklep.PotwierdzOdczytAsync(sesja2, CancellationToken.None);
        await Sklep.PotwierdzOdczytAsync(sesja1, CancellationToken.None);

        Assert.Equal(["sid=session-1", "sid=session-2", "sid=session-1"], seenCookies);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, object payload) =>
        new(status) { Content = JsonContent.Create(payload) };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request, cancellationToken));
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class FakeWebHostEnvironment(string environmentName) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Kalkulator3D.Api";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
