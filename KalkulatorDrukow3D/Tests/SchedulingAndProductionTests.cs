using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using Xunit;

namespace KalkulatorDrukow3D.Tests;

public sealed class SchedulingAndProductionTests
{
    private static readonly DateTimeOffset PlanningStart = new(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(1));

    private static Drukarka TestPrinter(string name, bool enclosed, bool multicolor, params string[] materials) => new()
    {
        Nazwa = name,
        Parametry = new ParametryDrukarki
        {
            Materialy = [.. materials],
            Szerokosc = 250,
            Glebokosc = 250,
            Wysokosc = 250,
            Wielokolor = multicolor,
            IloscSzpul = multicolor ? 4 : 1,
            SredniceDysz = [0.4m],
            SrednicaDyszy = 0.4m,
            ZamknietaKomora = enclosed
        }
    };

    private static ZadanieDruku TestTask(Zamowienie order, string name, string material, double hours,
        bool enclosed = false, int colors = 1) => new(TimeSpan.FromHours(hours))
    {
        Nazwa = name,
        Material = material,
        SzerokoscMm = 50,
        GlebokoscMm = 50,
        WysokoscMm = 50,
        LiczbaKolorow = colors,
        WymaganaSrednicaDyszy = 0.4m,
        WymagaZamknietejKomory = enclosed,
        Zamowienie = order
    };

    [Fact]
    public void HarmonogramService_SavesSpecialistPrintersForSpecialistTasks()
    {
        var planner = new HarmonogramService(new KompatybilnoscService());
        var simplePrinter = TestPrinter("Podstawowa", false, false, "PLA", "PETG");
        var specialistPrinter = TestPrinter("Specjalistyczna", true, true, "PLA", "PETG", "ASA");
        var simpleOrder = new Zamowienie { NumerZewnetrzny = "A" };
        var specialistOrder = new Zamowienie { NumerZewnetrzny = "B" };

        var optimized = planner.UtworzOptymalnaKolejke(
            [
                new() { Zamowienie = simpleOrder, DataUtworzenia = PlanningStart, Zadania = [TestTask(simpleOrder, "PLA", "PLA", 1)] },
                new() { Zamowienie = specialistOrder, DataUtworzenia = PlanningStart, Zadania = [TestTask(specialistOrder, "ASA", "ASA", 2, enclosed: true)] }
            ],
            [simplePrinter, specialistPrinter], PlanningStart);

        Assert.Equal("PLA", optimized.Harmonogramy.Single(x => x.DrukarkaId == simplePrinter.Id).ListaPrzydzialow.Single().Zadanie.Nazwa);
        Assert.Equal("ASA", optimized.Harmonogramy.Single(x => x.DrukarkaId == specialistPrinter.Id).ListaPrzydzialow.Single().Zadanie.Nazwa);
    }

    [Fact]
    public void HarmonogramService_GroupsItemsFromSameOrderBackToBack()
    {
        var planner = new HarmonogramService(new KompatybilnoscService());
        var simplePrinter = TestPrinter("Podstawowa", false, false, "PLA", "PETG");
        var specialistPrinter = TestPrinter("Specjalistyczna", true, true, "PLA", "PETG", "ASA");
        var groupedOrder = new Zamowienie { NumerZewnetrzny = "GROUP" };

        var grouped = planner.UtworzOptymalnaKolejke(
            [new() { Zamowienie = groupedOrder, DataUtworzenia = PlanningStart, Zadania =
                [TestTask(groupedOrder, "G1", "PLA", 1), TestTask(groupedOrder, "G2", "PLA", 1)] }],
            [simplePrinter, specialistPrinter], PlanningStart);

        var assignments = grouped.Harmonogramy.SelectMany(x => x.ListaPrzydzialow).OrderBy(x => x.DataRozpoczecia).ToList();
        Assert.Equal(2, assignments.Count);
        Assert.Equal(assignments[0].DataZakonczenia, assignments[1].DataRozpoczecia);
        Assert.Single(grouped.Harmonogramy);
    }

