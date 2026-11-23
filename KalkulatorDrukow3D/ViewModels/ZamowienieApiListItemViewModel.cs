using System.Globalization;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D.ViewModels;

public sealed class ZamowienieApiListItemViewModel
{
    public ZamowienieApiListItemViewModel(ZamowienieApi source)
    {
        Source = source;
        Zamowienie = SklepOrderMapper.ToOrder(source);
        Pozycje = source.Items.Select(item => new PozycjaApiListItemViewModel(item, Zamowienie)).ToList();
    }

    public ZamowienieApi Source { get; }
    public Zamowienie Zamowienie { get; }
    public IReadOnlyList<PozycjaApiListItemViewModel> Pozycje { get; }
    public string Numer => Source.OrderNumber;
    public string Data => Source.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy, HH:mm");
    public string StatusOpis => TranslateStatus(Source.Status);
    public string Podsumowanie => $"{Pozycje.Count} poz. • {Pozycje.Sum(x => x.Zadanie.LiczbaSztuk)} szt. • {Source.TotalPrice:N2} zł";
    public string KolejkaOpis => IsProductionOrder(Source.Status)
        ? "Gotowe do uwzględnienia w kolejce"
        : "Poza aktywną kolejką produkcyjną";
    public bool MaBrakujaceWymiary => Pozycje.Any(x => !x.MaKompletWymiarow);

    public static bool IsProductionOrder(string status) =>
        status.Equals("Paid", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("Accepted", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("Printing", StringComparison.OrdinalIgnoreCase);

    private static string TranslateStatus(string status) => status.ToUpperInvariant() switch
    {
        "NEW" => "Nowe",
        "AWAITINGPAYMENT" => "Oczekuje na płatność",
        "PAID" => "Opłacone",
        "ACCEPTED" => "Przyjęte",
        "PRINTING" => "W druku",
        "READY" => "Gotowe",
        "SHIPPED" => "Wysłane",
        "COMPLETED" => "Zakończone",
        "CANCELLED" => "Anulowane",
        _ => string.IsNullOrWhiteSpace(status) ? "Nieznany" : status
    };
}

public sealed class PozycjaApiListItemViewModel
{
    public PozycjaApiListItemViewModel(PozycjaZamowieniaApi source, Zamowienie order)
    {
        Source = source;
        Zadanie = SklepOrderMapper.ToPrintTask(source, order);
    }

    public PozycjaZamowieniaApi Source { get; }
    public ZadanieDruku Zadanie { get; }
    public string Nazwa => Zadanie.Nazwa;
    public string MaterialOpis => $"{Source.MaterialName} • {Source.ColorName} • dysza {Source.NozzleDiameter:0.##} mm";
    public string UstawieniaOpis => $"Warstwa {Source.LayerHeight:0.##} mm • wypełnienie {Source.Infill}% {Source.InfillPattern}";
    public string IloscOpis => $"{Zadanie.LiczbaSztuk} szt. • {Source.WeightGrams * Zadanie.LiczbaSztuk:0.#} g";
    public string CzasOpis => Zadanie.CzasDruku is { } time
        ? $"Czas łącznie: {FormatDuration(time)}"
        : "Brak czasu druku";
    public string KoloryOpis => Zadanie.LiczbaKolorow > 1 ? $"{Zadanie.LiczbaKolorow} kolory" : "Jeden kolor";
    public bool MaKompletWymiarow => Source.SizeX > 0 && Source.SizeY > 0 && Source.SizeZ > 0;
    public string WymiaryOpis => MaKompletWymiarow
        ? $"{Source.SizeX:0.##} × {Source.SizeY:0.##} × {Source.SizeZ:0.##} mm"
        : "Brak wymiarów modelu";
    public bool MaUwageMagazynowa => !Source.FilamentInStock || Source.ExtraLeadTimeDays > 0;
    public string UwagaMagazynowaOpis
    {
        get
        {
            var czesci = new List<string>();
            if (!Source.FilamentInStock)
                czesci.Add("Brak filamentu na magazynie");
            if (Source.ExtraLeadTimeDays > 0)
                czesci.Add($"dodatkowy czas realizacji: +{Source.ExtraLeadTimeDays} dni");
            return string.Join(" • ", czesci);
        }
    }

    private static string FormatDuration(TimeSpan time)
    {
        var totalHours = (int)Math.Floor(time.TotalHours);
        return totalHours > 0
            ? string.Create(CultureInfo.CurrentCulture, $"{totalHours} h {time.Minutes} min")
            : string.Create(CultureInfo.CurrentCulture, $"{time.Minutes} min");
    }
}
