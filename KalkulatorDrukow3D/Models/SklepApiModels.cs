namespace KalkulatorDrukow3D.Models;

public sealed record ZamowienieApi
{
    public int Id { get; init; }
    public string OrderNumber { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public string Status { get; init; } = "";
    public decimal TotalPrice { get; init; }
    public int ExtraLeadTimeDays { get; init; }
    public List<PozycjaZamowieniaApi> Items { get; init; } = [];
}

public sealed record PozycjaZamowieniaApi
{
    public int Id { get; init; }
    public string OriginalFileName { get; init; } = "";
    public string StoredFileName { get; init; } = "";
    public string MaterialName { get; init; } = "";
    public string ColorName { get; init; } = "";
    public string ColorHex { get; init; } = "#000000";
    public decimal NozzleDiameter { get; init; }
    public decimal LayerHeight { get; init; }
    public int Infill { get; init; }
    public string InfillPattern { get; init; } = "";
    public string? FilamentUsageJson { get; init; }
    public bool IsMultiColor { get; init; }
    public bool? IsIndividualProduct { get; init; }
    public decimal? SizeX { get; init; }
    public decimal? SizeY { get; init; }
    public decimal? SizeZ { get; init; }
    public decimal WeightGrams { get; init; }
    public decimal PrintTimeHours { get; init; }
    public int Quantity { get; init; } = 1;
    public bool FilamentInStock { get; init; }
    public int ExtraLeadTimeDays { get; init; }
}

public sealed record ZuzycieFilamentuApi
{
    public int SlotIndex { get; init; }
    public string MaterialName { get; init; } = "";
    public string ColorName { get; init; } = "";
    public string ColorHex { get; init; } = "";
    public decimal WeightGrams { get; init; }
}

public sealed record WynikLogowaniaApi
{
    public string Message { get; init; } = "";
    public UzytkownikApi? User { get; init; }
}

public sealed record UzytkownikApi
{
    public string Id { get; init; } = "";
    public string Email { get; init; } = "";
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public bool IsAdmin { get; init; }
}
