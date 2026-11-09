using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class ApiConfigurationService
{
    private const string FileName = "api-config.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string FilePath => Path.Combine(FileSystem.AppDataDirectory, FileName);

    public async Task<KonfiguracjaApi> LoadAsync()
    {
        if (!File.Exists(FilePath))
            return CreateDefault();

        try
        {
            await using var stream = File.OpenRead(FilePath);
            var configuration = await JsonSerializer.DeserializeAsync<KonfiguracjaApi>(stream, JsonOptions);
            return configuration?.AdresApi is null ? CreateDefault() : configuration;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Plik konfiguracji API jest uszkodzony.", ex);
        }
    }

    public async Task SaveAsync(KonfiguracjaApi configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        Validate(configuration);

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        await using var stream = File.Create(FilePath);
        await JsonSerializer.SerializeAsync(stream, configuration, JsonOptions);
    }

    public static KonfiguracjaApi CreateDefault() => new()
    {
#if ANDROID
        AdresApi = new Uri("https://10.0.2.2:7109/"),
#else
        AdresApi = new Uri("https://localhost:7109/"),
#endif
        InterwalOdswiezania = TimeSpan.FromMinutes(5)
    };

    public static void Validate(KonfiguracjaApi configuration)
    {
        if (configuration.AdresApi is null ||
            !configuration.AdresApi.IsAbsoluteUri ||
            (configuration.AdresApi.Scheme != Uri.UriSchemeHttp && configuration.AdresApi.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Podaj pełny adres rozpoczynający się od http:// lub https://.");

        if (configuration.InterwalOdswiezania <= TimeSpan.Zero)
            throw new ArgumentException("Interwał odświeżania musi być większy od zera.");
    }
}
