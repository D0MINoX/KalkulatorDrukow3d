namespace KalkulatorDrukow3D.Models;

public enum StatusZadaniaDruku { Oczekuje, Zaplanowane, Drukuje, Ukonczone, Nieudane, Anulowane }

public sealed record ZadanieDruku
{
    public string Nazwa { get; init; } = "";
    public int? IdPozycjiSklepu { get; init; }
    public string Material { get; init; } = "";
    public List<string> WymaganeMaterialy { get; init; } = [];
    public decimal SzerokoscMm { get; init; }
    public decimal GlebokoscMm { get; init; }
    public decimal WysokoscMm { get; init; }
    public int LiczbaSztuk { get; init; } = 1;
    public int LiczbaKolorow { get; init; } = 1;
    public decimal? WymaganaSrednicaDyszy { get; init; }
    public bool WymagaZamknietejKomory { get; init; }
    public TimeSpan? CzasDruku { get; private set; }
    public StatusZadaniaDruku Status { get; set; } = StatusZadaniaDruku.Oczekuje;
    public Zamowienie Zamowienie { get; init; } = new();

    [System.Text.Json.Serialization.JsonConstructor]
    public ZadanieDruku(TimeSpan? czasDruku = null)
    {
        if (czasDruku < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(czasDruku));
        CzasDruku = czasDruku;
    }

    public TimeSpan ObliczCzasDruku(TimeSpan czasJednejSztuki)
    {
        if (czasJednejSztuki <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(czasJednejSztuki));
        if (LiczbaSztuk <= 0) throw new InvalidOperationException("Liczba sztuk musi być dodatnia.");
        CzasDruku = TimeSpan.FromTicks(checked(czasJednejSztuki.Ticks * LiczbaSztuk));
        return CzasDruku.Value;
    }
}
