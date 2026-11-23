using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class HarmonogramService(KompatybilnoscService kompatybilnoscService)
{
    private const double KaraZaPrzekroczenieGodziny = 1_000_000;

    public WynikPlanowania UtworzOptymalnaKolejke(
        IReadOnlyCollection<ZleceniePlanowania> zlecenia,
        IReadOnlyCollection<Drukarka> drukarki,
        DateTimeOffset poczatekPlanowania,
        OpcjePlanowania? opcje = null)
    {
        ArgumentNullException.ThrowIfNull(zlecenia);
        ArgumentNullException.ThrowIfNull(drukarki);
        opcje ??= new OpcjePlanowania();
        SprawdzOpcje(opcje);

        var dostepneDrukarki = drukarki
            .Where(x => x.Status == StatusDrukarki.Aktywna)
            .OrderBy(x => x.Nazwa, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var harmonogramy = dostepneDrukarki.ToDictionary(
            x => x.Id,
            x => new Harmonogram { DrukarkaId = x.Id });
        var nieprzydzielone = new List<NieprzydzieloneZadanie>();
        var ostrzezenia = new List<OstrzezeniePlanowania>();

        foreach (var zlecenie in zlecenia
                     .Where(x => x.Zamowienie.Status is not StatusZamowienia.Anulowane and not StatusZamowienia.Zrealizowane)
                     .OrderBy(x => WyznaczTermin(x, opcje))
                     .ThenBy(x => x.DataUtworzenia)
                     .ThenBy(x => x.Zamowienie.NumerZewnetrzny, StringComparer.OrdinalIgnoreCase))
        {
            var termin = WyznaczTermin(zlecenie, opcje);
            var zadania = zlecenie.Zadania
                .Where(x => x.Status is not StatusZadaniaDruku.Anulowane and not StatusZadaniaDruku.Ukonczone)
                .Select(x => new
                {
                    Zadanie = x,
                    Kompatybilne = dostepneDrukarki
                        .Where(d => kompatybilnoscService.SprawdzKompatybilnosc(x, d).JestKompatybilna)
                        .ToList()
                })
                .OrderBy(x => x.Kompatybilne.Count)
                .ThenByDescending(x => Zlozonosc(x.Zadanie))
                .ThenByDescending(x => x.Zadanie.CzasDruku)
                .ThenBy(x => x.Zadanie.Nazwa, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            foreach (var pozycja in zadania)
            {
                var zadanie = pozycja.Zadanie;
                if (zadanie.CzasDruku is not { } czas || czas <= TimeSpan.Zero)
                {
                    nieprzydzielone.Add(new()
                    {
                        Zadanie = zadanie,
                        Powod = "Brak poprawnego czasu druku z wyceny."
                    });
                    continue;
                }

                if (pozycja.Kompatybilne.Count == 0)
                {
                    nieprzydzielone.Add(new()
                    {
                        Zadanie = zadanie,
                        Powod = ZbudujPowodBrakuZgodnosci(zadanie, drukarki)
                    });
                    continue;
                }

                var kandydaci = pozycja.Kompatybilne
                    .SelectMany(drukarka => UtworzKandydatow(
                        zadanie,
                        drukarka,
                        harmonogramy[drukarka.Id],
                        poczatekPlanowania,
                        termin,
                        opcje))
                    .OrderBy(x => x.Wynik)
                    .ThenBy(x => x.Start)
                    .ThenBy(x => x.Drukarka.Nazwa, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                var wybrany = kandydaci[0];
                var zaplanowaneZadanie = zadanie with { Status = StatusZadaniaDruku.Zaplanowane };
                harmonogramy[wybrany.Drukarka.Id].DodajPrzydzial(new PrzydzialDruku(
                    wybrany.Start,
                    wybrany.Start + czas)
                {
                    Zadanie = zaplanowaneZadanie
                });

                if (wybrany.Start > termin)
                {
                    var opoznienie = wybrany.Start - termin;
                    ostrzezenia.Add(new()
                    {
                        Zadanie = zaplanowaneZadanie,
                        Opis = zlecenie.Zamowienie.TerminRealizacji is not null
                            ? $"Start przekracza termin realizacji o {FormatujCzas(opoznienie)}."
                            : $"Start przekracza cel 48 h o {FormatujCzas(opoznienie)}."
                    });
                }

                if (zadanie.IdPozycjiSklepu is int idPozycji && zlecenie.PozycjeBezFilamentu.Contains(idPozycji))
                {
                    ostrzezenia.Add(new()
                    {
                        Zadanie = zaplanowaneZadanie,
                        Opis = "Brak filamentu na magazynie — potwierdź dostępność przed uruchomieniem wydruku."
                    });
                }
            }
        }

        foreach (var harmonogram in harmonogramy.Values)
            harmonogram.ListaPrzydzialow.Sort((a, b) => a.DataRozpoczecia.CompareTo(b.DataRozpoczecia));

        return new WynikPlanowania
        {
            Utworzono = poczatekPlanowania,
            Harmonogramy = harmonogramy.Values
                .Where(x => x.ListaPrzydzialow.Count > 0)
                .OrderBy(x => x.ListaPrzydzialow[0].DataRozpoczecia)
                .ThenBy(x => dostepneDrukarki.First(d => d.Id == x.DrukarkaId).Nazwa)
                .ToList(),
            Nieprzydzielone = nieprzydzielone,
            Ostrzezenia = ostrzezenia
        };
    }

    private IEnumerable<KandydatPrzydzialu> UtworzKandydatow(
        ZadanieDruku zadanie,
        Drukarka drukarka,
        Harmonogram harmonogram,
        DateTimeOffset poczatekPlanowania,
        DateTimeOffset termin,
        OpcjePlanowania opcje)
    {
        var czas = zadanie.CzasDruku!.Value;
        var ostatnieTegoZamowienia = harmonogram.ListaPrzydzialow
            .Where(x => x.Zadanie.Zamowienie.Id == zadanie.Zamowienie.Id)
            .OrderByDescending(x => x.DataZakonczenia)
            .FirstOrDefault();
        var najwczesniej = ostatnieTegoZamowienia?.DataZakonczenia ?? poczatekPlanowania;
        var startBezCzekania = ZnajdzPierwszeOkno(harmonogram, najwczesniej, czas);
        var starty = new HashSet<DateTimeOffset> { startBezCzekania };

        if (czas >= opcje.DlugieZadanieOd)
        {
            var noc = NajblizszyPoczatekNocy(najwczesniej, opcje.PoczatekNocy);
            for (var i = 0; i < opcje.LiczbaNocyDoSprawdzenia; i++)
            {
                var startNocny = ZnajdzPierwszeOkno(harmonogram, noc.AddDays(i), czas);
                if (CzyNoc(startNocny, opcje))
                    starty.Add(startNocny);
            }
        }

        foreach (var start in starty)
        {
            var wynik = ObliczWynik(
                zadanie,
                drukarka,
                harmonogram,
                start,
                czas,
                poczatekPlanowania,
                termin,
                ostatnieTegoZamowienia,
                opcje);
            yield return new(drukarka, start, wynik);
        }
    }

    private static double ObliczWynik(
        ZadanieDruku zadanie,
        Drukarka drukarka,
        Harmonogram harmonogram,
        DateTimeOffset start,
        TimeSpan czas,
        DateTimeOffset poczatekPlanowania,
        DateTimeOffset termin,
        PrzydzialDruku? ostatnieTegoZamowienia,
        OpcjePlanowania opcje)
    {
        var opoznienie = Math.Max(0, (start - termin).TotalHours);
        var oczekiwanie = Math.Max(0, (start - poczatekPlanowania).TotalHours);
        var wynik = opoznienie * KaraZaPrzekroczenieGodziny + oczekiwanie * 100;

        if (czas >= opcje.DlugieZadanieOd && !CzyNoc(start, opcje))
            wynik += 2400;

        if (!zadanie.WymagaZamknietejKomory && drukarka.Parametry.ZamknietaKomora)
            wynik += 700;
        if (zadanie.LiczbaKolorow <= 1 && drukarka.Parametry.Wielokolor)
            wynik += 700;
        else if (zadanie.LiczbaKolorow > 1)
            wynik += Math.Max(0, drukarka.Parametry.IloscSzpul - zadanie.LiczbaKolorow) * 25;

        wynik += Math.Max(0, drukarka.Parametry.Materialy.Count - 1) * 8;

        if (zadanie.WymaganaSrednicaDyszy is { } wymaganaDysza &&
            drukarka.Parametry.SrednicaDyszy == wymaganaDysza)
            wynik -= 120;

        if (ostatnieTegoZamowienia is not null && ostatnieTegoZamowienia.DataZakonczenia == start)
            wynik -= 400;
        if (harmonogram.ListaPrzydzialow.LastOrDefault(x => x.DataZakonczenia <= start) is { } poprzedni &&
            poprzedni.DataZakonczenia == start &&
            poprzedni.Zadanie.Zamowienie.Id == zadanie.Zamowienie.Id)
            wynik -= 250;

        return wynik;
    }

    private static DateTimeOffset ZnajdzPierwszeOkno(
        Harmonogram harmonogram,
        DateTimeOffset od,
        TimeSpan czas)
    {
        var start = od;
        foreach (var przydzial in harmonogram.ListaPrzydzialow.OrderBy(x => x.DataRozpoczecia))
        {
            if (start + czas <= przydzial.DataRozpoczecia)
                return start;
            if (start < przydzial.DataZakonczenia)
                start = przydzial.DataZakonczenia;
        }
        return start;
    }

    private static DateTimeOffset NajblizszyPoczatekNocy(DateTimeOffset od, TimeOnly poczatekNocy)
    {
        var dzisiaj = new DateTimeOffset(
            od.Year, od.Month, od.Day,
            poczatekNocy.Hour, poczatekNocy.Minute, poczatekNocy.Second,
            od.Offset);
        return od <= dzisiaj ? dzisiaj : dzisiaj.AddDays(1);
    }

    private static bool CzyNoc(DateTimeOffset data, OpcjePlanowania opcje)
    {
        var czas = TimeOnly.FromDateTime(data.DateTime);
        return opcje.PoczatekNocy > opcje.KoniecNocy
            ? czas >= opcje.PoczatekNocy || czas < opcje.KoniecNocy
            : czas >= opcje.PoczatekNocy && czas < opcje.KoniecNocy;
    }

    private string ZbudujPowodBrakuZgodnosci(ZadanieDruku zadanie, IReadOnlyCollection<Drukarka> drukarki)
    {
        if (drukarki.Count == 0)
            return "Nie dodano żadnej drukarki.";
        if (drukarki.All(x => x.Status != StatusDrukarki.Aktywna))
            return "Brak aktywnej i wolnej drukarki.";

        var problemy = drukarki
            .Where(x => x.Status == StatusDrukarki.Aktywna)
            .SelectMany(x => kompatybilnoscService.SprawdzKompatybilnosc(zadanie, x).Problemy)
            .Select(x => x.Opis)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();
        return problemy.Count > 0 ? string.Join(" ", problemy) : "Nie znaleziono zgodnej drukarki.";
    }

    private static DateTimeOffset WyznaczTermin(ZleceniePlanowania zlecenie, OpcjePlanowania opcje) =>
        zlecenie.Zamowienie.TerminRealizacji ?? (zlecenie.DataUtworzenia + opcje.MaksymalnyCzasOczekiwania);

    private static int Zlozonosc(ZadanieDruku zadanie) =>
        (zadanie.WymagaZamknietejKomory ? 100 : 0) +
        (zadanie.LiczbaKolorow > 1 ? 50 + zadanie.LiczbaKolorow : 0);

    private static void SprawdzOpcje(OpcjePlanowania opcje)
    {
        if (opcje.MaksymalnyCzasOczekiwania <= TimeSpan.Zero)
            throw new ArgumentException("Maksymalny czas oczekiwania musi być dodatni.", nameof(opcje));
        if (opcje.DlugieZadanieOd <= TimeSpan.Zero)
            throw new ArgumentException("Próg długiego zadania musi być dodatni.", nameof(opcje));
        if (opcje.LiczbaNocyDoSprawdzenia <= 0)
            throw new ArgumentException("Liczba analizowanych nocy musi być dodatnia.", nameof(opcje));
    }

    private static string FormatujCzas(TimeSpan czas) =>
        $"{(int)czas.TotalHours} h {czas.Minutes} min";

    private sealed record KandydatPrzydzialu(Drukarka Drukarka, DateTimeOffset Start, double Wynik);
}
