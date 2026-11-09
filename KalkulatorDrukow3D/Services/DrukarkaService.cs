using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class DrukarkaService
{
    private readonly string path = Path.Combine(FileSystem.AppDataDirectory, "printers.json");
    public string FilePath => path;
    public IReadOnlyList<Drukarka> Printers { get; private set; } = new List<Drukarka>();

    public async Task<string> ReadJsonAsync() =>
        File.Exists(path) ? await File.ReadAllTextAsync(path) : "[]";

    public async Task LoadAsync()
    {
        if (!File.Exists(path)) return;
        var rawJson = await File.ReadAllTextAsync(path);
        var normalized = PrinterJsonMigration.Normalize(rawJson);
        var data = JsonSerializer.Deserialize<List<Drukarka>>(normalized.Json)
            ?? throw new InvalidDataException("Brak listy drukarek.");
        if (data.Any(p => p is null || p.Parametry is null || p.Parametry.Materialy is null) || data.Select(p => p.Id).Distinct().Count() != data.Count)
            throw new InvalidDataException("Nieprawidłowa lista drukarek.");
        var printers = data.Select(p => p with { Parametry = p.Parametry with {
            SredniceDysz = p.Parametry.SredniceDysz is { Count: > 0 } ? p.Parametry.SredniceDysz : [p.Parametry.SrednicaDyszy]
        } }).ToList();

        if (normalized.Migrated)
            await PersistAsync(printers);
        else
            Printers = printers;
    }

    public Task SaveAsync(Drukarka printer) => PersistAsync(Printers.Where(p => p.Id != printer.Id).Append(printer).OrderBy(p => p.Nazwa).ToList());
    public Task DeleteAsync(Guid id) => PersistAsync(Printers.Where(p => p.Id != id).ToList());

    private async Task PersistAsync(List<Drukarka> printers)
    {
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(printers, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
        Printers = printers;
    }
}




