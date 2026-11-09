using System.Net;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D;

public partial class ApiSettingsPage : ContentPage
{
    private readonly ApiConfigurationService configuration = App.GetService<ApiConfigurationService>();
    private readonly SklepApiService api = App.GetService<SklepApiService>();
    private bool busy;

    public ApiSettingsPage() => InitializeComponent();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            var saved = await configuration.LoadAsync();
            AddressEntry.Text = saved.AdresApi?.ToString();
            IntervalEntry.Text = Math.Max(1, (int)Math.Round(saved.InterwalOdswiezania.TotalMinutes)).ToString();
        }
        catch (Exception ex)
        {
            ShowResult(ex.Message, false);
        }
    }

    private void AndroidLocalClicked(object? sender, EventArgs e) => AddressEntry.Text = "https://10.0.2.2:7109/";
    private void DesktopLocalClicked(object? sender, EventArgs e) => AddressEntry.Text = "https://localhost:7109/";

    private async void SaveClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        SetBusy(true);
        try
        {
            var value = BuildConfiguration();
            await configuration.SaveAsync(value);
            api.ConfigurationChanged();
            ShowResult("Ustawienia zostały zapisane. Zaloguj się ponownie na karcie Zamówienia.", true);
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException or IOException)
        {
            ShowResult(ex.Message, false);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void TestClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        SetBusy(true);
        try
        {
            var value = BuildConfiguration();
            await configuration.SaveAsync(value);
            api.ConfigurationChanged();
            var status = await api.CheckConnectionAsync();
            var message = status switch
            {
                HttpStatusCode.Unauthorized => "API działa i oczekuje na logowanie administratora.",
                HttpStatusCode.Forbidden => "API działa, ale konto nie ma odpowiednich uprawnień.",
                HttpStatusCode.OK => "Połączenie działa. Endpoint zamówień jest dostępny.",
                _ => $"API odpowiedziało kodem HTTP {(int)status}."
            };
            ShowResult(message, status is HttpStatusCode.OK or HttpStatusCode.Unauthorized);
        }
        catch (Exception ex) when (ex is ApiException or ArgumentException or UriFormatException or IOException)
        {
            ShowResult(ex.Message, false);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private KonfiguracjaApi BuildConfiguration()
    {
        if (!Uri.TryCreate(AddressEntry.Text?.Trim(), UriKind.Absolute, out var address))
            throw new ArgumentException("Podaj poprawny, pełny adres API.");
        if (!double.TryParse(IntervalEntry.Text, out var minutes) || minutes <= 0)
            throw new ArgumentException("Podaj poprawny interwał odświeżania w minutach.");

        return new KonfiguracjaApi
        {
            AdresApi = address,
            InterwalOdswiezania = TimeSpan.FromMinutes(minutes)
        };
    }

    private void SetBusy(bool value)
    {
        busy = value;
        BusyIndicator.IsVisible = value;
        BusyIndicator.IsRunning = value;
    }

    private void ShowResult(string message, bool success)
    {
        ResultLabel.Text = message;
        ResultLabel.TextColor = success ? Color.FromArgb("#13766D") : Color.FromArgb("#B42318");
        ResultLabel.IsVisible = true;
    }
}
