using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using Xunit;

namespace KalkulatorDrukow3D.Tests;

public sealed class BackendScheduleTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 23, 10, 0, 0, TimeSpan.FromHours(1));

    private static Drukarka MakePrinter(StatusDrukarki status = StatusDrukarki.Aktywna, bool enclosed = false) => new()
    {
        Nazwa = "Bambu P1S",
        Model = "P1S",
        Status = status,
        Parametry = new ParametryDrukarki
        {
            Materialy = ["PLA", "PETG"],
            Szerokosc = 256,
            Glebokosc = 256,
            Wysokosc = 256,
            SredniceDysz = [0.4m],
            SrednicaDyszy = 0.4m,
            Wielokolor = false,
            IloscSzpul = 1,
            ZamknietaKomora = enclosed
        }
    };

    private static PrzydzialDruku MakeAssignment(
        DateTimeOffset from,
        TimeSpan duration,
        StatusZadaniaDruku status = StatusZadaniaDruku.Zaplanowane,
        string material = "PLA",
        bool requiresChamber = false) =>
        new(from, from + duration)
        {
            Zadanie = new ZadanieDruku(duration)
            {
                Nazwa = "obudowa.3mf",
                IdPozycjiSklepu = 10,
                Material = material,
                WymaganeMaterialy = [material],
                SzerokoscMm = 60,
                GlebokoscMm = 60,
                WysokoscMm = 40,
                LiczbaSztuk = 1,
                LiczbaKolorow = 1,
                WymaganaSrednicaDyszy = 0.4m,
                WymagaZamknietejKomory = requiresChamber,
                Status = status,
                Zamowienie = new Zamowienie { IdSklepu = 1, NumerZewnetrzny = "ORD-1" }
            }
        };

    [Fact]
    public void HashSklepu_IsDeterministicAcrossTrailingSlashes()
    {
        var a = KolejkaLogika.HashSklepu("https://localhost:7109/");
        var b = KolejkaLogika.HashSklepu(" https://localhost:7109 ");
        var c = KolejkaLogika.HashSklepu("https://other.example/");

        Assert.Equal(64, a.Length);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void WalidujHarmonogramy_SortsValidAndRejectsInvalidSchedules()
    {
        var printerId = Guid.NewGuid();
        var second = MakeAssignment(Start.AddHours(2), TimeSpan.FromHours(1));
        var first = MakeAssignment(Start, TimeSpan.FromHours(1));
        var valid = new Harmonogram { DrukarkaId = printerId, ListaPrzydzialow = [second, first] };

        var normalized = KolejkaLogika.WalidujHarmonogramy([valid]);
        Assert.Single(normalized);
        Assert.Equal([first.Id, second.Id], normalized[0].ListaPrzydzialow.Select(p => p.Id));

        // Duplicate printer schedule
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.WalidujHarmonogramy([valid, new Harmonogram { DrukarkaId = printerId }]));

        // Overlapping intervals
        var overlapping = new Harmonogram
        {
            DrukarkaId = printerId,
            ListaPrzydzialow = [first, MakeAssignment(Start.AddMinutes(30), TimeSpan.FromHours(1))]
        };
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.WalidujHarmonogramy([overlapping]));

        // Two assignments simultaneously Drukuje on one printer
        var doublePrinting = new Harmonogram
        {
            DrukarkaId = printerId,
            ListaPrzydzialow =
            [
                MakeAssignment(Start, TimeSpan.FromHours(1), StatusZadaniaDruku.Drukuje),
                MakeAssignment(Start.AddHours(1), TimeSpan.FromHours(1), StatusZadaniaDruku.Drukuje)
            ]
        };
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.WalidujHarmonogramy([doublePrinting]));
    }

    [Fact]
    public void ZmienStatusPrzydzialu_SyncsPrinterStatusOnStartAndFinish()
    {
        var compatibility = new KompatybilnoscService();
        var printer = MakePrinter(StatusDrukarki.Aktywna);
        var job = MakeAssignment(Start, TimeSpan.FromHours(2), StatusZadaniaDruku.Zaplanowane);
        var schedule = new Harmonogram { DrukarkaId = printer.Id, ListaPrzydzialow = [job] };

        // Zaplanowane -> Drukuje sets printer to Drukuje
        var started = KolejkaLogika.ZmienStatusPrzydzialu(
            [schedule], job.Id, StatusZadaniaDruku.Drukuje, id => id == printer.Id ? printer : null, compatibility);

        Assert.Equal(StatusZadaniaDruku.Drukuje, started.Harmonogramy[0].ListaPrzydzialow[0].Zadanie.Status);
        Assert.NotNull(started.ZaktualizowanaDrukarka);
        Assert.Equal(StatusDrukarki.Drukuje, started.ZaktualizowanaDrukarka!.Status);

        // Drukuje -> Ukonczone restores printer to Aktywna
        var finished = KolejkaLogika.ZmienStatusPrzydzialu(
            started.Harmonogramy, job.Id, StatusZadaniaDruku.Ukonczone,
            id => id == printer.Id ? started.ZaktualizowanaDrukarka : null, compatibility);

        Assert.Equal(StatusZadaniaDruku.Ukonczone, finished.Harmonogramy[0].ListaPrzydzialow[0].Zadanie.Status);
        Assert.NotNull(finished.ZaktualizowanaDrukarka);
        Assert.Equal(StatusDrukarki.Aktywna, finished.ZaktualizowanaDrukarka!.Status);

        // Finishing while printer was manually set Nieaktywna does NOT reactivate it
        var inactivePrinter = printer with { Status = StatusDrukarki.Nieaktywna };
        var finishedInactive = KolejkaLogika.ZmienStatusPrzydzialu(
            started.Harmonogramy, job.Id, StatusZadaniaDruku.Ukonczone,
            id => id == printer.Id ? inactivePrinter : null, compatibility);
        Assert.Null(finishedInactive.ZaktualizowanaDrukarka);
    }

    [Fact]
    public void ZmienStatusPrzydzialu_EnforcesCompatibilityAndStateTransitions()
    {
        var compatibility = new KompatybilnoscService();
        var openPrinter = MakePrinter(StatusDrukarki.Aktywna, enclosed: false);
        var absJob = MakeAssignment(Start, TimeSpan.FromHours(2), StatusZadaniaDruku.Zaplanowane, "ABS", requiresChamber: true);
        var schedule = new Harmonogram { DrukarkaId = openPrinter.Id, ListaPrzydzialow = [absJob] };

        // Incompatible task rejected
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.ZmienStatusPrzydzialu(
            [schedule], absJob.Id, StatusZadaniaDruku.Drukuje, id => id == openPrinter.Id ? openPrinter : null, compatibility));

        // Invalid transition Zaplanowane -> Ukonczone rejected
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.ZmienStatusPrzydzialu(
            [schedule], absJob.Id, StatusZadaniaDruku.Ukonczone, id => id == openPrinter.Id ? openPrinter : null, compatibility));

        // Unknown assignment ID throws NieZnalezionoException
        Assert.Throws<NieZnalezionoException>(() => KolejkaLogika.ZmienStatusPrzydzialu(
            [schedule], Guid.NewGuid(), StatusZadaniaDruku.Drukuje, id => id == openPrinter.Id ? openPrinter : null, compatibility));
    }

    [Fact]
    public void StanKolejki_RoundTripsWithWebJsonDefaults()
    {
        var webJson = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var printer = MakePrinter();
        var job = MakeAssignment(Start, TimeSpan.FromMinutes(95), StatusZadaniaDruku.Drukuje) with { UkrytyPoSynchronizacji = true };
        var state = new StanKolejki(4, Start, [new Harmonogram { DrukarkaId = printer.Id, ListaPrzydzialow = [job] }]);

        var json = JsonSerializer.Serialize(state, webJson);
        var restored = JsonSerializer.Deserialize<StanKolejki>(json, webJson)!;

        Assert.Equal(4, restored.Version);
        Assert.Equal(Start, restored.UpdatedAt);
        var restoredJob = restored.Harmonogramy.Single().ListaPrzydzialow.Single();
        Assert.Equal(job.Id, restoredJob.Id);
        Assert.Equal(Start, restoredJob.DataRozpoczecia);
        Assert.Equal(Start + TimeSpan.FromMinutes(95), restoredJob.DataZakonczenia);
        Assert.Equal(TimeSpan.FromMinutes(95), restoredJob.Zadanie.CzasDruku);
        Assert.True(restoredJob.UkrytyPoSynchronizacji);
    }

    [Fact]
    public async Task KalkulatorApiClient_HandlesScheduleCrudStatusSyncAndVersionConflict()
    {
        var printer = MakePrinter();
        var job = MakeAssignment(Start, TimeSpan.FromHours(1));
        var schedule = new Harmonogram { DrukarkaId = printer.Id, ListaPrzydzialow = [job] };
        var serverVersion = 1;

        var handler = new DelegateHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/account/login")
                return JsonResp(HttpStatusCode.OK, new { accessToken = "tok-sched" });
            if (path == "/api/account/me")
                return JsonResp(HttpStatusCode.OK, new { id = "u1", email = "a@b.pl", sklepUrl = "https://shop.example/", sklepLogin = "admin@b.pl" });
            if (path == "/api/schedule" && request.Method == HttpMethod.Get)
                return JsonResp(HttpStatusCode.OK, new StanKolejkiApi(serverVersion, Start, [schedule]));
            if (path == "/api/schedule" && request.Method == HttpMethod.Put)
                return JsonResp(HttpStatusCode.Conflict, new { message = "Kolejka została zmieniona na innym urządzeniu." });
            if (path == $"/api/schedule/assignments/{job.Id}/status" && request.Method == HttpMethod.Patch)
            {
                serverVersion++;
                var startedJob = job with { Zadanie = job.Zadanie with { Status = StatusZadaniaDruku.Drukuje } };
                var updatedSchedule = schedule with { ListaPrzydzialow = [startedJob] };
                return JsonResp(HttpStatusCode.OK, new WynikZmianyStatusuPrzydzialuApi(
                    serverVersion, Start.AddMinutes(5), [updatedSchedule], printer with { Status = StatusDrukarki.Drukuje }));
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        using var client = new KalkulatorApiClient(http, new Uri("https://calc.example/"));
        await client.ZalogujAsync("a@b.pl", "haslo12345678");

        var loaded = await client.PobierzKolejkeAsync();
        Assert.Equal(1, loaded.Version);
        Assert.Single(loaded.Harmonogramy);

        var conflict = await Assert.ThrowsAsync<ApiException>(() => client.ZapiszKolejkeAsync(0, [schedule]));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var transitioned = await client.ZmienStatusPrzydzialuAsync(job.Id, 1, StatusZadaniaDruku.Drukuje);
        Assert.Equal(2, transitioned.Version);
        Assert.Equal(StatusZadaniaDruku.Drukuje, transitioned.Harmonogramy[0].ListaPrzydzialow[0].Zadanie.Status);
        Assert.Equal(StatusDrukarki.Drukuje, transitioned.Drukarka?.Status);
    }

    [Fact]
    public void ZmienStatusPrzydzialu_SupportsRollbackFailureAndRetry()
    {
        var compatibility = new KompatybilnoscService();
        var printer = MakePrinter(StatusDrukarki.Drukuje);
        var job = MakeAssignment(Start, TimeSpan.FromHours(2), StatusZadaniaDruku.Drukuje);
        var schedule = new Harmonogram { DrukarkaId = printer.Id, ListaPrzydzialow = [job] };

        // Rollback Drukuje -> Zaplanowane frees printer
        var rolledBack = KolejkaLogika.ZmienStatusPrzydzialu(
            [schedule], job.Id, StatusZadaniaDruku.Zaplanowane, id => id == printer.Id ? printer : null, compatibility);
        Assert.Equal(StatusZadaniaDruku.Zaplanowane, rolledBack.Harmonogramy[0].ListaPrzydzialow[0].Zadanie.Status);
        Assert.Equal(StatusDrukarki.Aktywna, rolledBack.ZaktualizowanaDrukarka?.Status);

        // Fail Drukuje -> Nieudane frees printer
        var failed = KolejkaLogika.ZmienStatusPrzydzialu(
            [schedule], job.Id, StatusZadaniaDruku.Nieudane, id => id == printer.Id ? printer : null, compatibility);
        Assert.Equal(StatusZadaniaDruku.Nieudane, failed.Harmonogramy[0].ListaPrzydzialow[0].Zadanie.Status);
        Assert.Equal(StatusDrukarki.Aktywna, failed.ZaktualizowanaDrukarka?.Status);

        // Retry Nieudane -> Zaplanowane
        var retried = KolejkaLogika.ZmienStatusPrzydzialu(
            failed.Harmonogramy, job.Id, StatusZadaniaDruku.Zaplanowane, id => id == printer.Id ? failed.ZaktualizowanaDrukarka : null, compatibility);
        Assert.Equal(StatusZadaniaDruku.Zaplanowane, retried.Harmonogramy[0].ListaPrzydzialow[0].Zadanie.Status);
        Assert.Null(retried.ZaktualizowanaDrukarka);
    }

    [Fact]
    public void PrzesunWKolejce_SwapsAdjacentPlannedJobsWithoutOverlap()
    {
        var printer = MakePrinter();
        var active = MakeAssignment(Start, TimeSpan.FromHours(1), StatusZadaniaDruku.Drukuje);
        var first = MakeAssignment(Start.AddHours(1), TimeSpan.FromHours(2), StatusZadaniaDruku.Zaplanowane);
        var second = MakeAssignment(Start.AddHours(3), TimeSpan.FromHours(1), StatusZadaniaDruku.Zaplanowane);
        var schedule = new Harmonogram { DrukarkaId = printer.Id, ListaPrzydzialow = [active, first, second] };

        // Cannot move first up past active Drukuje
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.PrzesunWKolejce([schedule], first.Id, -1));

        // Move second up (swap with first)
        var reordered = KolejkaLogika.PrzesunWKolejce([schedule], second.Id, -1);
        var items = reordered[0].ListaPrzydzialow;
        Assert.Equal([active.Id, second.Id, first.Id], items.Select(x => x.Id));
        Assert.Equal(Start.AddHours(1), items[1].DataRozpoczecia);
        Assert.Equal(Start.AddHours(2), items[1].DataZakonczenia);
        Assert.Equal(Start.AddHours(2), items[2].DataRozpoczecia);
        Assert.Equal(Start.AddHours(4), items[2].DataZakonczenia);
    }

    [Fact]
    public void PrzeniesPrzydzial_MovesToCompatibleBusyPrinterAndRejectsIncompatible()
    {
        var compatibility = new KompatybilnoscService();
        var sourcePrinter = MakePrinter(StatusDrukarki.Aktywna, enclosed: true);
        var busyTarget = MakePrinter(StatusDrukarki.Drukuje, enclosed: false);
        var inactiveTarget = MakePrinter(StatusDrukarki.Nieaktywna, enclosed: true);

        var existingOnTarget = MakeAssignment(Start, TimeSpan.FromHours(3), StatusZadaniaDruku.Drukuje);
        var plaJob = MakeAssignment(Start, TimeSpan.FromHours(1), StatusZadaniaDruku.Nieudane, "PLA", requiresChamber: false);
        var absJob = MakeAssignment(Start.AddHours(1), TimeSpan.FromHours(1), StatusZadaniaDruku.Zaplanowane, "ABS", requiresChamber: true);

        List<Harmonogram> schedules =
        [
            new() { DrukarkaId = sourcePrinter.Id, ListaPrzydzialow = [plaJob, absJob] },
            new() { DrukarkaId = busyTarget.Id, ListaPrzydzialow = [existingOnTarget] }
        ];

        // Moving failed PLA job to busyTarget queues it after existingOnTarget as Zaplanowane
        var moved = KolejkaLogika.PrzeniesPrzydzial(schedules, plaJob.Id, busyTarget, Start, compatibility);
        var targetJobs = moved.Single(h => h.DrukarkaId == busyTarget.Id).ListaPrzydzialow;
        Assert.Equal(2, targetJobs.Count);
        Assert.Equal(plaJob.Id, targetJobs[1].Id);
        Assert.Equal(StatusZadaniaDruku.Zaplanowane, targetJobs[1].Zadanie.Status);
        Assert.Equal(existingOnTarget.DataZakonczenia, targetJobs[1].DataRozpoczecia);

        // Moving ABS job to open printer rejected
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.PrzeniesPrzydzial(moved, absJob.Id, busyTarget, Start, compatibility));
        // Moving to inactive printer rejected
        Assert.Throws<BladKolejkiException>(() => KolejkaLogika.PrzeniesPrzydzial(moved, absJob.Id, inactiveTarget, Start, compatibility));
    }

    [Fact]
    public void ObsluzAwarieDrukarki_DisablesPrinterReassignsCompatibleAndReportsUnassignable()
    {
        var compatibility = new KompatybilnoscService();
        var broken = MakePrinter(StatusDrukarki.Drukuje, enclosed: true);
        broken.Parametry.Materialy.Add("ABS");
        var backup = MakePrinter(StatusDrukarki.Aktywna, enclosed: false);

        var doneJob = MakeAssignment(Start.AddHours(-2), TimeSpan.FromHours(1), StatusZadaniaDruku.Ukonczone, "PLA");
        var activePla = MakeAssignment(Start, TimeSpan.FromHours(1), StatusZadaniaDruku.Drukuje, "PLA");
        var queuedAbs = MakeAssignment(Start.AddHours(1), TimeSpan.FromHours(2), StatusZadaniaDruku.Zaplanowane, "ABS", requiresChamber: true);

        var schedule = new Harmonogram { DrukarkaId = broken.Id, ListaPrzydzialow = [doneJob, activePla, queuedAbs] };

        var result = KolejkaLogika.ObsluzAwarieDrukarki([schedule], broken, [broken, backup], Start, compatibility);

        Assert.Equal(StatusDrukarki.Nieaktywna, result.ZaktualizowanaDrukarka.Status);
        Assert.Equal(1, result.Przeniesione);
        Assert.Single(result.Nieprzydzielone);
        Assert.Contains("obudowa.3mf", result.Nieprzydzielone[0]);

        // Backup printer got the PLA job as Zaplanowane
        var backupSchedule = result.Harmonogramy.Single(h => h.DrukarkaId == backup.Id);
        Assert.Single(backupSchedule.ListaPrzydzialow);
        Assert.Equal(activePla.Id, backupSchedule.ListaPrzydzialow[0].Id);
        Assert.Equal(StatusZadaniaDruku.Zaplanowane, backupSchedule.ListaPrzydzialow[0].Zadanie.Status);

        // Broken printer retains Ukonczone history + unassignable ABS job marked Nieudane
        var brokenSchedule = result.Harmonogramy.Single(h => h.DrukarkaId == broken.Id);
        Assert.Equal(2, brokenSchedule.ListaPrzydzialow.Count);
        Assert.Contains(brokenSchedule.ListaPrzydzialow, p => p.Id == doneJob.Id && p.Zadanie.Status == StatusZadaniaDruku.Ukonczone);
        Assert.Contains(brokenSchedule.ListaPrzydzialow, p => p.Id == queuedAbs.Id && p.Zadanie.Status == StatusZadaniaDruku.Nieudane);
    }

    private static HttpResponseMessage JsonResp(HttpStatusCode status, object payload) =>
        new(status) { Content = JsonContent.Create(payload) };

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> fn)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fn(request, cancellationToken));
    }
}
