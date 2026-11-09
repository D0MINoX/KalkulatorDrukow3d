namespace KalkulatorDrukow3D.Services;

public enum KodProblemuKompatybilnosci
{
    NieprawidloweZadanie,
    NieprawidloweParametryDrukarki,
    DrukarkaNieaktywna,
    DrukarkaZajeta,
    NieobslugiwanyMaterial,
    PrzekroczonePoleRobocze,
    BrakObslugiWielokoloru,
    ZaMaloSzpul,
    BrakWymaganejDyszy,
    BrakZamknietejKomory
}

public sealed record ProblemKompatybilnosci(KodProblemuKompatybilnosci Kod, string Opis);

public sealed record WynikKompatybilnosci(IReadOnlyList<ProblemKompatybilnosci> Problemy)
{
    public bool JestKompatybilna => Problemy.Count == 0;
}
