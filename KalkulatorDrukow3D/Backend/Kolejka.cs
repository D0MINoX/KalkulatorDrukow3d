using System.Security.Cryptography;
using System.Text;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;

sealed record StanKolejki(int Version, DateTimeOffset? UpdatedAt, List<Harmonogram> Harmonogramy);

sealed record WynikZmianyStatusuPrzydzialu(
    int Version,
    DateTimeOffset UpdatedAt,
    List<Harmonogram> Harmonogramy,
    Drukarka? Drukarka);

sealed record WynikAwariiDrukarki(
    int Version,
    DateTimeOffset UpdatedAt,
    List<Harmonogram> Harmonogramy,
    Drukarka Drukarka,
    int Przeniesione,
    List<string> Nieprzydzielone);

sealed record WynikPrzejsciaPrzydzialu(
    List<Harmonogram> Harmonogramy,
    Guid DrukarkaId,
    Drukarka? ZaktualizowanaDrukarka);

sealed record WynikObslugiAwarii(
    List<Harmonogram> Harmonogramy,
    Drukarka ZaktualizowanaDrukarka,
    int Przeniesione,
    List<string> Nieprzydzielone);

sealed class KonfliktWersjiException(string message) : Exception(message);
sealed class NieZnalezionoException(string message) : Exception(message);
sealed class BladKolejkiException(string message) : Exception(message);

