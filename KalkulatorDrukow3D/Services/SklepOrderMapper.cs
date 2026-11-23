using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public static class SklepOrderMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static Zamowienie ToOrder(ZamowienieApi source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var extraDays = Math.Max(
            Math.Max(0, source.ExtraLeadTimeDays),
            source.Items.Select(x => Math.Max(0, x.ExtraLeadTimeDays)).DefaultIfEmpty(0).Max());
        DateTimeOffset? termin = extraDays > 0 && source.CreatedAt != default
            ? source.CreatedAt + TimeSpan.FromHours(48) + TimeSpan.FromDays(extraDays)
            : null;
        return new Zamowienie
        {
            IdSklepu = source.Id,
            NumerZewnetrzny = source.OrderNumber,
            TerminRealizacji = termin,
            Status = MapOrderStatus(source.Status)
        };
    }

    public static ZadanieDruku ToPrintTask(PozycjaZamowieniaApi source, Zamowienie order)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(order);

        var hours = Math.Max(0, source.PrintTimeHours) * Math.Max(1, source.Quantity);
        var materials = GetRequiredMaterials(source);
        return new ZadanieDruku(hours > 0 ? TimeSpan.FromHours((double)hours) : null)
        {
            Nazwa = string.IsNullOrWhiteSpace(source.OriginalFileName) ? $"Pozycja {source.Id}" : source.OriginalFileName,
            IdPozycjiSklepu = source.Id,
            Material = source.MaterialName,
            WymaganeMaterialy = materials,
            SzerokoscMm = source.SizeX ?? 0,
            GlebokoscMm = source.SizeY ?? 0,
            WysokoscMm = source.SizeZ ?? 0,
            LiczbaSztuk = Math.Max(1, source.Quantity),
            LiczbaKolorow = GetColorCount(source),
            WymaganaSrednicaDyszy = source.NozzleDiameter > 0 ? source.NozzleDiameter : null,
            WymagaZamknietejKomory = materials.Any(WymaganiaMaterialu.WymagaZamknietejKomory),
            Status = MapTaskStatus(order.Status),
            Zamowienie = order
        };
    }

    public static int GetColorCount(PozycjaZamowieniaApi item)
    {
        if (!item.IsMultiColor)
            return 1;

        if (!string.IsNullOrWhiteSpace(item.FilamentUsageJson))
        {
            try
            {
                var usage = JsonSerializer.Deserialize<List<ZuzycieFilamentuApi>>(item.FilamentUsageJson, JsonOptions);
                if (usage is { Count: > 0 })
                    return Math.Max(2, usage.Select(x => x.SlotIndex).Distinct().Count());
            }
            catch (JsonException)
            {
                // Wadliwy opis filamentów nie powinien blokować całego zamówienia.
            }
        }

        return 2;
    }

    public static List<string> GetRequiredMaterials(PozycjaZamowieniaApi item)
    {
        var materials = ReadFilamentUsage(item)
            .Select(x => x.MaterialName)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (materials.Count == 0 && !string.IsNullOrWhiteSpace(item.MaterialName))
            materials.Add(item.MaterialName);
        return materials;
    }

    private static IReadOnlyList<ZuzycieFilamentuApi> ReadFilamentUsage(PozycjaZamowieniaApi item)
    {
        if (string.IsNullOrWhiteSpace(item.FilamentUsageJson))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<ZuzycieFilamentuApi>>(item.FilamentUsageJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static StatusZamowienia MapOrderStatus(string status) => status.ToUpperInvariant() switch
    {
        "ACCEPTED" => StatusZamowienia.Zaplanowane,
        "PRINTING" => StatusZamowienia.WRealizacji,
        "READY" or "SHIPPED" or "COMPLETED" => StatusZamowienia.Zrealizowane,
        "CANCELLED" => StatusZamowienia.Anulowane,
        _ => StatusZamowienia.Nowe
    };

    private static StatusZadaniaDruku MapTaskStatus(StatusZamowienia orderStatus) => orderStatus switch
    {
        StatusZamowienia.Anulowane => StatusZadaniaDruku.Anulowane,
        StatusZamowienia.WRealizacji => StatusZadaniaDruku.Drukuje,
        StatusZamowienia.Zrealizowane => StatusZadaniaDruku.Ukonczone,
        _ => StatusZadaniaDruku.Oczekuje
    };
}
