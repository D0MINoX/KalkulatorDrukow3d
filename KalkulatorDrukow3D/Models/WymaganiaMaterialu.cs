namespace KalkulatorDrukow3D.Models;

public static class WymaganiaMaterialu
{
    public static bool WymagaZamknietejKomory(string material)
    {
        var nazwa = material.Trim().ToUpperInvariant();
        return nazwa == "ABS" || nazwa.StartsWith("ABS-") ||
               nazwa == "ASA" || nazwa.StartsWith("ASA-") ||
               nazwa == "PC" || nazwa.StartsWith("PC-") ||
               nazwa == "PA" || nazwa.StartsWith("PA-") || nazwa.StartsWith("PA (") ||
               nazwa.Contains("NYLON", StringComparison.Ordinal) ||
               nazwa == "HIPS";
    }
}
