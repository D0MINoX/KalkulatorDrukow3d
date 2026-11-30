using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class DrukarkaService(KalkulatorApiClient api)
{
    private readonly string path = Path.Combine(FileSystem.AppDataDirectory, "printers.json");
    public IReadOnlyList<Drukarka> Printers { get; private set; } = [];
    public bool JestPlikDoImportu => File.Exists(path);

    public async Task LoadAsync() => Printers = await api.PobierzDrukarkiAsync();

    public Task DodajDrukarkeAsync(Drukarka printer) => SaveAsync(printer);

    public Task EdytujDrukarkeAsync(Drukarka printer) => SaveAsync(printer);

    public Task UsunDrukarkeAsync(Guid id) => DeleteAsync(id);

    public async Task ZmianaStatusuAsync(Guid id, StatusDrukarki nowyStatus)
    {
        var drukarka = Printers.FirstOrDefault(x => x.Id == id)
            ?? throw new InvalidOperationException("Nie znaleziono wskazanej drukarki.");
        var zaktualizowana = drukarka with { };
        zaktualizowana.ZmienStatus(nowyStatus);
        await SaveAsync(zaktualizowana);
    }

    public async Task SaveAsync(Drukarka printer)
    {
        await api.ZapiszDrukarkeAsync(printer);
        Printers = Printers.Where(x => x.Id != printer.Id).Append(printer).OrderBy(x => x.Nazwa).ToList();
    }

    public async Task DeleteAsync(Guid id)
    {
        await api.UsunDrukarkeAsync(id);
        Printers = Printers.Where(x => x.Id != id).ToList();
    }

    public void ZaktualizujLokalnie(Drukarka printer)
    {
        Printers = Printers.Where(x => x.Id != printer.Id).Append(printer).OrderBy(x => x.Nazwa).ToList();
    }

    public async Task ImportujLokalneAsync()
    {
        var raw = await File.ReadAllTextAsync(path);
        var data = JsonSerializer.Deserialize<List<Drukarka>>(PrinterJsonMigration.Normalize(raw).Json)
            ?? throw new InvalidDataException("Brak listy drukarek.");
        if (data.Any(p => p is null || p.Parametry is null || p.Parametry.Materialy is null) ||
            data.Select(p => p.Id).Distinct().Count() != data.Count)
            throw new InvalidDataException("Nieprawidłowa lista drukarek.");
        foreach (var printer in data)
        {
            var parametry = printer.Parametry;
            var normalized = parametry with
            {
                SredniceDysz = parametry.SredniceDysz is { Count: > 0 } ? parametry.SredniceDysz : [parametry.SrednicaDyszy]
            };
            await api.ZapiszDrukarkeAsync(printer with { Parametry = normalized }, import: true);
        }
        await LoadAsync();
    }
}
