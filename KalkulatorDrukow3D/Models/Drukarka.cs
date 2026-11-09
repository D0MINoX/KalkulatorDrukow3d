namespace KalkulatorDrukow3D.Models;

public sealed record Drukarka
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Nazwa { get; init; } = "";
    public string Model { get; init; } = "";
    public ParametryDrukarki Parametry { get; init; } = new();
    public StatusDrukarki Status { get; set; } = StatusDrukarki.Aktywna;
    public string Notatki { get; init; } = "";
    public void ZmienStatus(StatusDrukarki status)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        Status = status;
    }
}



