using System.Text.Json;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class SchedulePage : ContentPage
{
    private readonly SklepApiService api = App.GetService<SklepApiService>();
    private readonly ZamowienieService zamowienia = App.GetService<ZamowienieService>();
    private readonly DrukarkaService printerStore = App.GetService<DrukarkaService>();
    private readonly HarmonogramService planner = App.GetService<HarmonogramService>();
    private readonly ProdukcjaService produkcja = App.GetService<ProdukcjaService>();
    private List<Harmonogram> zapisane = [];
    private WynikPlanowania? propozycja;
    private Uri? sklep;
    private bool busy;

    public IReadOnlyList<HarmonogramDrukarkiViewModel> Harmonogramy { get; private set; } = [];
    public IReadOnlyList<NieprzydzieloneZadanieViewModel> Nieprzydzielone { get; private set; } = [];
    public IReadOnlyList<OstrzezeniePlanowaniaViewModel> Ostrzezenia { get; private set; } = [];

    public SchedulePage()
    {
        InitializeComponent();
        BindingContext = this;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await WykonajAsync("Odczyt kolejki", WczytajAsync);
    }

    private async Task WczytajAsync()
    {
        sklep = null;
        zapisane = [];
        propozycja = null;
        PokazKolejke();
        var adres = await api.GetBaseAddressAsync();
        await printerStore.LoadAsync();
        zapisane = await produkcja.WczytajAsync(adres);
        sklep = adres;
        PokazKolejke();
    }

    private async void CalculateClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Planowanie kolejki", async () =>
        {
            WymagajLogowania();
            await printerStore.LoadAsync();
            var adres = await SprawdzAdresAsync();
            var zamowieniaApi = await zamowienia.OdswiezZamowieniaAsync();
            await SprawdzAdresAsync();
            await OdswiezWidocznoscAsync(adres, zamowieniaApi.ToDictionary(x => x.Id, x => x.Status));

            var zachowane = ZachowaneHarmonogramy();
            var pozycje = ProdukcjaService.Przydzialy(zachowane)
                .Select(x => (x.Zadanie.Zamowienie.IdSklepu, x.Zadanie.IdPozycjiSklepu)).ToHashSet();
            var lokalnieRozpoczete = ProdukcjaService.Przydzialy(zachowane)
                .Where(ProdukcjaService.MaPostep).Select(x => x.Zadanie.Zamowienie.IdSklepu).ToHashSet();
            var zlecenia = zamowieniaApi
                .Where(x => ProdukcjaService.CzyMoznaPlanowac(x, lokalnieRozpoczete))
                .Select(ZamowienieService.PrzygotujZlecenie)
                .Select(x => x with
                {
                    Zadania = x.Zadania
                        .Where(z => !pozycje.Contains((z.Zamowienie.IdSklepu, z.IdPozycjiSklepu)))
                        .Select(z => z with { Status = StatusZadaniaDruku.Oczekuje })
                        .ToList()
                }).ToList();

            var zajete = zachowane.Where(MaWydrukWToku).Select(x => x.DrukarkaId).ToHashSet();
            var drukarki = printerStore.Printers
                .Select(x => zajete.Contains(x.Id) ? x with { Status = StatusDrukarki.Drukuje } : x).ToList();
            propozycja = planner.UtworzOptymalnaKolejke(zlecenia, drukarki, DateTimeOffset.Now);
            PokazKolejke();
        });

    private async void ApproveClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Zatwierdzanie kolejki", async () =>
        {
            var adres = await SprawdzAdresAsync();
            if (propozycja is null) return;
            if (zapisane.Count > 0 && !await DisplayAlertAsync("Zatwierdź nową kolejkę",
                "Nowa propozycja zastąpi nierozpoczęte przydziały na wolnych drukarkach. Postęp wydruków zostanie zachowany.", "Zatwierdź", "Anuluj"))
                return;
            await SprawdzAdresAsync();
            var nowaKolejka = PolaczHarmonogramy(ZachowaneHarmonogramy(), propozycja.Harmonogramy);
            await produkcja.ZapiszAsync(adres, nowaKolejka);
            zapisane = nowaKolejka;
            propozycja = null;
            PokazKolejke();
        });

    private void CancelDraftClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        propozycja = null;
        PokazKolejke();
    }

    private async void StartClicked(object? sender, EventArgs e) =>
        await ZmienPostepAsync(sender, StatusZadaniaDruku.Zaplanowane, StatusZadaniaDruku.Drukuje);

    private async void FinishClicked(object? sender, EventArgs e) =>
        await ZmienPostepAsync(sender, StatusZadaniaDruku.Drukuje, StatusZadaniaDruku.Ukonczone);

    private Task ZmienPostepAsync(object? sender, StatusZadaniaDruku poprzedni, StatusZadaniaDruku nowy) =>
        WykonajAsync("Postęp wydruku", async () =>
        {
            if (propozycja is not null || sender is not Button { CommandParameter: PrzydzialDruku wybrany }) return;
            var adres = await SprawdzAdresAsync();
            var harmonogram = zapisane.FirstOrDefault(x => x.ListaPrzydzialow.Any(p => p.Id == wybrany.Id));
            var przydzial = harmonogram?.ListaPrzydzialow.First(x => x.Id == wybrany.Id);
            if (harmonogram is null || przydzial?.Zadanie.Status != poprzedni) return;
            if (nowy == StatusZadaniaDruku.Drukuje)
            {
                await printerStore.LoadAsync();
                var drukarka = printerStore.Printers.FirstOrDefault(x => x.Id == harmonogram.DrukarkaId);
                if (drukarka is null || MaWydrukWToku(harmonogram))
                    throw new InvalidOperationException("Drukarka jest zajęta lub została usunięta.");
                var zgodnosc = App.GetService<KompatybilnoscService>().SprawdzKompatybilnosc(przydzial.Zadanie, drukarka);
                if (!zgodnosc.JestKompatybilna)
                    throw new InvalidOperationException(string.Join(" ", zgodnosc.Problemy.Select(x => x.Opis)));
                WymagajLogowania();
                var aktualne = await zamowienia.OdswiezZamowieniaAsync();
                await SprawdzAdresAsync();
                var order = aktualne.FirstOrDefault(x => x.Id == przydzial.Zadanie.Zamowienie.IdSklepu);
                if (order is null || order.Status is not ("Paid" or "Accepted" or "Printing") ||
                    !order.Items.Any(x => x.Id == przydzial.Zadanie.IdPozycjiSklepu && x.Quantity == przydzial.Zadanie.LiczbaSztuk))
                    throw new InvalidOperationException("Status lub pozycja zamówienia zmieniły się w sklepie. Przelicz kolejkę.");
                if (order.Status == "Printing" && !ProdukcjaService.Przydzialy(zapisane).Any(x =>
                    x.Zadanie.Zamowienie.IdSklepu == order.Id && ProdukcjaService.MaPostep(x)))
                    throw new InvalidOperationException("Sklep oznaczył zamówienie jako drukowane. Na tym urządzeniu nie ma zapisanego postępu.");
            }

            var uaktualnione = zapisane.Select(x => x.Id == harmonogram.Id
                ? x with { ListaPrzydzialow = x.ListaPrzydzialow.Select(p => p.Id == przydzial.Id
                    ? p with { Zadanie = p.Zadanie with { Status = nowy } } : p).ToList() }
                : x).ToList();
            await produkcja.ZapiszAsync(adres, uaktualnione);
            zapisane = uaktualnione;
            PokazKolejke();
        });

    private async void SyncClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Synchronizacja statusów", async () =>
        {
            var adres = await SprawdzAdresAsync();
            WymagajLogowania();
            var przydzialy = ProdukcjaService.Przydzialy(zapisane).ToList();
            var aktualne = await zamowienia.OdswiezZamowieniaAsync();
            await SprawdzAdresAsync();
            var potwierdzoneStatusy = aktualne.ToDictionary(x => x.Id, x => x.Status);
            var zmiany = aktualne
                .Select(x => (Order: x, Status: ProdukcjaService.StatusDoWyslania(x, przydzialy)))
                .Where(x => x.Status is not null).ToList();
            if (zmiany.Count == 0)
            {
                var ukryte = await OdswiezWidocznoscAsync(adres, potwierdzoneStatusy);
                await DisplayAlertAsync("Synchronizacja", ukryte > 0
                    ? $"Ukryto zakończone wydruki: {ukryte}."
                    : "Brak statusów do zmiany w sklepie.", "OK");
                return;
            }
            var opis = string.Join("\n", zmiany.Take(8).Select(x =>
                $"{x.Order.OrderNumber}: {(x.Status == "Ready" ? "Gotowe" : "W druku")}"));
            if (zmiany.Count > 8) opis += $"\n… oraz {zmiany.Count - 8} pozostałych";
            if (!await DisplayAlertAsync("Wyślij statusy do sklepu",
                $"{opis}\n\nSklep może wysłać klientom powiadomienia e-mail.", "Wyślij", "Anuluj"))
                return;

            foreach (var zmiana in zmiany)
                potwierdzoneStatusy.Remove(zmiana.Order.Id);

            var wyslane = 0;
            try
            {
                foreach (var zmiana in zmiany)
                {
                    await zamowienia.ZmienStatusAsync(adres, zmiana.Order.Id, zmiana.Status!);
                    potwierdzoneStatusy[zmiana.Order.Id] = zmiana.Status!;
                    wyslane++;
                }
            }
            catch (ApiException ex)
            {
                await OdswiezWidocznoscAsync(adres, potwierdzoneStatusy);
                throw new ApiException($"Wysłano {wyslane} z {zmiany.Count} zmian. {ex.Message} Możesz ponowić synchronizację.", innerException: ex);
            }
            var zakonczone = await OdswiezWidocznoscAsync(adres, potwierdzoneStatusy);
            await DisplayAlertAsync("Synchronizacja",
                $"Zaktualizowano zamówienia: {wyslane}. Ukryto zakończone wydruki: {zakonczone}.", "OK");
        });

    private async Task<int> OdswiezWidocznoscAsync(Uri adres, IReadOnlyDictionary<int, string> statusySklepu)
    {
        var uaktualnione = ProdukcjaService.UkryjZsynchronizowane(zapisane, statusySklepu);
        var ukryte = ProdukcjaService.Przydzialy(zapisane).Count(ProdukcjaService.WidocznyWKolejce) -
            ProdukcjaService.Przydzialy(uaktualnione).Count(ProdukcjaService.WidocznyWKolejce);
        if (ukryte > 0)
        {
            await produkcja.ZapiszAsync(adres, uaktualnione);
            zapisane = uaktualnione;
            PokazKolejke();
        }
        return ukryte;
    }

    private IEnumerable<Harmonogram> ZachowaneHarmonogramy() =>
        zapisane.Select(x => MaWydrukWToku(x)
            ? x
            : x with { ListaPrzydzialow = x.ListaPrzydzialow.Where(ProdukcjaService.MaPostep).ToList() })
            .Where(x => x.ListaPrzydzialow.Count > 0);

    private static List<Harmonogram> PolaczHarmonogramy(IEnumerable<Harmonogram> zapisane, IEnumerable<Harmonogram> nowe) =>
        zapisane.Concat(nowe).GroupBy(x => x.DrukarkaId).Select(x => x.First() with
        {
            ListaPrzydzialow = x.SelectMany(h => h.ListaPrzydzialow).OrderBy(p => p.DataRozpoczecia).ToList()
        }).ToList();

    private static bool MaWydrukWToku(Harmonogram h) =>
        h.ListaPrzydzialow.Any(p => p.Zadanie.Status == StatusZadaniaDruku.Drukuje);

    private void PokazKolejke()
    {
        var harmonogramy = propozycja is null
            ? zapisane
            : PolaczHarmonogramy(ZachowaneHarmonogramy(), propozycja.Harmonogramy);
        Harmonogramy = harmonogramy
            .Select(h => h with { ListaPrzydzialow = h.ListaPrzydzialow.Where(ProdukcjaService.WidocznyWKolejce).ToList() })
            .Where(h => h.ListaPrzydzialow.Count > 0)
            .Select(h => new HarmonogramDrukarkiViewModel(
            printerStore.Printers.FirstOrDefault(x => x.Id == h.DrukarkaId)
                ?? new Drukarka { Nazwa = "Usunięta drukarka", Status = StatusDrukarki.Nieaktywna },
            h, propozycja is null)).ToList();
        Nieprzydzielone = propozycja?.Nieprzydzielone.Select(x => new NieprzydzieloneZadanieViewModel(x)).ToList() ?? [];
        Ostrzezenia = propozycja?.Ostrzezenia.Select(x => new OstrzezeniePlanowaniaViewModel(x)).ToList() ?? [];
        OnPropertyChanged(nameof(Harmonogramy));
        OnPropertyChanged(nameof(Nieprzydzielone));
        OnPropertyChanged(nameof(Ostrzezenia));
        SchedulesSection.IsVisible = Harmonogramy.Count > 0;
        UnassignedSection.IsVisible = Nieprzydzielone.Count > 0;
        WarningsSection.IsVisible = Ostrzezenia.Count > 0;
        DraftActions.IsVisible = propozycja is not null;
        ApproveButton.IsEnabled = propozycja?.LiczbaPrzydzielonych > 0;
        SyncButton.IsVisible = propozycja is null && ProdukcjaService.Przydzialy(zapisane).Any(ProdukcjaService.MaPostep);
        GeneratedAtLabel.Text = propozycja is null ? "" : $"Plan obliczony: {propozycja.Utworzono:dd.MM.yyyy HH:mm}";
        StateLabel.Text = propozycja is not null
            ? $"Propozycja · nowe przydziały: {propozycja.LiczbaPrzydzielonych} · bez drukarki: {Nieprzydzielone.Count}"
            : Harmonogramy.Count > 0 ? "Zatwierdzona kolejka" : "Brak wydruków w kolejce.";
    }

    private async Task<Uri> SprawdzAdresAsync()
    {
        var adres = await api.GetBaseAddressAsync();
        if (sklep != adres)
            throw new InvalidOperationException("Otwórz ponownie ekran kolejki, aby wczytać dane dla aktualnego adresu sklepu.");
        return adres;
    }

    private void WymagajLogowania()
    {
        if (!api.IsLoggedIn)
            throw new ApiException("Zaloguj się do sklepu na ekranie Zamówienia.");
    }

    private async Task WykonajAsync(string tytul, Func<Task> akcja)
    {
        if (busy) return;
        busy = true;
        BusyIndicator.IsVisible = BusyIndicator.IsRunning = true;
        try { await akcja(); }
        catch (Exception ex) when (ex is ApiException or IOException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            await DisplayAlertAsync(tytul, ex.Message, "OK");
        }
        finally
        {
            BusyIndicator.IsVisible = BusyIndicator.IsRunning = false;
            busy = false;
        }
    }

    private async void OrdersClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//OrdersPage");
}
