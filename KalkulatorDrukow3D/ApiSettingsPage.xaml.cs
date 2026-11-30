using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D;

public partial class ApiSettingsPage : ContentPage
{
    private readonly ApiConfigurationService configuration = App.GetService<ApiConfigurationService>();
    private readonly KalkulatorApiClient api = App.GetService<KalkulatorApiClient>();
    private bool busy;

    public ApiSettingsPage() => InitializeComponent();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var settings = await configuration.LoadAsync();
        BackendServerLabel.Text = $"Serwer backendu: {api.AdresBackendu}";
        AddressEntry.Text = settings.AdresApi?.AbsoluteUri ?? "";
        ShopEmailEntry.Text = api.CurrentUser?.SklepLogin ?? "";
        ShopPasswordEntry.Text = "";
        IntervalEntry.Text = ((int)settings.InterwalOdswiezania.TotalMinutes).ToString();

        var plan = configuration.WczytajOpcjePlanowania();
        MaxWaitHoursEntry.Text = ((int)plan.MaksymalnyCzasOczekiwania.TotalHours).ToString();
        LongTaskHoursEntry.Text = ((int)plan.DlugieZadanieOd.TotalHours).ToString();
        BufferMinutesEntry.Text = ((int)plan.BuforMiedzyZadaniami.TotalMinutes).ToString();
        OperatorHoursSwitch.IsToggled = plan.UwzglednijGodzinyPracyOperatora;
        OperatorStartEntry.Text = plan.PoczatekPracyOperatora.Hour.ToString();
        OperatorEndEntry.Text = plan.KoniecPracyOperatora.Hour.ToString();
    }

    private async void SaveClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        busy = true;
        BusyIndicator.IsVisible = BusyIndicator.IsRunning = true;
        try
        {
            if (!int.TryParse(IntervalEntry.Text, out var minutes) || minutes is < 1 or > 1440)
                throw new ArgumentException("Podaj interwał od 1 do 1440 minut.");
            if (!int.TryParse(MaxWaitHoursEntry.Text, out var maxWaitHours))
                throw new ArgumentException("Podaj całkowitą liczbę godzin celu startu (4–336).");
            if (!int.TryParse(LongTaskHoursEntry.Text, out var longHours))
                throw new ArgumentException("Podaj całkowitą liczbę godzin progu długiego wydruku (1–48).");
            if (!int.TryParse(BufferMinutesEntry.Text, out var bufferMinutes))
                throw new ArgumentException("Podaj bufor między zadaniami w minutach (0–120).");
            var useOp = OperatorHoursSwitch.IsToggled;
            var opStart = int.TryParse(OperatorStartEntry.Text, out var parsedStart) ? parsedStart : 8;
            var opEnd = int.TryParse(OperatorEndEntry.Text, out var parsedEnd) ? parsedEnd : 22;

            var konto = api.CurrentUser ?? throw new ApiException("Zaloguj się do kalkulatora.");
            var url = AddressEntry.Text?.Trim() ?? "";
            var email = ShopEmailEntry.Text?.Trim() ?? "";
            var haslo = ShopPasswordEntry.Text ?? "";
            if (url != konto.SklepUrl || email != konto.SklepLogin || haslo.Length > 0)
            {
                if (haslo.Length == 0)
                    throw new ArgumentException("Wpisz hasło sklepu, aby zapisać zmienione dane dostępu.");
                await api.ZapiszDostepDoSklepuAsync(url, email, haslo);
                AddressEntry.Text = api.CurrentUser?.SklepUrl;
                ShopEmailEntry.Text = api.CurrentUser?.SklepLogin;
                ShopPasswordEntry.Text = "";
            }
            configuration.ZapiszInterwal(minutes);
            configuration.ZapiszOpcjePlanowania(maxWaitHours, longHours, bufferMinutes, useOp, opStart, opEnd);
            ShowResult("Ustawienia API i planisty zostały zapisane.", true);
        }
        catch (Exception ex) when (ex is ArgumentException or ApiException) { ShowResult(ex.Message, false); }
        finally { BusyIndicator.IsVisible = BusyIndicator.IsRunning = busy = false; }
    }

    private async void TestClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        busy = true;
        BusyIndicator.IsVisible = BusyIndicator.IsRunning = true;
        try
        {
            await api.GetOrdersAsync();
            ShowResult("Konto sklepu może pobierać zamówienia.", true);
        }
        catch (ApiException ex) { ShowResult(ex.Message, false); }
        finally { BusyIndicator.IsVisible = BusyIndicator.IsRunning = busy = false; }
    }

    private void ShowResult(string message, bool success)
    {
        ResultLabel.Text = message;
        ResultLabel.SetDynamicResource(Label.TextColorProperty, success ? "StudioSuccess" : "StudioDanger");
        ResultLabel.IsVisible = true;
    }
}
