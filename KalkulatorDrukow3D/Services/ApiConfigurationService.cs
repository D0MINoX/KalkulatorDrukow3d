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
            InterwalOdswiezania = TimeSpan.FromMinutes(konto is null ? 5 : Preferences.Default.Get(Klucz(konto, "refresh"), 5))
        });
    }

    public void ZapiszInterwal(int minutes)
    {
        if (minutes is < 1 or > 1440)
            throw new ArgumentException("Podaj interwał od 1 do 1440 minut.");
        var konto = api.CurrentUser ?? throw new ApiException("Zaloguj się do kalkulatora.");
        Preferences.Default.Set(Klucz(konto, "refresh"), minutes);
    }

    public OpcjePlanowania WczytajOpcjePlanowania()
    {
        var konto = api.CurrentUser;
        if (konto is null)
            return new OpcjePlanowania();

        var maxWaitHours = Math.Clamp(Preferences.Default.Get(Klucz(konto, "plan-wait-h"), 48), 4, 336);
        var longHours = Math.Clamp(Preferences.Default.Get(Klucz(konto, "plan-long-h"), 6), 1, 48);
        var bufferMinutes = Math.Clamp(Preferences.Default.Get(Klucz(konto, "plan-buffer-m"), 15), 0, 120);
        var useOperatorHours = Preferences.Default.Get(Klucz(konto, "plan-op-enabled"), false);
        var opStartHour = Math.Clamp(Preferences.Default.Get(Klucz(konto, "plan-op-start"), 8), 0, 22);
        var opEndHour = Math.Clamp(Preferences.Default.Get(Klucz(konto, "plan-op-end"), 22), opStartHour + 1, 23);

        return new OpcjePlanowania
        {
            MaksymalnyCzasOczekiwania = TimeSpan.FromHours(maxWaitHours),
            DlugieZadanieOd = TimeSpan.FromHours(longHours),
            BuforMiedzyZadaniami = TimeSpan.FromMinutes(bufferMinutes),
            UwzglednijGodzinyPracyOperatora = useOperatorHours,
            PoczatekPracyOperatora = new TimeOnly(opStartHour, 0),
            KoniecPracyOperatora = new TimeOnly(opEndHour, 0)
        };
    }

    public void ZapiszOpcjePlanowania(
        int maxWaitHours,
        int longTaskHours,
        int bufferMinutes,
        bool useOperatorHours,
        int operatorStartHour,
        int operatorEndHour)
    {
        if (maxWaitHours is < 4 or > 336)
            throw new ArgumentException("Maksymalny czas oczekiwania musi mieścić się w zakresie 4–336 godzin.");
        if (longTaskHours is < 1 or > 48)
            throw new ArgumentException("Próg długiego wydruku musi mieścić się w zakresie 1–48 godzin.");
        if (bufferMinutes is < 0 or > 120)
            throw new ArgumentException("Bufor między zadaniami musi mieścić się w zakresie 0–120 minut.");
        if (useOperatorHours && (operatorStartHour is < 0 or > 22 || operatorEndHour is < 1 or > 23 || operatorStartHour >= operatorEndHour))
            throw new ArgumentException("Podaj prawidłowe godziny pracy operatora (np. od 8 do 22).");

        var konto = api.CurrentUser ?? throw new ApiException("Zaloguj się do kalkulatora.");
        Preferences.Default.Set(Klucz(konto, "plan-wait-h"), maxWaitHours);
        Preferences.Default.Set(Klucz(konto, "plan-long-h"), longTaskHours);
        Preferences.Default.Set(Klucz(konto, "plan-buffer-m"), bufferMinutes);
        Preferences.Default.Set(Klucz(konto, "plan-op-enabled"), useOperatorHours);
        Preferences.Default.Set(Klucz(konto, "plan-op-start"), operatorStartHour);
        Preferences.Default.Set(Klucz(konto, "plan-op-end"), operatorEndHour);
    }

    private static string Klucz(KontoKalkulatora konto, string nazwa) => $"kalkulator-{nazwa}-{konto.Id}";
}