    [Fact]
    public void HarmonogramService_PrefersNightWindowUnlessDeadlineIsUrgent()
    {
        var planner = new HarmonogramService(new KompatybilnoscService());
        var simplePrinter = TestPrinter("Podstawowa", false, false, "PLA");

        var nightOrder = new Zamowienie { NumerZewnetrzny = "NIGHT" };
        var night = planner.UtworzOptymalnaKolejke(
            [new() { Zamowienie = nightOrder, DataUtworzenia = PlanningStart, Zadania = [TestTask(nightOrder, "Long", "PLA", 8)] }],
            [simplePrinter], PlanningStart);
        Assert.Equal(22, night.Harmonogramy[0].ListaPrzydzialow[0].DataRozpoczecia.Hour);

        var urgentOrder = new Zamowienie { NumerZewnetrzny = "URGENT" };
        var urgent = planner.UtworzOptymalnaKolejke(
            [new() { Zamowienie = urgentOrder, DataUtworzenia = PlanningStart.AddHours(-47), Zadania = [TestTask(urgentOrder, "Urgent", "PLA", 8)] }],
            [simplePrinter], PlanningStart);
        Assert.Equal(PlanningStart, urgent.Harmonogramy[0].ListaPrzydzialow[0].DataRozpoczecia);
    }

