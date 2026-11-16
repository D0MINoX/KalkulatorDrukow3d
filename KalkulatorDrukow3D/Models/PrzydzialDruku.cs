namespace KalkulatorDrukow3D.Models;

public sealed record PrzydzialDruku
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset DataRozpoczecia { get; private set; }
    public DateTimeOffset DataZakonczenia { get; private set; }
    public ZadanieDruku Zadanie { get; init; } = new();
    public bool UkrytyPoSynchronizacji { get; init; }

    [System.Text.Json.Serialization.JsonConstructor]
    public PrzydzialDruku(DateTimeOffset dataRozpoczecia, DateTimeOffset dataZakonczenia)
    {
        ZmienTermin(dataRozpoczecia, dataZakonczenia);
    }
    public void ZmienTermin(DateTimeOffset dataRozpoczecia, DateTimeOffset dataZakonczenia)
    {
        if (dataZakonczenia <= dataRozpoczecia)
            throw new ArgumentException("Koniec musi następować po początku.");
        DataRozpoczecia = dataRozpoczecia;
        DataZakonczenia = dataZakonczenia;
    }
}
