using System.Net;
using System.Text.Json;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class SchedulePage : ContentPage
{
    private readonly KalkulatorApiClient api = App.GetService<KalkulatorApiClient>();
    private readonly ZamowienieService zamowienia = App.GetService<ZamowienieService>();
    private readonly DrukarkaService printerStore = App.GetService<DrukarkaService>();
    private readonly HarmonogramService planner = App.GetService<HarmonogramService>();
    private readonly ProdukcjaService produkcja = App.GetService<ProdukcjaService>();
    private readonly ApiConfigurationService configuration = App.GetService<ApiConfigurationService>();
    private List<Harmonogram> zapisane = [];
    private int wersjaKolejki;
    private DateTimeOffset? zaktualizowano;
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
        wersjaKolejki = 0;
        zaktualizowano = null;
        propozycja = null;
        PokazKolejke();
        var adres = await api.GetBaseAddressAsync();
        await printerStore.LoadAsync();
        var stan = await api.PobierzKolejkeAsync();
        zapisane = stan.Harmonogramy;
        wersjaKolejki = stan.Version;
        zaktualizowano = stan.UpdatedAt;
        sklep = adres;
        PokazKolejke();
    }

    private async void RefreshQueueClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Odświeżanie kolejki", WczytajAsync);

    private async void ImportLocalQueueClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Import lokalnej kolejki", async () =>
        {
            WymagajLogowania();
            var adres = await SprawdzAdresAsync();
            if (!produkcja.MaLokalnyPlik(adres)) return;
            if (!await DisplayAlertAsync("Import lokalnej kolejki",
                "Przenieść dotychczasową lokalną kolejkę na konto, aby była współdzielona między urządzeniami?", "Importuj", "Anuluj"))
                return;
            var lokalne = await produkcja.WczytajAsync(adres);
            var zapisany = await api.ZapiszKolejkeAsync(wersjaKolejki, lokalne);
            zapisane = zapisany.Harmonogramy;
            wersjaKolejki = zapisany.Version;
            zaktualizowano = zapisany.UpdatedAt;
            produkcja.UsunLokalnyPlik(adres);
            PokazKolejke();
            await DisplayAlertAsync("Import lokalnej kolejki", "Kolejka została zapisana na koncie.", "OK");
        });

    private async void CalculateClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Planowanie kolejki", async () =>
        {
            WymagajLogowania();
            var adres = await SprawdzAdresAsync();
            await printerStore.LoadAsync();
            var aktualnyStan = await api.PobierzKolejkeAsync();
            zapisane = aktualnyStan.Harmonogramy;
            wersjaKolejki = aktualnyStan.Version;
            zaktualizowano = aktualnyStan.UpdatedAt;

            var zamowieniaApi = await zamowienia.OdswiezZamowieniaAsync();
            await SprawdzAdresAsync();
            await OdswiezWidocznoscAsync(zamowieniaApi.ToDictionary(x => x.Id, x => x.Status));

            var zachowane = ZachowaneHarmonogramy().ToList();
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
            var opcje = configuration.WczytajOpcjePlanowania();
            propozycja = planner.GenerujHarmonogram(zlecenia, drukarki, DateTimeOffset.Now, opcje);
            PokazKolejke();
        });

    private async void ApproveClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Zatwierdzanie kolejki", async () =>
        {
            await SprawdzAdresAsync();
            if (propozycja is null) return;
            if (zapisane.Count > 0 && !await DisplayAlertAsync("Zatwierdź nową kolejkę",
                "Nowa propozycja zastąpi nierozpoczęte przydziały na wolnych drukarkach. Postęp wydruków zostanie zachowany.", "Zatwierdź", "Anuluj"))
                return;
            await SprawdzAdresAsync();
            var nowaKolejka = PolaczHarmonogramy(ZachowaneHarmonogramy(), propozycja.Harmonogramy);
            var zapisany = await api.ZapiszKolejkeAsync(wersjaKolejki, nowaKolejka);
            zapisane = zapisany.Harmonogramy;
            wersjaKolejki = zapisany.Version;
            zaktualizowano = zapisany.UpdatedAt;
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

    private async void UndoStartClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PrzydzialDruku wybrany }) return;
        if (!await DisplayAlertAsync("Cofnij rozpoczęcie",
            $"Cofnąć status „{wybrany.Zadanie.Nazwa}” z powrotem na Zaplanowane i zwolnić drukarkę?", "Cofnij", "Anuluj"))
            return;
        await ZmienPostepAsync(sender, StatusZadaniaDruku.Drukuje, StatusZadaniaDruku.Zaplanowane);
    }

    private async void FailClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PrzydzialDruku wybrany }) return;
        if (!await DisplayAlertAsync("Wydruk nieudany",
            $"Oznaczyć wydruk „{wybrany.Zadanie.Nazwa}” jako nieudany i zwolnić drukarkę? Będziesz mógł go ponowić lub przenieść na inną drukarkę.", "Oznacz nieudany", "Anuluj"))
            return;
        await ZmienPostepAsync(sender, StatusZadaniaDruku.Drukuje, StatusZadaniaDruku.Nieudane);
    }

    private async void RetryClicked(object? sender, EventArgs e) =>
        await ZmienPostepAsync(sender, StatusZadaniaDruku.Nieudane, StatusZadaniaDruku.Zaplanowane);

    private async void MoveUpClicked(object? sender, EventArgs e) =>
        await PrzesunWKolejceAsync(sender, -1);

    private async void MoveDownClicked(object? sender, EventArgs e) =>
        await PrzesunWKolejceAsync(sender, 1);

    private Task PrzesunWKolejceAsync(object? sender, int kierunek) =>
        WykonajAsync("Zmiana kolejności", async () =>
        {
            if (propozycja is not null || sender is not Button { CommandParameter: PrzydzialDruku wybrany }) return;
            await SprawdzAdresAsync();
            var stan = await api.PrzesunPrzydzialWKolejceAsync(wybrany.Id, wersjaKolejki, kierunek);
            zapisane = stan.Harmonogramy;
            wersjaKolejki = stan.Version;
            zaktualizowano = stan.UpdatedAt;
            PokazKolejke();
        });

    private async void MovePrinterClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Przenoszenie zadania", async () =>
        {
            if (propozycja is not null || sender is not Button { CommandParameter: PrzydzialDruku wybrany }) return;
            await SprawdzAdresAsync();
            var zrodlowy = zapisane.FirstOrDefault(x => x.ListaPrzydzialow.Any(p => p.Id == wybrany.Id));
            if (zrodlowy is null) return;

            await printerStore.LoadAsync();
            var kompatybilnosc = App.GetService<KompatybilnoscService>();
            var zgodne = printerStore.Printers
                .Where(d => d.Id != zrodlowy.DrukarkaId &&
                    d.Status != StatusDrukarki.Nieaktywna &&
                    kompatybilnosc.SprawdzKompatybilnosc(wybrany.Zadanie, d).Problemy
                        .All(p => p.Kod == KodProblemuKompatybilnosci.DrukarkaZajeta))
                .ToList();
            if (zgodne.Count == 0)
            {
                await DisplayAlertAsync("Przenoszenie zadania",
                    "Brak innej aktywnej i kompatybilnej drukarki dla tego wydruku.", "OK");
                return;
            }

            var etykiety = zgodne.Select(d =>
            {
                var status = d.Status == StatusDrukarki.Drukuje ? "Drukuje" : "Aktywna";
                return $"{d.Nazwa} ({status}, dysza {d.Parametry.SrednicaDyszy:0.##} mm)";
            }).ToArray();

            var wybor = await DisplayActionSheetAsync("Przenieś zadanie na drukarkę", "Anuluj", null, etykiety);
            var indeks = Array.IndexOf(etykiety, wybor);
            if (indeks < 0) return;

            var stan = await api.PrzeniesPrzydzialAsync(wybrany.Id, zgodne[indeks].Id, wersjaKolejki);
            zapisane = stan.Harmonogramy;
            wersjaKolejki = stan.Version;
            zaktualizowano = stan.UpdatedAt;
            PokazKolejke();
        });

    private async void BreakdownClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Awaria drukarki", async () =>
        {
            if (propozycja is not null || sender is not Button { CommandParameter: Drukarka drukarka }) return;
            await SprawdzAdresAsync();
            if (!await DisplayAlertAsync("Awaria / serwis drukarki",
                $"Wyłączyć drukarkę „{drukarka.Nazwa}” (status Nieaktywna) i automatycznie przenieść jej niezakończone zadania na pozostałe zgodne drukarki?",
                "Wyłącz i przeplanuj", "Anuluj"))
                return;

            var wynik = await api.ZglosAwarieDrukarkiAsync(drukarka.Id, wersjaKolejki);
            zapisane = wynik.Harmonogramy;
            wersjaKolejki = wynik.Version;
            zaktualizowano = wynik.UpdatedAt;
            printerStore.ZaktualizujLokalnie(wynik.Drukarka);
            PokazKolejke();

            var komunikat = $"Drukarka „{drukarka.Nazwa}” została wyłączona. Przeniesiono zadań: {wynik.Przeniesione}.";
            if (wynik.Nieprzydzielone.Count > 0)
                komunikat += "\n\nBrak zgodnej drukarki zastępczej dla:\n• " + string.Join("\n• ", wynik.Nieprzydzielone);
            await DisplayAlertAsync("Awaria drukarki", komunikat, "OK");
        });

    private Task ZmienPostepAsync(object? sender, StatusZadaniaDruku poprzedni, StatusZadaniaDruku nowy) =>
        WykonajAsync("Postęp wydruku", async () =>
        {
            if (propozycja is not null || sender is not Button { CommandParameter: PrzydzialDruku wybrany }) return;
            await SprawdzAdresAsync();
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
                    throw new InvalidOperationException("Sklep oznaczył zamówienie jako drukowane. W kolejce nie ma jeszcze zapisanego postępu.");
            }

            var wynik = await api.ZmienStatusPrzydzialuAsync(przydzial.Id, wersjaKolejki, nowy);
            zapisane = wynik.Harmonogramy;
            wersjaKolejki = wynik.Version;
            zaktualizowano = wynik.UpdatedAt;
            if (wynik.Drukarka is not null)
                printerStore.ZaktualizujLokalnie(wynik.Drukarka);
            PokazKolejke();
        });

    private async void SyncClicked(object? sender, EventArgs e) =>
        await WykonajAsync("Synchronizacja statusów", async () =>
        {
            var adres = await SprawdzAdresAsync();
            WymagajLogowania();
            var aktualnyStan = await api.PobierzKolejkeAsync();
            zapisane = aktualnyStan.Harmonogramy;
            wersjaKolejki = aktualnyStan.Version;
            zaktualizowano = aktualnyStan.UpdatedAt;

            var przydzialy = ProdukcjaService.Przydzialy(zapisane).ToList();
            var aktualne = await zamowienia.OdswiezZamowieniaAsync();
            await SprawdzAdresAsync();
            var potwierdzoneStatusy = aktualne.ToDictionary(x => x.Id, x => x.Status);
            var zmiany = aktualne
                .Select(x => (Order: x, Status: ProdukcjaService.StatusDoWyslania(x, przydzialy)))
                .Where(x => x.Status is not null).ToList();
            if (zmiany.Count == 0)
            {
                var ukryte = await OdswiezWidocznoscAsync(potwierdzoneStatusy);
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

            var zleceniaZmian = zmiany
                .Select(x => new ZmianaStatusuZamowieniaApi(x.Order.Id, x.Status!))
                .ToList();
            var wyslane = 0;
            string? pierwszyBlad = null;
            try
            {
                foreach (var paczka in zleceniaZmian.Chunk(100))
                {
                    var wyniki = await zamowienia.ZmienStatusyAsync(adres, paczka);
                    foreach (var wynik in wyniki)
                    {
                        if (wynik.Success)
                        {
                            potwierdzoneStatusy[wynik.Id] = wynik.Status;
                            wyslane++;
                        }
                        else
                        {
                            pierwszyBlad ??= wynik.Error;
                        }
                    }
                }
            }
            catch (ApiException ex)
            {
                await OdswiezWidocznoscAsync(potwierdzoneStatusy);
                throw new ApiException($"Wysłano {wyslane} z {zmiany.Count} zmian. {ex.Message} Możesz ponowić synchronizację.", innerException: ex);
            }
            var zakonczone = await OdswiezWidocznoscAsync(potwierdzoneStatusy);
            if (wyslane < zmiany.Count)
                throw new ApiException($"Wysłano {wyslane} z {zmiany.Count} zmian. {pierwszyBlad ?? "Część zmian nie powiodła się."} Możesz ponowić synchronizację.");
            await DisplayAlertAsync("Synchronizacja",
                $"Zaktualizowano zamówienia: {wyslane}. Ukryto zakończone wydruki: {zakonczone}.", "OK");
        });

    private async Task<int> OdswiezWidocznoscAsync(IReadOnlyDictionary<int, string> statusySklepu)
    {
        var uaktualnione = ProdukcjaService.UkryjZsynchronizowane(zapisane, statusySklepu);
        var ukryte = ProdukcjaService.Przydzialy(zapisane).Count(ProdukcjaService.WidocznyWKolejce) -
            ProdukcjaService.Przydzialy(uaktualnione).Count(ProdukcjaService.WidocznyWKolejce);
        if (ukryte > 0)
        {
            var zapisany = await api.ZapiszKolejkeAsync(wersjaKolejki, uaktualnione);
            zapisane = zapisany.Harmonogramy;
            wersjaKolejki = zapisany.Version;
            zaktualizowano = zapisany.UpdatedAt;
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
            .Select(h =>
            {
                var drukarka = printerStore.Printers.FirstOrDefault(x => x.Id == h.DrukarkaId);
                return new HarmonogramDrukarkiViewModel(
                    drukarka ?? new Drukarka { Nazwa = "Usunięta drukarka", Status = StatusDrukarki.Nieaktywna },
                    h, propozycja is null, drukarka is not null);
            }).ToList();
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
        ImportLocalQueueButton.IsVisible = propozycja is null && wersjaKolejki == 0 &&
            zapisane.Count == 0 && sklep is not null && produkcja.MaLokalnyPlik(sklep);
        GeneratedAtLabel.Text = propozycja is not null
            ? $"Plan obliczony: {propozycja.Utworzono:dd.MM.yyyy HH:mm}"
            : zaktualizowano is { } czas
                ? $"Zsynchronizowano (v{wersjaKolejki}): {czas.ToLocalTime():dd.MM.yyyy HH:mm}"
                : "";
        StateLabel.Text = propozycja is not null
            ? $"Propozycja · nowe przydziały: {propozycja.LiczbaPrzydzielonych} · bez drukarki: {Nieprzydzielone.Count}"
            : Harmonogramy.Count > 0 ? "Wspólna kolejka konta" : "Brak wydruków w kolejce.";

        var wszystkieWidoczne = ProdukcjaService.Przydzialy(harmonogramy).Where(ProdukcjaService.WidocznyWKolejce).ToList();
        var liczbaNieudanych = wszystkieWidoczne.Count(x => x.Zadanie.Status == StatusZadaniaDruku.Nieudane);
        var liczbaPoTerminie = wszystkieWidoczne.Count(x =>
            x.Zadanie.Status == StatusZadaniaDruku.Zaplanowane &&
            x.Zadanie.Zamowienie.TerminRealizacji is { } termin &&
            !planner.SprawdzTermin(x, termin).CzyWTerminie);
        var alerty = new List<string>();
        if (liczbaNieudanych > 0)
            alerty.Add($"Nieudane wydruki wymagające decyzji: {liczbaNieudanych}");
        if (liczbaPoTerminie > 0)
            alerty.Add($"Zadania przekraczające termin realizacji: {liczbaPoTerminie}");
        AlertBanner.IsVisible = alerty.Count > 0;
        AlertBannerLabel.Text = string.Join(" • ", alerty);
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
            throw new ApiException("Zaloguj się do konta kalkulatora.");
    }

    private async Task WykonajAsync(string tytul, Func<Task> akcja)
    {
        if (busy) return;
        busy = true;
        BusyIndicator.IsVisible = BusyIndicator.IsRunning = true;
        try { await akcja(); }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            await DisplayAlertAsync(tytul, ex.Message, "Odśwież");
            try { await WczytajAsync(); } catch (ApiException) { }
        }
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
