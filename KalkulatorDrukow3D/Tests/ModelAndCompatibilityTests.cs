using System.Text.Json;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using Xunit;

namespace KalkulatorDrukow3D.Tests;

public sealed class ModelAndCompatibilityTests
{
    [Fact]
    public void Drukarka_DeserializesAndValidatesStatusAndParameters()
    {
        var printer = JsonSerializer.Deserialize<Drukarka>(
            """{"Nazwa":"Testowa","Parametry":{"Szerokosc":123,"Materialy":["PLA"],"Wielokolor":true,"IloscSzpul":4}}""")!;

        Assert.Equal("Testowa", printer.Nazwa);
        Assert.Equal(123, printer.Parametry.Szerokosc);
        Assert.Equal(4, printer.Parametry.IloscSzpul);

        printer.ZmienStatus(StatusDrukarki.Drukuje);
        Assert.Equal(StatusDrukarki.Drukuje, printer.Status);
        Assert.Throws<ArgumentOutOfRangeException>(() => printer.ZmienStatus((StatusDrukarki)99));

        var parameters = new ParametryDrukarki { Materialy = ["PLA"], SredniceDysz = [0.4m] };
        printer.Parametry.AktualizujParametry(parameters);
        parameters.Materialy.Add("ABS");
        Assert.Single(printer.Parametry.Materialy);
        Assert.Throws<ArgumentException>(() => printer.Parametry.AktualizujParametry(parameters with { Szerokosc = -1 }));
    }

    [Fact]
    public void PrinterJsonMigration_NormalizesLegacyEnglishKeys()
    {
        var legacy = PrinterJsonMigration.Normalize(
            """[{"Name":"Stara","Notes":"Serwis 2026","Parametry":{"Width":256,"Depth":257,"Height":258,"Materials":["PETG"],"Multicolor":true,"SpoolCount":4,"NozzleDiameters":[0.4,0.6],"NozzleDiameter":0.4,"Enclosed":true}}]""");
        var migrated = JsonSerializer.Deserialize<List<Drukarka>>(legacy.Json)![0];

        Assert.True(legacy.Migrated);
        Assert.Equal("Stara", migrated.Nazwa);
        Assert.Equal("Serwis 2026", migrated.Notatki);
        Assert.Equal(256, migrated.Parametry.Szerokosc);
        Assert.Equal(257, migrated.Parametry.Glebokosc);
        Assert.Equal(258, migrated.Parametry.Wysokosc);
        Assert.Equal(["PETG"], migrated.Parametry.Materialy);
        Assert.True(migrated.Parametry.Wielokolor);
        Assert.Equal(4, migrated.Parametry.IloscSzpul);
        Assert.True(migrated.Parametry.ZamknietaKomora);
        Assert.Equal([0.4m, 0.6m], migrated.Parametry.SredniceDysz);
        Assert.Equal(0.4m, migrated.Parametry.SrednicaDyszy);
    }

    [Fact]
    public void HarmonogramAndTask_EnforceInvariantsAndRoundtripJson()
    {
        var task = new ZadanieDruku { LiczbaSztuk = 3 };
        Assert.Equal(TimeSpan.FromMinutes(30), task.ObliczCzasDruku(TimeSpan.FromMinutes(10)));

        var now = DateTimeOffset.UtcNow;
        var allocation = new PrzydzialDruku(now, now.AddHours(1)) { Zadanie = task };
        var schedule = new Harmonogram { DrukarkaId = Guid.NewGuid() };
        schedule.DodajPrzydzial(allocation);

        Assert.Throws<ArgumentException>(() =>
            schedule.DodajPrzydzial(new PrzydzialDruku(now.AddMinutes(30), now.AddHours(2))));

        var roundtrip = JsonSerializer.Deserialize<Harmonogram>(JsonSerializer.Serialize(schedule))!;
        Assert.Equal(TimeSpan.FromMinutes(30), roundtrip.ListaPrzydzialow[0].Zadanie.CzasDruku);

        Assert.Throws<ArgumentException>(() => allocation.ZmienTermin(now, now.AddSeconds(-1)));
        Assert.True(schedule.UsunPrzydzial(allocation.Id));
        Assert.Empty(schedule.ListaPrzydzialow);

        using var stream = new MemoryStream();
        new KonfiguracjaApi { AdresApi = new Uri("https://example.com") }.ZapiszUstawienia(stream);
        Assert.True(stream.Length > 0);
    }

