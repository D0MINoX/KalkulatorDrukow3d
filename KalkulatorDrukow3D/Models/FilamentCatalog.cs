namespace KalkulatorDrukow3D.Models;

/// <summary>Selectable families and variants; compatibility is declared by the operator.</summary>
public static class FilamentCatalog
{
    public static readonly (string Group, string[] Materials)[] Groups =
    [
        ("Podstawowe", ["PLA", "PETG", "ABS", "ASA", "PP", "TPU", "TPE"]),
        ("Warianty PLA", ["PLA+", "PLA Silk", "PLA Matte", "PLA Aero / LW-PLA"]),
        ("Techniczne", ["PA (Nylon)", "PC", "CPE", "PCTG"]),
        ("Kompozyty", ["PLA-CF", "PETG-CF", "PA-CF", "PA-GF", "PC-CF"]),
        ("Specjalne i podporowe", ["PVA", "BVOH", "HIPS", "PVB", "PLA Wood"])
    ];
    public static readonly decimal[] Nozzles = [0.2m, 0.25m, 0.3m, 0.4m, 0.5m, 0.6m, 0.8m, 1.0m];
}