static class KolejkaLogika
{
    public static string HashSklepu(string sklepUrl) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sklepUrl.Trim().TrimEnd('/'))));

    public static List<Harmonogram> WalidujHarmonogramy(IReadOnlyList<Harmonogram>? harmonogramy)
    {
        if (harmonogramy is null)
            throw new BladKolejkiException("Brak listy harmonogramów.");
        if (harmonogramy.Count > 200)
            throw new BladKolejkiException("Przekroczono maksymalną liczbę harmonogramów (200).");

        var uzyteDrukarki = new HashSet<Guid>();
        var uzytePrzydzialy = new HashSet<Guid>();
        var znormalizowane = new List<Harmonogram>(harmonogramy.Count);

        foreach (var h in harmonogramy)
        {
            if (h is null || h.Id == Guid.Empty || h.DrukarkaId == Guid.Empty || h.ListaPrzydzialow is null)
                throw new BladKolejkiException("Harmonogram zawiera nieprawidłowe dane.");
            if (!uzyteDrukarki.Add(h.DrukarkaId))
                throw new BladKolejkiException("Drukarka może mieć tylko jeden harmonogram w kolejce.");

            var sprawdzone = new Harmonogram { Id = h.Id, DrukarkaId = h.DrukarkaId };
            var liczbaWToku = 0;
            foreach (var p in h.ListaPrzydzialow.OrderBy(x => x.DataRozpoczecia))
            {
                if (p is null || p.Id == Guid.Empty || p.Zadanie is null || p.Zadanie.Zamowienie is null)
                    throw new BladKolejkiException("Przydział druku zawiera nieprawidłowe dane.");
                if (!Enum.IsDefined(p.Zadanie.Status) || !Enum.IsDefined(p.Zadanie.Zamowienie.Status))
                    throw new BladKolejkiException("Nieprawidłowy status zadania lub zamówienia.");
                if (!uzytePrzydzialy.Add(p.Id))
                    throw new BladKolejkiException("Duplikat identyfikatora przydziału w kolejce.");
                if (p.Zadanie.Status == StatusZadaniaDruku.Drukuje && ++liczbaWToku > 1)
                    throw new BladKolejkiException("Jedna drukarka może wykonywać tylko jeden wydruk jednocześnie.");
                try { sprawdzone.DodajPrzydzial(p); }
                catch (ArgumentException ex) { throw new BladKolejkiException(ex.Message); }
            }
            znormalizowane.Add(sprawdzone);
        }

        return znormalizowane;
    }

    public static WynikPrzejsciaPrzydzialu ZmienStatusPrzydzialu(
        IReadOnlyList<Harmonogram> obecne,
        Guid przydzialId,
        StatusZadaniaDruku nowyStatus,
        Func<Guid, Drukarka?> pobierzDrukarke,
        KompatybilnoscService kompatybilnosc)
    {
        if (nowyStatus is not (StatusZadaniaDruku.Zaplanowane or StatusZadaniaDruku.Drukuje
            or StatusZadaniaDruku.Ukonczone or StatusZadaniaDruku.Nieudane))
            throw new BladKolejkiException("Dozwolone statusy przydziału to Zaplanowane, Drukuje, Ukonczone oraz Nieudane.");

        var harmonogram = obecne.FirstOrDefault(h => h.ListaPrzydzialow.Any(p => p.Id == przydzialId))
            ?? throw new NieZnalezionoException("Nie znaleziono wskazanego przydziału w kolejce.");
        var przydzial = harmonogram.ListaPrzydzialow.First(p => p.Id == przydzialId);
        var poprzedni = przydzial.Zadanie.Status;

        var przejscieDozwolone = (poprzedni, nowyStatus) switch
        {
            (StatusZadaniaDruku.Zaplanowane, StatusZadaniaDruku.Drukuje) => true,
            (StatusZadaniaDruku.Drukuje, StatusZadaniaDruku.Ukonczone) => true,
            (StatusZadaniaDruku.Drukuje, StatusZadaniaDruku.Zaplanowane) => true,
            (StatusZadaniaDruku.Drukuje, StatusZadaniaDruku.Nieudane) => true,
            (StatusZadaniaDruku.Nieudane, StatusZadaniaDruku.Zaplanowane) => true,
            _ => false
        };
        if (!przejscieDozwolone)
            throw new BladKolejkiException("Zmiana statusu nie jest dozwolona dla bieżącego stanu zadania.");

        var drukarka = pobierzDrukarke(harmonogram.DrukarkaId);
        Drukarka? zaktualizowanaDrukarka = null;

        if (nowyStatus == StatusZadaniaDruku.Drukuje)
        {
            if (drukarka is null)
                throw new BladKolejkiException("Drukarka przypisana do zadania została usunięta.");
            if (harmonogram.ListaPrzydzialow.Any(p => p.Id != przydzialId && p.Zadanie.Status == StatusZadaniaDruku.Drukuje))
                throw new BladKolejkiException("Drukarka wykonuje już inny wydruk.");
            var wynik = kompatybilnosc.SprawdzKompatybilnosc(przydzial.Zadanie, drukarka);
            if (!wynik.JestKompatybilna)
                throw new BladKolejkiException(string.Join(" ", wynik.Problemy.Select(x => x.Opis)));
            zaktualizowanaDrukarka = drukarka with { Status = StatusDrukarki.Drukuje };
        }

        var zaktualizowane = obecne.Select(h => h.Id == harmonogram.Id
            ? h with
            {
                ListaPrzydzialow = h.ListaPrzydzialow.Select(p => p.Id == przydzialId
                    ? p with { Zadanie = p.Zadanie with { Status = nowyStatus } }
                    : p).ToList()
            }
            : h).ToList();

        if (poprzedni == StatusZadaniaDruku.Drukuje && nowyStatus != StatusZadaniaDruku.Drukuje && drukarka is not null)
        {
            var harmonogramPo = zaktualizowane.First(h => h.Id == harmonogram.Id);
            var maInnyWydruk = harmonogramPo.ListaPrzydzialow.Any(p => p.Zadanie.Status == StatusZadaniaDruku.Drukuje);
            if (!maInnyWydruk && drukarka.Status == StatusDrukarki.Drukuje)
                zaktualizowanaDrukarka = drukarka with { Status = StatusDrukarki.Aktywna };
        }

        return new(zaktualizowane, harmonogram.DrukarkaId, zaktualizowanaDrukarka);
    }

    public static List<Harmonogram> PrzesunWKolejce(
        IReadOnlyList<Harmonogram> obecne,
        Guid przydzialId,
        int kierunek)
    {
        if (kierunek is not (-1 or 1))
            throw new BladKolejkiException("Kierunek przesunięcia musi wynosić -1 (w górę) lub 1 (w dół).");

        var harmonogram = obecne.FirstOrDefault(h => h.ListaPrzydzialow.Any(p => p.Id == przydzialId))
            ?? throw new NieZnalezionoException("Nie znaleziono wskazanego przydziału w kolejce.");

        var posortowane = harmonogram.ListaPrzydzialow.OrderBy(p => p.DataRozpoczecia).ToList();
        var index = posortowane.FindIndex(p => p.Id == przydzialId);
        if (posortowane[index].Zadanie.Status != StatusZadaniaDruku.Zaplanowane)
            throw new BladKolejkiException("Można zmieniać kolejność tylko zaplanowanych zadań.");

        var docelowyIndex = index + kierunek;
        if (docelowyIndex < 0 || docelowyIndex >= posortowane.Count)
            throw new BladKolejkiException("Zadanie znajduje się już na skraju kolejki tej drukarki.");
        if (posortowane[docelowyIndex].Zadanie.Status != StatusZadaniaDruku.Zaplanowane)
            throw new BladKolejkiException("Nie można przesunąć zadania przed wydruk w toku lub zakończony.");

        var iPierwszy = Math.Min(index, docelowyIndex);
        var iDrugi = Math.Max(index, docelowyIndex);
        var wczesniejszy = posortowane[iPierwszy];
        var pozniejszy = posortowane[iDrugi];

        var startPary = wczesniejszy.DataRozpoczecia;
        var czasNowegoPierwszego = pozniejszy.DataZakonczenia - pozniejszy.DataRozpoczecia;
        var czasNowegoDrugiego = wczesniejszy.DataZakonczenia - wczesniejszy.DataRozpoczecia;

        var nowyPierwszy = new PrzydzialDruku(startPary, startPary + czasNowegoPierwszego)
        {
            Id = pozniejszy.Id,
            Zadanie = pozniejszy.Zadanie,
            UkrytyPoSynchronizacji = pozniejszy.UkrytyPoSynchronizacji
        };
        var nowyDrugi = new PrzydzialDruku(startPary + czasNowegoPierwszego, startPary + czasNowegoPierwszego + czasNowegoDrugiego)
        {
            Id = wczesniejszy.Id,
            Zadanie = wczesniejszy.Zadanie,
            UkrytyPoSynchronizacji = wczesniejszy.UkrytyPoSynchronizacji
        };

        posortowane[iPierwszy] = nowyPierwszy;
        posortowane[iDrugi] = nowyDrugi;

        return obecne.Select(h => h.Id == harmonogram.Id
            ? h with { ListaPrzydzialow = posortowane }
            : h).ToList();
    }

    public static List<Harmonogram> PrzeniesPrzydzial(
        IReadOnlyList<Harmonogram> obecne,
        Guid przydzialId,
        Drukarka docelowaDrukarka,
        DateTimeOffset teraz,
        KompatybilnoscService kompatybilnosc)
    {
        var zrodlowy = obecne.FirstOrDefault(h => h.ListaPrzydzialow.Any(p => p.Id == przydzialId))
            ?? throw new NieZnalezionoException("Nie znaleziono wskazanego przydziału w kolejce.");
        var przydzial = zrodlowy.ListaPrzydzialow.First(p => p.Id == przydzialId);

        if (przydzial.Zadanie.Status is not (StatusZadaniaDruku.Zaplanowane or StatusZadaniaDruku.Nieudane))
            throw new BladKolejkiException("Można przenieść tylko zadanie zaplanowane lub nieudane.");
        if (zrodlowy.DrukarkaId == docelowaDrukarka.Id)
            throw new BladKolejkiException("Zadanie jest już przypisane do tej drukarki.");

        SprawdzZgodnoscDoKolejki(przydzial.Zadanie, docelowaDrukarka, kompatybilnosc);

        var czas = przydzial.Zadanie.CzasDruku is { } t && t > TimeSpan.Zero
            ? t
            : przydzial.DataZakonczenia - przydzial.DataRozpoczecia;

        var wynik = obecne
            .Select(h => h.Id == zrodlowy.Id
                ? h with { ListaPrzydzialow = h.ListaPrzydzialow.Where(p => p.Id != przydzialId).ToList() }
                : h with { ListaPrzydzialow = h.ListaPrzydzialow.ToList() })
            .Where(h => h.ListaPrzydzialow.Count > 0)
            .ToList();

        var docelowyHarmonogram = wynik.FirstOrDefault(h => h.DrukarkaId == docelowaDrukarka.Id);
        if (docelowyHarmonogram is null)
        {
            docelowyHarmonogram = new Harmonogram { DrukarkaId = docelowaDrukarka.Id };
            wynik.Add(docelowyHarmonogram);
        }

        var start = ZnajdzPierwszeOkno(docelowyHarmonogram, teraz, czas);
        var przeniesiony = new PrzydzialDruku(start, start + czas)
        {
            Id = przydzial.Id,
            Zadanie = przydzial.Zadanie with { Status = StatusZadaniaDruku.Zaplanowane },
            UkrytyPoSynchronizacji = false
        };
        docelowyHarmonogram.DodajPrzydzial(przeniesiony);
        docelowyHarmonogram.ListaPrzydzialow.Sort((a, b) => a.DataRozpoczecia.CompareTo(b.DataRozpoczecia));
        return wynik;
    }

    public static WynikObslugiAwarii ObsluzAwarieDrukarki(
        IReadOnlyList<Harmonogram> obecne,
        Drukarka awaryjnaDrukarka,
        IReadOnlyList<Drukarka> wszystkieDrukarki,
        DateTimeOffset teraz,
        KompatybilnoscService kompatybilnosc)
    {
        var wylaczona = awaryjnaDrukarka with { Status = StatusDrukarki.Nieaktywna };
        var kandydatki = wszystkieDrukarki
            .Where(d => d.Id != awaryjnaDrukarka.Id && d.Status != StatusDrukarki.Nieaktywna)
            .OrderBy(d => d.Nazwa, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var zrodlowy = obecne.FirstOrDefault(h => h.DrukarkaId == awaryjnaDrukarka.Id);
        if (zrodlowy is null)
            return new(obecne.ToList(), wylaczona, 0, []);

        var doPrzeniesienia = zrodlowy.ListaPrzydzialow
            .Where(p => p.Zadanie.Status is StatusZadaniaDruku.Drukuje or StatusZadaniaDruku.Zaplanowane or StatusZadaniaDruku.Nieudane)
            .OrderBy(p => p.DataRozpoczecia)
            .ToList();
        var pozostaleUkonczone = zrodlowy.ListaPrzydzialow
            .Where(p => p.Zadanie.Status == StatusZadaniaDruku.Ukonczone)
            .ToList();

        var robocze = obecne
            .Where(h => h.DrukarkaId != awaryjnaDrukarka.Id)
            .Select(h => h with { ListaPrzydzialow = h.ListaPrzydzialow.ToList() })
            .ToList();
        var zachowaneAwaryjne = new List<PrzydzialDruku>(pozostaleUkonczone);

        var przeniesione = 0;
        var nieprzydzielone = new List<string>();

        foreach (var przydzial in doPrzeniesienia)
        {
            var czas = przydzial.Zadanie.CzasDruku is { } t && t > TimeSpan.Zero
                ? t
                : przydzial.DataZakonczenia - przydzial.DataRozpoczecia;

            var zgodne = kandydatki
                .Where(d => CzyZgodnaDoKolejki(przydzial.Zadanie, d, kompatybilnosc))
                .Select(d =>
                {
                    var h = robocze.FirstOrDefault(x => x.DrukarkaId == d.Id);
                    var start = h is null ? teraz : ZnajdzPierwszeOkno(h, teraz, czas);
                    var karaSpecjalizacji =
                        (!przydzial.Zadanie.WymagaZamknietejKomory && d.Parametry.ZamknietaKomora ? 1 : 0) +
                        (przydzial.Zadanie.LiczbaKolorow <= 1 && d.Parametry.Wielokolor ? 1 : 0);
                    return (Drukarka: d, Harmonogram: h, Start: start, Kara: karaSpecjalizacji);
                })
                .OrderBy(x => x.Start)
                .ThenBy(x => x.Kara)
                .ThenBy(x => x.Drukarka.Nazwa, StringComparer.CurrentCultureIgnoreCase)
                .FirstOrDefault();

            if (zgodne.Drukarka is null)
            {
                zachowaneAwaryjne.Add(przydzial with
                {
                    Zadanie = przydzial.Zadanie with { Status = StatusZadaniaDruku.Nieudane }
                });
                nieprzydzielone.Add($"{przydzial.Zadanie.Zamowienie.NumerZewnetrzny} • {przydzial.Zadanie.Nazwa}");
                continue;
            }

            var docelowy = zgodne.Harmonogram;
            if (docelowy is null)
            {
                docelowy = new Harmonogram { DrukarkaId = zgodne.Drukarka.Id };
                robocze.Add(docelowy);
            }

            docelowy.DodajPrzydzial(new PrzydzialDruku(zgodne.Start, zgodne.Start + czas)
            {
                Id = przydzial.Id,
                Zadanie = przydzial.Zadanie with { Status = StatusZadaniaDruku.Zaplanowane },
                UkrytyPoSynchronizacji = false
            });
            docelowy.ListaPrzydzialow.Sort((a, b) => a.DataRozpoczecia.CompareTo(b.DataRozpoczecia));
            przeniesione++;
        }

        if (zachowaneAwaryjne.Count > 0)
        {
            robocze.Add(zrodlowy with
            {
                ListaPrzydzialow = zachowaneAwaryjne.OrderBy(p => p.DataRozpoczecia).ToList()
            });
        }

        return new(robocze, wylaczona, przeniesione, nieprzydzielone);
    }

    public static bool CzyZgodnaDoKolejki(ZadanieDruku zadanie, Drukarka drukarka, KompatybilnoscService kompatybilnosc) =>
        kompatybilnosc.SprawdzKompatybilnosc(zadanie, drukarka).Problemy
            .All(p => p.Kod == KodProblemuKompatybilnosci.DrukarkaZajeta);

    private static void SprawdzZgodnoscDoKolejki(ZadanieDruku zadanie, Drukarka drukarka, KompatybilnoscService kompatybilnosc)
    {
        var problemy = kompatybilnosc.SprawdzKompatybilnosc(zadanie, drukarka).Problemy
            .Where(p => p.Kod != KodProblemuKompatybilnosci.DrukarkaZajeta)
            .ToList();
        if (problemy.Count > 0)
            throw new BladKolejkiException(string.Join(" ", problemy.Select(x => x.Opis)));
    }

    private static DateTimeOffset ZnajdzPierwszeOkno(Harmonogram harmonogram, DateTimeOffset od, TimeSpan czas)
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
}
