using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class ApiConfigurationService(KalkulatorApiClient api)
{
    public Task<KonfiguracjaApi> LoadAsync()
    {
        var konto = api.CurrentUser;
        return Task.FromResult(new KonfiguracjaApi
        {
            AdresApi = konto is null ? null : new Uri(konto.SklepUrl),
            InterwalOdswiezania = TimeSpan.FromMinutes(konto is null ? 5 : Preferences.Default.Get(Klucz(konto), 5))
        });
    }

    public void ZapiszInterwal(int minutes)
    {
        if (minutes is < 1 or > 1440)
            throw new ArgumentException("Podaj interwał od 1 do 1440 minut.");
        var konto = api.CurrentUser ?? throw new ApiException("Zaloguj się do kalkulatora.");
        Preferences.Default.Set(Klucz(konto), minutes);
    }

    private static string Klucz(KontoKalkulatora konto) => $"kalkulator-refresh-{konto.Id}";
}
