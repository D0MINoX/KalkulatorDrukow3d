using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class KompatybilnoscService
{
    public WynikKompatybilnosci SprawdzKompatybilnosc(ZadanieDruku zadanie, Drukarka drukarka)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        ArgumentNullException.ThrowIfNull(drukarka);

        var problemy = new List<ProblemKompatybilnosci>();
        if (!CzyZadaniePoprawne(zadanie))
        {
            problemy.Add(new(KodProblemuKompatybilnosci.NieprawidloweZadanie,
                "Zadanie musi mieć materiał, dodatnie wymiary, liczbę sztuk i liczbę kolorów."));
            return new(problemy);
        }

        var parametry = drukarka.Parametry;
        if (!CzyParametryPoprawne(parametry))
        {
            problemy.Add(new(KodProblemuKompatybilnosci.NieprawidloweParametryDrukarki,
                "Drukarka ma niepełne lub nieprawidłowe parametry."));
            return new(problemy);
        }

        if (drukarka.Status == StatusDrukarki.Nieaktywna)
            problemy.Add(new(KodProblemuKompatybilnosci.DrukarkaNieaktywna, "Drukarka jest nieaktywna."));
        else if (drukarka.Status == StatusDrukarki.Drukuje)
            problemy.Add(new(KodProblemuKompatybilnosci.DrukarkaZajeta, "Drukarka aktualnie drukuje."));

        var wymaganeMaterialy = zadanie.WymaganeMaterialy is { Count: > 0 }
            ? zadanie.WymaganeMaterialy
            : [zadanie.Material];
        var nieobslugiwaneMaterialy = wymaganeMaterialy
            .Where(x => !parametry.Materialy.Contains(x.Trim(), StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (nieobslugiwaneMaterialy.Count > 0)
            problemy.Add(new(KodProblemuKompatybilnosci.NieobslugiwanyMaterial,
                $"Drukarka nie obsługuje: {string.Join(", ", nieobslugiwaneMaterialy)}."));

        var miesciSieBezObrotu = zadanie.SzerokoscMm <= parametry.Szerokosc && zadanie.GlebokoscMm <= parametry.Glebokosc;
        var miesciSiePoObrocie = zadanie.SzerokoscMm <= parametry.Glebokosc && zadanie.GlebokoscMm <= parametry.Szerokosc;
        if ((!miesciSieBezObrotu && !miesciSiePoObrocie) || zadanie.WysokoscMm > parametry.Wysokosc)
            problemy.Add(new(KodProblemuKompatybilnosci.PrzekroczonePoleRobocze,
                "Gabaryty zadania przekraczają pole robocze drukarki."));

        if (zadanie.LiczbaKolorow > 1)
        {
            if (!parametry.Wielokolor)
                problemy.Add(new(KodProblemuKompatybilnosci.BrakObslugiWielokoloru,
                    "Zadanie wielokolorowe wymaga drukarki z systemem wielokolorowym."));
            else if (parametry.IloscSzpul < zadanie.LiczbaKolorow)
                problemy.Add(new(KodProblemuKompatybilnosci.ZaMaloSzpul,
                    $"Zadanie wymaga {zadanie.LiczbaKolorow} szpul, a drukarka obsługuje {parametry.IloscSzpul}."));
        }

        if (zadanie.WymaganaSrednicaDyszy is decimal srednica && !parametry.SredniceDysz.Contains(srednica))
            problemy.Add(new(KodProblemuKompatybilnosci.BrakWymaganejDyszy,
                $"Brak dyszy {srednica:0.##} mm."));

        if (zadanie.WymagaZamknietejKomory && !parametry.ZamknietaKomora)
            problemy.Add(new(KodProblemuKompatybilnosci.BrakZamknietejKomory,
                "Zadanie wymaga zamkniętej komory."));

        return new(problemy);
    }

    private static bool CzyZadaniePoprawne(ZadanieDruku zadanie) =>
        !string.IsNullOrWhiteSpace(zadanie.Material) &&
        (zadanie.WymaganeMaterialy is not { Count: > 0 } || zadanie.WymaganeMaterialy.All(x => !string.IsNullOrWhiteSpace(x))) &&
        zadanie.SzerokoscMm > 0 && zadanie.GlebokoscMm > 0 && zadanie.WysokoscMm > 0 &&
        zadanie.LiczbaSztuk > 0 && zadanie.LiczbaKolorow > 0 &&
        (zadanie.WymaganaSrednicaDyszy is null or > 0);

    private static bool CzyParametryPoprawne(ParametryDrukarki parametry) =>
        parametry is not null &&
        parametry.Szerokosc > 0 && parametry.Glebokosc > 0 && parametry.Wysokosc > 0 &&
        parametry.Materialy is { Count: > 0 } &&
        parametry.SredniceDysz is { Count: > 0 } && parametry.SredniceDysz.All(d => d > 0) &&
        parametry.IloscSzpul >= (parametry.Wielokolor ? 2 : 1);
}
