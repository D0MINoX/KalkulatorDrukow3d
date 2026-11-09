using System.Text.Json;

namespace KalkulatorDrukow3D.Models;

public sealed record KonfiguracjaApi
{
    public Uri? AdresApi { get; init; }
    public TimeSpan InterwalOdswiezania { get; init; } = TimeSpan.FromMinutes(5);

    public void ZapiszUstawienia(Stream strumien)
    {
        ArgumentNullException.ThrowIfNull(strumien);
        if (AdresApi is null || !AdresApi.IsAbsoluteUri || (AdresApi.Scheme != "https" && AdresApi.Scheme != "http"))
            throw new InvalidOperationException("Podaj bezwzględny adres HTTP lub HTTPS.");
        if (InterwalOdswiezania <= TimeSpan.Zero)
            throw new InvalidOperationException("Interwał musi być dodatni.");
        JsonSerializer.Serialize(strumien, this);
    }
}
