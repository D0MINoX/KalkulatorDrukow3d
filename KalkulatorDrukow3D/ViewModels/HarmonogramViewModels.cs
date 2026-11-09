using System.Globalization;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.ViewModels;

public sealed class HarmonogramDrukarkiViewModel
{
    public HarmonogramDrukarkiViewModel(Drukarka drukarka, Harmonogram harmonogram)
    {
        Nazwa = drukarka.Nazwa;
        Model = drukarka.Model;
        Przydzialy = harmonogram.ListaPrzydzialow
            .OrderBy(x => x.DataRozpoczecia)
            .Select(x => new PrzydzialKolejkiViewModel(x))
            .ToList();
    }

    public string Nazwa { get; }
    public string Model { get; }
    public IReadOnlyList<PrzydzialKolejkiViewModel> Przydzialy { get; }
    public string Podsumowanie => $"{Przydzialy.Count} zadań • {FormatDuration(TimeSpan.FromTicks(Przydzialy.Sum(x => x.Czas.Ticks)))}";

    private static string FormatDuration(TimeSpan time) =>
        $"{(int)time.TotalHours} h {time.Minutes} min";
}

public sealed class PrzydzialKolejkiViewModel
{
    public PrzydzialKolejkiViewModel(PrzydzialDruku przydzial)
    {
        Przydzial = przydzial;
        Czas = przydzial.DataZakonczenia - przydzial.DataRozpoczecia;
    }

    public PrzydzialDruku Przydzial { get; }
    public TimeSpan Czas { get; }
    public string NumerZamowienia => Przydzial.Zadanie.Zamowienie.NumerZewnetrzny;
    public string NazwaZadania => Przydzial.Zadanie.Nazwa;
    public string TerminOpis => $"{Przydzial.DataRozpoczecia.ToLocalTime():dd.MM HH:mm} → {Przydzial.DataZakonczenia.ToLocalTime():dd.MM HH:mm}";
    public string CzasOpis => Czas.TotalHours >= 1
        ? string.Create(CultureInfo.CurrentCulture, $"{(int)Czas.TotalHours} h {Czas.Minutes} min")
        : string.Create(CultureInfo.CurrentCulture, $"{Czas.Minutes} min");
    public string IloscOpis => $"{Przydzial.Zadanie.LiczbaSztuk} szt.";
    public string WymaganiaOpis
    {
        get
        {
            var zadanie = Przydzial.Zadanie;
            var materialy = zadanie.WymaganeMaterialy is { Count: > 0 }
                ? string.Join("/", zadanie.WymaganeMaterialy)
                : zadanie.Material;
            var elementy = new List<string> { materialy };
            if (zadanie.WymaganaSrednicaDyszy is { } dysza)
                elementy.Add($"dysza {dysza:0.##} mm");
            if (zadanie.LiczbaKolorow > 1)
                elementy.Add($"{zadanie.LiczbaKolorow} kolory");
            if (zadanie.WymagaZamknietejKomory)
                elementy.Add("zamknięta komora");
            return string.Join(" • ", elementy);
        }
    }
    public string PoraOpis => CzyStartNocny(Przydzial.DataRozpoczecia.ToLocalTime()) ? "START NOCNY" : "START DZIENNY";

    private static bool CzyStartNocny(DateTimeOffset data) => data.Hour >= 22 || data.Hour < 8;
}

public sealed class NieprzydzieloneZadanieViewModel(NieprzydzieloneZadanie source)
{
    public string NumerZamowienia => source.Zadanie.Zamowienie.NumerZewnetrzny;
    public string NazwaZadania => source.Zadanie.Nazwa;
    public string Powod => source.Powod;
}

public sealed class OstrzezeniePlanowaniaViewModel(OstrzezeniePlanowania source)
{
    public string Naglowek => $"{source.Zadanie.Zamowienie.NumerZewnetrzny} • {source.Zadanie.Nazwa}";
    public string Opis => source.Opis;
}
