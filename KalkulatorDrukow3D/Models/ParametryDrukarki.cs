namespace KalkulatorDrukow3D.Models;

public enum StatusDrukarki { Aktywna, Nieaktywna, Drukuje }

public sealed record ParametryDrukarki
{
    public List<string> Materialy { get; set; } = [];
    public bool Wielokolor { get; set; }
    public int IloscSzpul { get; set; } = 1;
    public decimal Szerokosc { get; set; } = 220;
    public decimal Glebokosc { get; set; } = 220;
    public decimal Wysokosc { get; set; } = 250;
    public List<decimal> SredniceDysz { get; set; } = [];
    public decimal SrednicaDyszy { get; set; } = 0.4m;
    public bool ZamknietaKomora { get; set; }
    public void AktualizujParametry(ParametryDrukarki nowe)
    {
        ArgumentNullException.ThrowIfNull(nowe);
        if (nowe.Szerokosc <= 0 || nowe.Glebokosc <= 0 || nowe.Wysokosc <= 0)
            throw new ArgumentException("Wymiary muszą być dodatnie.", nameof(nowe));
        if (nowe.Materialy is null || nowe.Materialy.Count == 0 || nowe.Materialy.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Wybierz co najmniej jeden materiał.", nameof(nowe));
        if (nowe.IloscSzpul < (nowe.Wielokolor ? 2 : 1))
            throw new ArgumentException("Nieprawidłowa liczba szpul.", nameof(nowe));
        if (nowe.SredniceDysz is null || nowe.SredniceDysz.Count == 0 || nowe.SredniceDysz.Any(d => d <= 0) || nowe.SrednicaDyszy <= 0)
            throw new ArgumentException("Średnice dysz muszą być dodatnie.", nameof(nowe));
        Szerokosc = nowe.Szerokosc;
        Glebokosc = nowe.Glebokosc;
        Wysokosc = nowe.Wysokosc;
        Materialy = nowe.Materialy.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Wielokolor = nowe.Wielokolor;
        IloscSzpul = nowe.Wielokolor ? nowe.IloscSzpul : 1;
        SredniceDysz = nowe.SredniceDysz.Distinct().Order().ToList();
        SrednicaDyszy = nowe.SrednicaDyszy;
        ZamknietaKomora = nowe.ZamknietaKomora;
    }
}



