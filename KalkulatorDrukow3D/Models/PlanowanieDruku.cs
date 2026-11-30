namespace KalkulatorDrukow3D.Models;

public sealed record ZleceniePlanowania
{
    public Zamowienie Zamowienie { get; init; } = new();
    public DateTimeOffset DataUtworzenia { get; init; }
    public IReadOnlyList<ZadanieDruku> Zadania { get; init; } = [];
    public IReadOnlySet<int> PozycjeBezFilamentu { get; init; } = new HashSet<int>();
}

public sealed record OpcjePlanowania
{
    public TimeSpan MaksymalnyCzasOczekiwania { get; init; } = TimeSpan.FromHours(48);
    public TimeSpan DlugieZadanieOd { get; init; } = TimeSpan.FromHours(6);
    public TimeOnly PoczatekNocy { get; init; } = new(22, 0);
    public TimeOnly KoniecNocy { get; init; } = new(8, 0);
    public int LiczbaNocyDoSprawdzenia { get; init; } = 7;
    public TimeSpan BuforMiedzyZadaniami { get; init; } = TimeSpan.Zero;
    public bool UwzglednijGodzinyPracyOperatora { get; init; }
    public TimeOnly PoczatekPracyOperatora { get; init; } = new(8, 0);
    public TimeOnly KoniecPracyOperatora { get; init; } = new(22, 0);
}

public sealed record WynikSprawdzeniaTerminu(bool CzyWTerminie, TimeSpan Opoznienie, DateTimeOffset Termin);

public sealed record NieprzydzieloneZadanie
{
    public ZadanieDruku Zadanie { get; init; } = new();
    public string Powod { get; init; } = "";
}

public sealed record OstrzezeniePlanowania
{
    public ZadanieDruku Zadanie { get; init; } = new();
    public string Opis { get; init; } = "";
}

public sealed record WynikPlanowania
{
    public DateTimeOffset Utworzono { get; init; }
    public IReadOnlyList<Harmonogram> Harmonogramy { get; init; } = [];
    public IReadOnlyList<NieprzydzieloneZadanie> Nieprzydzielone { get; init; } = [];
    public IReadOnlyList<OstrzezeniePlanowania> Ostrzezenia { get; init; } = [];
    public int LiczbaPrzydzielonych => Harmonogramy.Sum(x => x.ListaPrzydzialow.Count);
}
