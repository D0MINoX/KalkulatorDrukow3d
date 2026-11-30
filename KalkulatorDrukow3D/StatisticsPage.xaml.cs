using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class StatisticsPage : ContentPage
{
    private readonly KalkulatorApiClient api = App.GetService<KalkulatorApiClient>();
    private int wybranyZakres = 30;
    private bool busy;

    public IReadOnlyList<StatystykaDrukarkiViewModel> Drukarki { get; private set; } = [];
    public IReadOnlyList<StatystykaMaterialuViewModel> Materialy { get; private set; } = [];
    public IReadOnlyList<WpisHistoriiViewModel> Historia { get; private set; } = [];

    public StatisticsPage()
    {
        InitializeComponent();
        BindingContext = this;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await WczytajAsync();
    }

    private async void RefreshClicked(object? sender, EventArgs e) => await WczytajAsync();

    private async void RangeClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string param } && int.TryParse(param, out var dni))
        {
            wybranyZakres = dni;
            AktualizujPrzyciskiZakresu();
            await WczytajAsync();
        }
    }

    private void AktualizujPrzyciskiZakresu()
    {
        UstawStylPrzycisku(Range7Button, wybranyZakres == 7);
        UstawStylPrzycisku(Range30Button, wybranyZakres == 30);
        UstawStylPrzycisku(Range90Button, wybranyZakres == 90);
    }

    private static void UstawStylPrzycisku(Button button, bool aktywny)
    {
        button.SetDynamicResource(VisualElement.BackgroundColorProperty, aktywny ? "StudioAction" : "StudioSecondary");
        button.TextColor = aktywny ? Colors.White : (Application.Current?.Resources["StudioText"] as Color ?? Colors.White);
    }

    private async Task WczytajAsync()
    {
        if (busy || !api.IsLoggedIn) return;
        busy = true;
        BusyIndicator.IsVisible = BusyIndicator.IsRunning = true;
        try
        {
            var stats = await api.PobierzStatystykiAsync(wybranyZakres);
            CompletedCount.Text = stats.Ukonczone.ToString();
            FailedCount.Text = stats.Nieudane.ToString();
            SuccessRateLabel.Text = $"{stats.SkutecznoscProcent:0.#}%";
            TotalHoursLabel.Text = $"{stats.LacznyCzasGodzin:0.#} h ({stats.LacznaLiczbaSztuk} szt.)";

            Drukarki = stats.Drukarki.Select(x => new StatystykaDrukarkiViewModel(x)).ToList();
            Materialy = stats.Materialy.Select(x => new StatystykaMaterialuViewModel(x)).ToList();
            Historia = stats.OstatnieWpisy.Select(x => new WpisHistoriiViewModel(x)).ToList();

            OnPropertyChanged(nameof(Drukarki));
            OnPropertyChanged(nameof(Materialy));
            OnPropertyChanged(nameof(Historia));

            var maDane = stats.LacznieWydrukow > 0;
            EmptyStatePanel.IsVisible = !maDane;
            PrintersSection.IsVisible = Drukarki.Count > 0;
            MaterialsSection.IsVisible = Materialy.Count > 0;
            HistorySection.IsVisible = Historia.Count > 0;
        }
        catch (ApiException ex)
        {
            await DisplayAlertAsync("Statystyki", ex.Message, "OK");
        }
        finally
        {
            BusyIndicator.IsVisible = BusyIndicator.IsRunning = false;
            busy = false;
        }
    }
}
