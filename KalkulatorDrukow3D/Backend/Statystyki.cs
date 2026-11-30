using KalkulatorDrukow3D.Models;

sealed record WpisHistoriiWydruku(
    Guid Id,
    Guid DrukarkaId,
    string DrukarkaNazwa,
    string NumerZamowienia,
    string NazwaZadania,
    string Material,
    int LiczbaSztuk,
    int CzasMinut,
    StatusZadaniaDruku Status,
    DateTimeOffset Zakonczono);

sealed record StatystykaDrukarki(
    Guid DrukarkaId,
    string Nazwa,
    int Ukonczone,
    int Nieudane,
    double GodzinyDruku,
    double UdzialProcent);

sealed record StatystykaMaterialu(
    string Material,
    int LiczbaWydrukow,
    double GodzinyDruku);

sealed record StatystykiProdukcji(
    int Dni,
    int LacznieWydrukow,
    int Ukonczone,
    int Nieudane,
    double SkutecznoscProcent,
    double LacznyCzasGodzin,
    int LacznaLiczbaSztuk,
    List<StatystykaDrukarki> Drukarki,
    List<StatystykaMaterialu> Materialy,
    List<WpisHistoriiWydruku> OstatnieWpisy);

static class StatystykiLogika
{
    public static StatystykiProdukcji Zbuduj(int dni, IReadOnlyList<WpisHistoriiWydruku> wpisy)
    {
        var ukonczone = wpisy.Count(x => x.Status == StatusZadaniaDruku.Ukonczone);
        var nieudane = wpisy.Count(x => x.Status == StatusZadaniaDruku.Nieudane);
        var lacznie = ukonczone + nieudane;
        var skutecznosc = lacznie > 0 ? Math.Round(ukonczone * 100.0 / lacznie, 1) : 100.0;
        var laczneMinuty = wpisy.Sum(x => Math.Max(0, x.CzasMinut));
        var laczneGodziny = Math.Round(laczneMinuty / 60.0, 2);
        var laczneSztuki = wpisy.Where(x => x.Status == StatusZadaniaDruku.Ukonczone).Sum(x => Math.Max(0, x.LiczbaSztuk));

        var drukarki = wpisy
            .GroupBy(x => x.DrukarkaId)
            .Select(g =>
            {
                var nazwa = g.OrderByDescending(x => x.Zakonczono).First().DrukarkaNazwa;
                var minuty = g.Sum(x => Math.Max(0, x.CzasMinut));
                var udzial = laczneMinuty > 0 ? Math.Round(minuty * 100.0 / laczneMinuty, 1) : 0.0;
                return new StatystykaDrukarki(
                    g.Key,
                    nazwa,
                    g.Count(x => x.Status == StatusZadaniaDruku.Ukonczone),
                    g.Count(x => x.Status == StatusZadaniaDruku.Nieudane),
                    Math.Round(minuty / 60.0, 2),
                    udzial);
            })
            .OrderByDescending(x => x.GodzinyDruku)
            .ThenBy(x => x.Nazwa, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var materialy = wpisy
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Material) ? "Inny" : x.Material.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new StatystykaMaterialu(
                g.First().Material,
                g.Count(),
                Math.Round(g.Sum(x => Math.Max(0, x.CzasMinut)) / 60.0, 2)))
            .OrderByDescending(x => x.GodzinyDruku)
            .ThenByDescending(x => x.LiczbaWydrukow)
            .ToList();

        var ostatnie = wpisy
            .OrderByDescending(x => x.Zakonczono)
            .Take(30)
            .ToList();

        return new(dni, lacznie, ukonczone, nieudane, skutecznosc, laczneGodziny, laczneSztuki, drukarki, materialy, ostatnie);
    }
}
