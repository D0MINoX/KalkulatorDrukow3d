using System.Text.Json.Nodes;

namespace KalkulatorDrukow3D.Services;

/// <summary>Jednorazowo normalizuje pliki zapisane przed wprowadzeniem polskich nazw pól.</summary>
public static class PrinterJsonMigration
{
    public static (string Json, bool Migrated) Normalize(string json)
    {
        var root = JsonNode.Parse(json) as JsonArray
            ?? throw new InvalidDataException("Plik drukarek musi zawierać tablicę JSON.");
        var migrated = false;

        foreach (var printer in root.OfType<JsonObject>())
        {
            migrated |= Rename(printer, "Name", "Nazwa");
            migrated |= Rename(printer, "Notes", "Notatki");

            if (printer["Parametry"] is not JsonObject parameters)
                continue;

            migrated |= Rename(parameters, "Materials", "Materialy");
            migrated |= Rename(parameters, "Multicolor", "Wielokolor");
            migrated |= Rename(parameters, "SpoolCount", "IloscSzpul");
            migrated |= Rename(parameters, "Width", "Szerokosc");
            migrated |= Rename(parameters, "Depth", "Glebokosc");
            migrated |= Rename(parameters, "Height", "Wysokosc");
            migrated |= Rename(parameters, "NozzleDiameters", "SredniceDysz");
            migrated |= Rename(parameters, "NozzleDiameter", "SrednicaDyszy");
            migrated |= Rename(parameters, "Enclosed", "ZamknietaKomora");
        }

        return (root.ToJsonString(), migrated);
    }

    private static bool Rename(JsonObject source, string oldName, string newName)
    {
        if (!source.TryGetPropertyValue(oldName, out var value))
            return false;

        source.Remove(oldName);
        if (!source.ContainsKey(newName))
            source[newName] = value;
        return true;
    }
}
