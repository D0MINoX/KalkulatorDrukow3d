using System.Text.Json;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using MySqlConnector;

sealed record Konto(string Id, string Email, string HasloHash, string SklepUrl, string SklepLogin, string SklepHaslo);

sealed class Baza(IConfiguration configuration)
{
    private readonly string connectionString = configuration.GetConnectionString("Kalkulator")
        ?? throw new InvalidOperationException("Ustaw ConnectionStrings:Kalkulator dla bazy kalkulator3d.");
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<MySqlConnection> PolaczAsync(CancellationToken ct)
    {
        var connection = new MySqlConnection(connectionString);
        try { await connection.OpenAsync(ct); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static MySqlCommand Polecenie(MySqlConnection db, string sql, params (string Name, object Value)[] parametry) =>
        Polecenie(db, null, sql, parametry);

    private static MySqlCommand Polecenie(MySqlConnection db, MySqlTransaction? tx, string sql, params (string Name, object Value)[] parametry)
    {
        var command = new MySqlCommand(sql, db, tx);
        foreach (var (name, value) in parametry) command.Parameters.AddWithValue(name, value);
        return command;
    }

    public async Task<Konto?> KontoAsync(string klucz, bool poEmailu, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        var sql = poEmailu
            ? "SELECT id,email,haslo_hash,sklep_url,sklep_login,sklep_haslo FROM konta WHERE email=@klucz"
            : "SELECT id,email,haslo_hash,sklep_url,sklep_login,sklep_haslo FROM konta WHERE id=@klucz";
        await using var cmd = Polecenie(db, sql, ("@klucz", klucz));
        await using var read = await cmd.ExecuteReaderAsync(ct);
        return await read.ReadAsync(ct)
            ? new(read.GetGuid(0).ToString("D"), read.GetString(1), read.GetString(2),
                read.GetString(3), read.GetString(4), read.GetString(5))
            : null;
    }

    public async Task DodajKontoAsync(Konto konto, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        await using var cmd = Polecenie(db, """
            INSERT INTO konta (id,email,haslo_hash,sklep_url,sklep_login,sklep_haslo)
            VALUES (@id,@email,@hash,@url,@login,@secret)
            """, ("@id", konto.Id), ("@email", konto.Email), ("@hash", konto.HasloHash),
            ("@url", konto.SklepUrl), ("@login", konto.SklepLogin), ("@secret", konto.SklepHaslo));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<Drukarka>> DrukarkiAsync(string konto, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        await using var cmd = Polecenie(db, "SELECT dane FROM drukarki WHERE konto_id=@konto", ("@konto", konto));
        await using var read = await cmd.ExecuteReaderAsync(ct);
        var drukarki = new List<Drukarka>();
        while (await read.ReadAsync(ct))
            drukarki.Add(JsonSerializer.Deserialize<Drukarka>(read.GetString(0), Json)
                ?? throw new InvalidDataException("Brak danych drukarki."));
        return drukarki.OrderBy(d => d.Nazwa).ToList();
    }

    public async Task ZapiszSklepAsync(string id, string url, string login, string secret, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        await using var cmd = Polecenie(db,
            "UPDATE konta SET sklep_url=@url,sklep_login=@login,sklep_haslo=@secret WHERE id=@id",
            ("@url", url), ("@login", login), ("@secret", secret), ("@id", id));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task ZapiszDrukarkeAsync(string konto, Drukarka d, bool import, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        var sql = """
            INSERT INTO drukarki (konto_id,id,dane) VALUES (@konto,@id,@dane)
            """ + (import ? " ON DUPLICATE KEY UPDATE id=id" : " ON DUPLICATE KEY UPDATE dane=VALUES(dane)");
        await using var cmd = Polecenie(db, sql, ("@konto", konto), ("@id", d.Id.ToString()),
            ("@dane", JsonSerializer.Serialize(d, Json)));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UsunDrukarkeAsync(string konto, Guid id, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        await using var cmd = Polecenie(db, "DELETE FROM drukarki WHERE konto_id=@konto AND id=@id",
            ("@konto", konto), ("@id", id.ToString()));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<StanKolejki> PobierzKolejkeAsync(string konto, string sklepUrl, CancellationToken ct)
    {
        await using var db = await PolaczAsync(ct);
        var hash = KolejkaLogika.HashSklepu(sklepUrl);
        await using var cmd = Polecenie(db,
            "SELECT wersja,zaktualizowano,dane FROM harmonogramy WHERE konto_id=@konto AND sklep_hash=@hash",
            ("@konto", konto), ("@hash", hash));
        await using var read = await cmd.ExecuteReaderAsync(ct);
        if (!await read.ReadAsync(ct))
            return new(0, null, []);
        var wersja = read.GetInt32(0);
        var utc = DateTime.SpecifyKind(read.GetDateTime(1), DateTimeKind.Utc);
        var lista = JsonSerializer.Deserialize<List<Harmonogram>>(read.GetString(2), Json)
            ?? throw new InvalidDataException("Brak danych kolejki.");
        return new(wersja, new DateTimeOffset(utc, TimeSpan.Zero), lista);
    }

    public async Task<StanKolejki> ZapiszKolejkeAsync(
        string konto,
        string sklepUrl,
        int expectedVersion,
        List<Harmonogram> harmonogramy,
        CancellationToken ct)
    {
        if (expectedVersion < 0)
            throw new BladKolejkiException("Nieprawidłowy numer wersji kolejki.");

        await using var db = await PolaczAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var hash = KolejkaLogika.HashSklepu(sklepUrl);

        int currentVersion = 0;
        await using (var select = Polecenie(db, tx,
            "SELECT wersja FROM harmonogramy WHERE konto_id=@konto AND sklep_hash=@hash FOR UPDATE",
            ("@konto", konto), ("@hash", hash)))
        await using (var read = await select.ExecuteReaderAsync(ct))
        {
            if (await read.ReadAsync(ct))
                currentVersion = read.GetInt32(0);
        }

        if (currentVersion != expectedVersion)
            throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");

        var nowUtc = DateTime.UtcNow;
        var newVersion = expectedVersion + 1;
        var json = JsonSerializer.Serialize(harmonogramy, Json);

        try
        {
            if (currentVersion == 0)
            {
                await using var insert = Polecenie(db, tx, """
                    INSERT INTO harmonogramy (konto_id,sklep_hash,sklep_url,wersja,zaktualizowano,dane)
                    VALUES (@konto,@hash,@url,@wersja,@czas,@dane)
                    """, ("@konto", konto), ("@hash", hash), ("@url", sklepUrl),
                    ("@wersja", newVersion), ("@czas", nowUtc), ("@dane", json));
                await insert.ExecuteNonQueryAsync(ct);
            }
            else
            {
                await using var update = Polecenie(db, tx, """
                    UPDATE harmonogramy
                    SET sklep_url=@url,wersja=@wersja,zaktualizowano=@czas,dane=@dane
                    WHERE konto_id=@konto AND sklep_hash=@hash AND wersja=@expected
                    """, ("@url", sklepUrl), ("@wersja", newVersion), ("@czas", nowUtc), ("@dane", json),
                    ("@konto", konto), ("@hash", hash), ("@expected", expectedVersion));
                if (await update.ExecuteNonQueryAsync(ct) == 0)
                    throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");
            }
            await tx.CommitAsync(ct);
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");
        }

        return new(newVersion, new DateTimeOffset(nowUtc, TimeSpan.Zero), harmonogramy);
    }

    public async Task<WynikZmianyStatusuPrzydzialu> ZmienStatusPrzydzialuAsync(
        string konto,
        string sklepUrl,
        Guid przydzialId,
        int expectedVersion,
        StatusZadaniaDruku nowyStatus,
        KompatybilnoscService kompatybilnosc,
        CancellationToken ct)
    {
        if (expectedVersion <= 0)
            throw new BladKolejkiException("Nieprawidłowy numer wersji kolejki.");

        await using var db = await PolaczAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var hash = KolejkaLogika.HashSklepu(sklepUrl);

        int currentVersion;
        List<Harmonogram> obecne;
        await using (var select = Polecenie(db, tx,
            "SELECT wersja,dane FROM harmonogramy WHERE konto_id=@konto AND sklep_hash=@hash FOR UPDATE",
            ("@konto", konto), ("@hash", hash)))
        await using (var read = await select.ExecuteReaderAsync(ct))
        {
            if (!await read.ReadAsync(ct))
                throw new NieZnalezionoException("Brak zapisanej kolejki dla tego sklepu.");
            currentVersion = read.GetInt32(0);
            obecne = JsonSerializer.Deserialize<List<Harmonogram>>(read.GetString(1), Json)
                ?? throw new InvalidDataException("Brak danych kolejki.");
        }

        if (currentVersion != expectedVersion)
            throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");

        var docelowy = obecne.FirstOrDefault(h => h.ListaPrzydzialow.Any(p => p.Id == przydzialId))
            ?? throw new NieZnalezionoException("Nie znaleziono wskazanego przydziału w kolejce.");

        Drukarka? drukarka = null;
        await using (var selectPrinter = Polecenie(db, tx,
            "SELECT dane FROM drukarki WHERE konto_id=@konto AND id=@id FOR UPDATE",
            ("@konto", konto), ("@id", docelowy.DrukarkaId.ToString())))
        await using (var readPrinter = await selectPrinter.ExecuteReaderAsync(ct))
        {
            if (await readPrinter.ReadAsync(ct))
                drukarka = JsonSerializer.Deserialize<Drukarka>(readPrinter.GetString(0), Json);
        }

        var przejscie = KolejkaLogika.ZmienStatusPrzydzialu(
            obecne,
            przydzialId,
            nowyStatus,
            id => drukarka is not null && drukarka.Id == id ? drukarka : null,
            kompatybilnosc);

        var nowUtc = DateTime.UtcNow;
        var newVersion = expectedVersion + 1;

        await using (var updateSchedule = Polecenie(db, tx, """
            UPDATE harmonogramy
            SET wersja=@wersja,zaktualizowano=@czas,dane=@dane
            WHERE konto_id=@konto AND sklep_hash=@hash AND wersja=@expected
            """, ("@wersja", newVersion), ("@czas", nowUtc), ("@dane", JsonSerializer.Serialize(przejscie.Harmonogramy, Json)),
            ("@konto", konto), ("@hash", hash), ("@expected", expectedVersion)))
        {
            if (await updateSchedule.ExecuteNonQueryAsync(ct) == 0)
                throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");
        }

        if (przejscie.ZaktualizowanaDrukarka is { } updatedPrinter)
        {
            await using var updatePrinter = Polecenie(db, tx,
                "UPDATE drukarki SET dane=@dane WHERE konto_id=@konto AND id=@id",
                ("@dane", JsonSerializer.Serialize(updatedPrinter, Json)),
                ("@konto", konto), ("@id", updatedPrinter.Id.ToString()));
            await updatePrinter.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new(newVersion, new DateTimeOffset(nowUtc, TimeSpan.Zero), przejscie.Harmonogramy, przejscie.ZaktualizowanaDrukarka);
    }

    public async Task<StanKolejki> PrzesunWKolejceAsync(
        string konto,
        string sklepUrl,
        Guid przydzialId,
        int expectedVersion,
        int kierunek,
        CancellationToken ct)
    {
        if (expectedVersion <= 0)
            throw new BladKolejkiException("Nieprawidłowy numer wersji kolejki.");

        await using var db = await PolaczAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var hash = KolejkaLogika.HashSklepu(sklepUrl);

        var obecne = await PobierzKolejkeZBlokadaAsync(db, tx, konto, hash, expectedVersion, ct);
        var zaktualizowane = KolejkaLogika.PrzesunWKolejce(obecne, przydzialId, kierunek);

        var nowUtc = DateTime.UtcNow;
        var newVersion = expectedVersion + 1;
        await ZapiszZaktualizowanaKolejkeAsync(db, tx, konto, hash, expectedVersion, newVersion, nowUtc, zaktualizowane, ct);
        await tx.CommitAsync(ct);
        return new(newVersion, new DateTimeOffset(nowUtc, TimeSpan.Zero), zaktualizowane);
    }

    public async Task<StanKolejki> PrzeniesPrzydzialAsync(
        string konto,
        string sklepUrl,
        Guid przydzialId,
        Guid docelowaDrukarkaId,
        int expectedVersion,
        KompatybilnoscService kompatybilnosc,
        CancellationToken ct)
    {
        if (expectedVersion <= 0)
            throw new BladKolejkiException("Nieprawidłowy numer wersji kolejki.");

        await using var db = await PolaczAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var hash = KolejkaLogika.HashSklepu(sklepUrl);

        var obecne = await PobierzKolejkeZBlokadaAsync(db, tx, konto, hash, expectedVersion, ct);

        Drukarka? docelowa = null;
        await using (var selectPrinter = Polecenie(db, tx,
            "SELECT dane FROM drukarki WHERE konto_id=@konto AND id=@id FOR UPDATE",
            ("@konto", konto), ("@id", docelowaDrukarkaId.ToString())))
        await using (var readPrinter = await selectPrinter.ExecuteReaderAsync(ct))
        {
            if (await readPrinter.ReadAsync(ct))
                docelowa = JsonSerializer.Deserialize<Drukarka>(readPrinter.GetString(0), Json);
        }
        if (docelowa is null)
            throw new NieZnalezionoException("Nie znaleziono docelowej drukarki.");

        var zaktualizowane = KolejkaLogika.PrzeniesPrzydzial(obecne, przydzialId, docelowa, DateTimeOffset.UtcNow, kompatybilnosc);

        var nowUtc = DateTime.UtcNow;
        var newVersion = expectedVersion + 1;
        await ZapiszZaktualizowanaKolejkeAsync(db, tx, konto, hash, expectedVersion, newVersion, nowUtc, zaktualizowane, ct);
        await tx.CommitAsync(ct);
        return new(newVersion, new DateTimeOffset(nowUtc, TimeSpan.Zero), zaktualizowane);
    }

    public async Task<WynikAwariiDrukarki> ObsluzAwarieDrukarkiAsync(
        string konto,
        string sklepUrl,
        Guid drukarkaId,
        int expectedVersion,
        KompatybilnoscService kompatybilnosc,
        CancellationToken ct)
    {
        if (expectedVersion < 0)
            throw new BladKolejkiException("Nieprawidłowy numer wersji kolejki.");

        await using var db = await PolaczAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var hash = KolejkaLogika.HashSklepu(sklepUrl);

        int currentVersion = 0;
        List<Harmonogram> obecne = [];
        await using (var select = Polecenie(db, tx,
            "SELECT wersja,dane FROM harmonogramy WHERE konto_id=@konto AND sklep_hash=@hash FOR UPDATE",
            ("@konto", konto), ("@hash", hash)))
        await using (var read = await select.ExecuteReaderAsync(ct))
        {
            if (await read.ReadAsync(ct))
            {
                currentVersion = read.GetInt32(0);
                obecne = JsonSerializer.Deserialize<List<Harmonogram>>(read.GetString(1), Json)
                    ?? throw new InvalidDataException("Brak danych kolejki.");
            }
        }
        if (currentVersion != expectedVersion)
            throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");

        var drukarki = new List<Drukarka>();
        await using (var selectPrinters = Polecenie(db, tx,
            "SELECT dane FROM drukarki WHERE konto_id=@konto FOR UPDATE", ("@konto", konto)))
        await using (var readPrinters = await selectPrinters.ExecuteReaderAsync(ct))
        {
            while (await readPrinters.ReadAsync(ct))
                drukarki.Add(JsonSerializer.Deserialize<Drukarka>(readPrinters.GetString(0), Json)
                    ?? throw new InvalidDataException("Brak danych drukarki."));
        }

        var awaryjna = drukarki.FirstOrDefault(d => d.Id == drukarkaId)
            ?? throw new NieZnalezionoException("Nie znaleziono wskazanej drukarki.");

        var wynik = KolejkaLogika.ObsluzAwarieDrukarki(obecne, awaryjna, drukarki, DateTimeOffset.UtcNow, kompatybilnosc);

        await using (var updatePrinter = Polecenie(db, tx,
            "UPDATE drukarki SET dane=@dane WHERE konto_id=@konto AND id=@id",
            ("@dane", JsonSerializer.Serialize(wynik.ZaktualizowanaDrukarka, Json)),
            ("@konto", konto), ("@id", drukarkaId.ToString())))
        {
            await updatePrinter.ExecuteNonQueryAsync(ct);
        }

        var nowUtc = DateTime.UtcNow;
        var newVersion = currentVersion;
        if (currentVersion > 0)
        {
            newVersion = expectedVersion + 1;
            await ZapiszZaktualizowanaKolejkeAsync(db, tx, konto, hash, expectedVersion, newVersion, nowUtc, wynik.Harmonogramy, ct);
        }

        await tx.CommitAsync(ct);
        return new(newVersion, new DateTimeOffset(nowUtc, TimeSpan.Zero), wynik.Harmonogramy,
            wynik.ZaktualizowanaDrukarka, wynik.Przeniesione, wynik.Nieprzydzielone);
    }

    private static async Task<List<Harmonogram>> PobierzKolejkeZBlokadaAsync(
        MySqlConnection db, MySqlTransaction tx, string konto, string hash, int expectedVersion, CancellationToken ct)
    {
        int currentVersion;
        List<Harmonogram> obecne;
        await using (var select = Polecenie(db, tx,
            "SELECT wersja,dane FROM harmonogramy WHERE konto_id=@konto AND sklep_hash=@hash FOR UPDATE",
            ("@konto", konto), ("@hash", hash)))
        await using (var read = await select.ExecuteReaderAsync(ct))
        {
            if (!await read.ReadAsync(ct))
                throw new NieZnalezionoException("Brak zapisanej kolejki dla tego sklepu.");
            currentVersion = read.GetInt32(0);
            obecne = JsonSerializer.Deserialize<List<Harmonogram>>(read.GetString(1), Json)
                ?? throw new InvalidDataException("Brak danych kolejki.");
        }
        if (currentVersion != expectedVersion)
            throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");
        return obecne;
    }

    private static async Task ZapiszZaktualizowanaKolejkeAsync(
        MySqlConnection db, MySqlTransaction tx, string konto, string hash,
        int expectedVersion, int newVersion, DateTime nowUtc, List<Harmonogram> harmonogramy, CancellationToken ct)
    {
        await using var updateSchedule = Polecenie(db, tx, """
            UPDATE harmonogramy
            SET wersja=@wersja,zaktualizowano=@czas,dane=@dane
            WHERE konto_id=@konto AND sklep_hash=@hash AND wersja=@expected
            """, ("@wersja", newVersion), ("@czas", nowUtc), ("@dane", JsonSerializer.Serialize(harmonogramy, Json)),
            ("@konto", konto), ("@hash", hash), ("@expected", expectedVersion));
        if (await updateSchedule.ExecuteNonQueryAsync(ct) == 0)
            throw new KonfliktWersjiException("Kolejka została zmieniona na innym urządzeniu. Odśwież kolejkę i spróbuj ponownie.");
    }
}