    [Fact]
    public void HarmonogramService_RespectsExtraLeadTimeWarnsOutOfStockAndPrefersMountedNozzle()
    {
        var planner = new HarmonogramService(new KompatybilnoscService());

        // Mounted nozzle preference: both support 0.4 and 0.6, but printerB has 0.6 mounted
        var printerA = TestPrinter("Drukarka A", false, false, "PLA");
        printerA.Parametry.SredniceDysz = [0.4m, 0.6m];
        printerA.Parametry.SrednicaDyszy = 0.4m;

        var printerB = TestPrinter("Drukarka B", false, false, "PLA");
        printerB.Parametry.SredniceDysz = [0.4m, 0.6m];
        printerB.Parametry.SrednicaDyszy = 0.6m;

        var apiOrderExtra = new ZamowienieApi
        {
            Id = 700,
            OrderNumber = "ORD-EXTRA",
            CreatedAt = PlanningStart.AddHours(-10),
            Status = "Paid",
            ExtraLeadTimeDays = 3,
            Items =
            [
                new PozycjaZamowieniaApi
                {
                    Id = 701,
                    OriginalFileName = "duza_dysza.3mf",
                    MaterialName = "PLA",
                    NozzleDiameter = 0.6m,
                    SizeX = 50, SizeY = 50, SizeZ = 50,
                    Quantity = 1,
                    PrintTimeHours = 1m,
                    FilamentInStock = false
                }
            ]
        };
        var mappedOrder = SklepOrderMapper.ToOrder(apiOrderExtra);
        Assert.Equal(apiOrderExtra.CreatedAt + TimeSpan.FromHours(48) + TimeSpan.FromDays(3), mappedOrder.TerminRealizacji);

        var mappedTask = SklepOrderMapper.ToPrintTask(apiOrderExtra.Items[0], mappedOrder);
        var result = planner.UtworzOptymalnaKolejke(
            [new() { Zamowienie = mappedOrder, DataUtworzenia = apiOrderExtra.CreatedAt, Zadania = [mappedTask], PozycjeBezFilamentu = new HashSet<int> { 701 } }],
            [printerA, printerB],
            PlanningStart);

        // Assigned to printerB which already has 0.6 mm mounted
        Assert.Equal(printerB.Id, result.Harmonogramy.Single().DrukarkaId);
        // Out-of-stock warning generated
        Assert.Contains(result.Ostrzezenia, w => w.Opis.Contains("Brak filamentu", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ProdukcjaService_TracksStatusesHidesSyncedAndPersistsPerShop()
    {
        var apiItem = new PozycjaZamowieniaApi
        {
            OriginalFileName = "model.3mf",
            MaterialName = "ASA",
            NozzleDiameter = 0.4m,
            SizeX = 30,
            SizeY = 20,
            SizeZ = 10,
            Quantity = 2,
            PrintTimeHours = 1.5m
        };
        var productionOrder = new ZamowienieApi
        {
            Id = 120,
            Status = "Accepted",
            OrderNumber = "PRODUCTION",
            Items = [apiItem with { Id = 501 }, apiItem with { Id = 502 }]
        };
        var jobOrder = SklepOrderMapper.ToOrder(productionOrder);
        var firstJob = new PrzydzialDruku(PlanningStart, PlanningStart.AddHours(3))
        {
            Zadanie = SklepOrderMapper.ToPrintTask(productionOrder.Items[0], jobOrder) with { Status = StatusZadaniaDruku.Ukonczone }
        };
        var secondJob = new PrzydzialDruku(PlanningStart.AddHours(3), PlanningStart.AddHours(6))
        {
            Zadanie = SklepOrderMapper.ToPrintTask(productionOrder.Items[1], jobOrder) with { Status = StatusZadaniaDruku.Zaplanowane }
        };
        var printingOrder = productionOrder with { Status = "Printing" };

        Assert.Equal("Printing", ProdukcjaService.StatusDoWyslania(productionOrder, [firstJob]));
        Assert.Null(ProdukcjaService.StatusDoWyslania(printingOrder, [firstJob, secondJob]));
        Assert.True(ProdukcjaService.CzyMoznaPlanowac(printingOrder, new HashSet<int?> { 120 }));
        Assert.False(ProdukcjaService.CzyMoznaPlanowac(printingOrder, new HashSet<int?>()));

        var partialSchedule = new Harmonogram { ListaPrzydzialow = [firstJob, secondJob] };
        var confirmedPrinting = new Dictionary<int, string> { [productionOrder.Id] = "Printing" };
        var hiddenPartial = ProdukcjaService.Przydzialy(
            ProdukcjaService.UkryjZsynchronizowane([partialSchedule], confirmedPrinting)).ToList();
        Assert.Equal(secondJob.Id, hiddenPartial.Where(ProdukcjaService.WidocznyWKolejce).Single().Id);
        Assert.True(ProdukcjaService.MaPostep(hiddenPartial[0]));
        Assert.True(ProdukcjaService.WidocznyWKolejce(firstJob));

        var unconfirmed = new Dictionary<int, string> { [productionOrder.Id] = "Accepted" };
        var beforeSync = ProdukcjaService.UkryjZsynchronizowane([partialSchedule], unconfirmed).Single();
        Assert.All(beforeSync.ListaPrzydzialow, x => Assert.True(ProdukcjaService.WidocznyWKolejce(x)));

        secondJob.Zadanie.Status = StatusZadaniaDruku.Ukonczone;
        Assert.Equal("Ready", ProdukcjaService.StatusDoWyslania(printingOrder, [firstJob, secondJob]));
        Assert.Null(ProdukcjaService.StatusDoWyslania(productionOrder with { Status = "Shipped" }, [firstJob, secondJob]));

        var testDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var storage = new ProdukcjaService(testDirectory.FullName);
            var shop = new Uri("https://shop.example/");
            var savedSchedule = new Harmonogram { DrukarkaId = Guid.NewGuid(), ListaPrzydzialow = [firstJob, secondJob] };
            var confirmedReady = new Dictionary<int, string> { [productionOrder.Id] = "Ready" };

            await storage.ZapiszAsync(shop, [savedSchedule]);
            var oldQueue = await storage.WczytajAsync(shop);
            Assert.All(ProdukcjaService.Przydzialy(oldQueue), x => Assert.True(ProdukcjaService.WidocznyWKolejce(x)));

            await storage.ZapiszAsync(shop, ProdukcjaService.UkryjZsynchronizowane(oldQueue, confirmedReady));
            var restored = ProdukcjaService.Przydzialy(await storage.WczytajAsync(shop)).ToList();
            Assert.Equal(firstJob.Id, restored[0].Id);
            Assert.Equal(2, restored[0].Zadanie.LiczbaSztuk);
            Assert.Equal("Ready", ProdukcjaService.StatusDoWyslania(printingOrder, restored));
            Assert.DoesNotContain(restored, ProdukcjaService.WidocznyWKolejce);
            Assert.Empty(await storage.WczytajAsync(new Uri("https://other.example/")));
        }
        finally
        {
            testDirectory.Delete(recursive: true);
        }
    }
}