    [Fact]
    public void KompatybilnoscService_ChecksRotationMaterialsNozzleSpoolsChamberAndStatus()
    {
        var compatibility = new KompatybilnoscService();
        var printer = new Drukarka
        {
            Nazwa = "Testowa",
            Parametry = new ParametryDrukarki
            {
                Materialy = ["PLA", "PETG"],
                Szerokosc = 220,
                Glebokosc = 180,
                Wysokosc = 250,
                Wielokolor = true,
                IloscSzpul = 4,
                SredniceDysz = [0.4m, 0.6m],
                SrednicaDyszy = 0.4m,
                ZamknietaKomora = true
            }
        };
        var compatibleTask = new ZadanieDruku
        {
            Nazwa = "Obudowa",
            Material = "pla",
            SzerokoscMm = 180,
            GlebokoscMm = 220,
            WysokoscMm = 100,
            LiczbaKolorow = 4,
            WymaganaSrednicaDyszy = 0.6m,
            WymagaZamknietejKomory = true
        };

        Assert.True(compatibility.SprawdzKompatybilnosc(compatibleTask, printer).JestKompatybilna);

        var incompatibleTask = compatibleTask with
        {
            Material = "ABS",
            SzerokoscMm = 300,
            LiczbaKolorow = 5,
            WymaganaSrednicaDyszy = 0.8m
        };
        var problems = compatibility.SprawdzKompatybilnosc(incompatibleTask, printer)
            .Problemy.Select(p => p.Kod).ToHashSet();

        Assert.Contains(KodProblemuKompatybilnosci.NieobslugiwanyMaterial, problems);
        Assert.Contains(KodProblemuKompatybilnosci.PrzekroczonePoleRobocze, problems);
        Assert.Contains(KodProblemuKompatybilnosci.ZaMaloSzpul, problems);
        Assert.Contains(KodProblemuKompatybilnosci.BrakWymaganejDyszy, problems);

        Assert.Contains(
            compatibility.SprawdzKompatybilnosc(compatibleTask, printer with { Status = StatusDrukarki.Drukuje }).Problemy,
            p => p.Kod == KodProblemuKompatybilnosci.DrukarkaZajeta);
    }

    [Fact]
    public void SklepOrderMapper_MapsMultiColorAndMixedMaterials()
    {
        var compatibility = new KompatybilnoscService();
        var plaPrinter = new Drukarka
        {
            Nazwa = "PLA Only",
            Parametry = new ParametryDrukarki
            {
                Materialy = ["PLA", "PETG"],
                Szerokosc = 220,
                Glebokosc = 220,
                Wysokosc = 250,
                Wielokolor = true,
                IloscSzpul = 4,
                SredniceDysz = [0.4m],
                SrednicaDyszy = 0.4m,
                ZamknietaKomora = true
            }
        };
        var apiOrder = new ZamowienieApi { OrderNumber = "ORD-TEST", Status = "Paid" };
        var apiItem = new PozycjaZamowieniaApi
        {
            OriginalFileName = "model.3mf",
            MaterialName = "ASA",
            NozzleDiameter = 0.4m,
            SizeX = 30,
            SizeY = 20,
            SizeZ = 10,
            Quantity = 2,
            PrintTimeHours = 1.5m,
            IsMultiColor = true,
            FilamentUsageJson = """[{"SlotIndex":0,"ColorName":"White"},{"SlotIndex":1,"ColorName":"Red"}]"""
        };

        var mappedOrder = SklepOrderMapper.ToOrder(apiOrder);
        var mappedTask = SklepOrderMapper.ToPrintTask(apiItem, mappedOrder);

        Assert.Equal("ORD-TEST", mappedOrder.NumerZewnetrzny);
        Assert.Equal("model.3mf", mappedTask.Nazwa);
        Assert.Equal(2, mappedTask.LiczbaKolorow);
        Assert.Equal(2, mappedTask.LiczbaSztuk);
        Assert.Equal(TimeSpan.FromHours(3), mappedTask.CzasDruku);
        Assert.True(mappedTask.WymagaZamknietejKomory);
        Assert.Equal(30, mappedTask.SzerokoscMm);
        Assert.Equal(0.4m, mappedTask.WymaganaSrednicaDyszy);

        var mixedItem = apiItem with
        {
            MaterialName = "PLA",
            FilamentUsageJson = """[{"SlotIndex":0,"MaterialName":"PLA"},{"SlotIndex":1,"MaterialName":"ASA"}]"""
        };
        var mixedTask = SklepOrderMapper.ToPrintTask(mixedItem, mappedOrder);

        Assert.Equal(["PLA", "ASA"], mixedTask.WymaganeMaterialy);
        Assert.True(mixedTask.WymagaZamknietejKomory);
        Assert.False(compatibility.SprawdzKompatybilnosc(mixedTask, plaPrinter).JestKompatybilna);
    }
}
