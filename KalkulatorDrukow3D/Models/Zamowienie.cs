namespace KalkulatorDrukow3D.Models;

public enum StatusZamowienia { Nowe, Zaplanowane, WRealizacji, Zrealizowane, Anulowane }

public sealed record Zamowienie
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public int? IdSklepu { get; init; }
    public string NumerZewnetrzny { get; init; } = "";
    public DateTimeOffset? TerminRealizacji { get; init; }
    public StatusZamowienia Status { get; set; } = StatusZamowienia.Nowe;

    public void ZmienStatus(StatusZamowienia status)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        Status = status;
    }
}
