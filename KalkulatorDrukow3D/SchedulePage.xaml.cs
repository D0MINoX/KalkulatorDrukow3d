using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class SchedulePage : ContentPage
{
    private readonly SklepApiService api = App.GetService<SklepApiService>();
    private readonly DrukarkaService printerStore = App.GetService<DrukarkaService>();
    private readonly HarmonogramService planner = App.GetService<HarmonogramService>();
    private bool busy;

    public IReadOnlyList<HarmonogramDrukarkiViewModel> Harmonogramy { get; private set; } = [];
    public IReadOnlyList<NieprzydzieloneZadanieViewModel> Nieprzydzielone { get; private set; } = [];
    public IReadOnlyList<OstrzezeniePlanowaniaViewModel> Ostrzezenia { get; private set; } = [];

    public SchedulePage()
    {
        InitializeComponent();
        BindingContext = this;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        StateLabel.Text = api.IsLoggedIn
            ? "Gotowe do pobrania opłaconych i przyjętych zamówień."
            : "Zaloguj się na karcie Zamówienia, aby utworzyć kolejkę.";
    }

    private async void CalculateClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        if (!api.IsLoggedIn)
        {
            await DisplayAlertAsync("Kolejka", "Najpierw zaloguj się do sklepu na karcie Zamówienia.", "OK");
            return;
        }

        SetBusy(true);
        try
        {
            await printerStore.LoadAsync();
            var apiOrders = await api.GetOrdersAsync();
            var schedulableOrders = apiOrders
                .Where(IsSchedulable)
                .Select(ToPlanningOrder)
                .ToList();
            var now = DateTimeOffset.Now;
            var result = planner.UtworzOptymalnaKolejke(
                schedulableOrders,
                printerStore.Printers,
                now,
                new OpcjePlanowania { MaksymalnyCzasOczekiwania = TimeSpan.FromHours(48) });

            Harmonogramy = result.Harmonogramy
                .Select(schedule => new HarmonogramDrukarkiViewModel(
                    printerStore.Printers.First(x => x.Id == schedule.DrukarkaId),
                    schedule))
                .ToList();
            Nieprzydzielone = result.Nieprzydzielone.Select(x => new NieprzydzieloneZadanieViewModel(x)).ToList();
            Ostrzezenia = result.Ostrzezenia.Select(x => new OstrzezeniePlanowaniaViewModel(x)).ToList();
            OnPropertyChanged(nameof(Harmonogramy));
            OnPropertyChanged(nameof(Nieprzydzielone));
            OnPropertyChanged(nameof(Ostrzezenia));

            SchedulesSection.IsVisible = Harmonogramy.Count > 0;
            UnassignedSection.IsVisible = Nieprzydzielone.Count > 0;
            WarningsSection.IsVisible = Ostrzezenia.Count > 0;
            GeneratedAtLabel.Text = $"Plan obliczony: {now:dd.MM.yyyy HH:mm:ss}";

            var ignored = apiOrders.Count - schedulableOrders.Count;
            StateLabel.Text = schedulableOrders.Count == 0
                ? "Brak opłaconych lub przyjętych zamówień oczekujących na zaplanowanie."
                : $"Przydzielono: {result.LiczbaPrzydzielonych} • bez drukarki: {result.Nieprzydzielone.Count} • poza kolejką: {ignored}";
        }
        catch (Exception ex) when (ex is ApiException or InvalidDataException or ArgumentException)
        {
            await DisplayAlertAsync("Nie udało się utworzyć kolejki", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static bool IsSchedulable(ZamowienieApi order) =>
        order.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase) ||
        order.Status.Equals("Accepted", StringComparison.OrdinalIgnoreCase);

    private static ZleceniePlanowania ToPlanningOrder(ZamowienieApi source)
    {
        var order = SklepOrderMapper.ToOrder(source);
        var tasks = source.Items.Select(item => SklepOrderMapper.ToPrintTask(item, order)).ToList();
        return new ZleceniePlanowania
        {
            Zamowienie = order,
            DataUtworzenia = source.CreatedAt,
            Zadania = tasks
        };
    }

    private async void OrdersClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//OrdersPage");

    private void SetBusy(bool value)
    {
        busy = value;
        BusyIndicator.IsVisible = value;
        BusyIndicator.IsRunning = value;
    }
}
