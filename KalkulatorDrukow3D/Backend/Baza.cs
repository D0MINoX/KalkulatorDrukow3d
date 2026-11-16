using System.Text.Json;
using KalkulatorDrukow3D.Models;
using MySqlConnector;

sealed record Konto(string Id, string Email, string HasloHash, string SklepUrl, string SklepLogin, string SklepHaslo);

sealed class Baza(IConfiguration configuration)
{
    private readonly string connectionString = configuration.GetConnectionString("Kalkulator")
        ?? throw new InvalidOperationException("Ustaw ConnectionStrings:Kalkulator dla bazy kalkulator3d.");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<MySqlConnection> PolaczAsync(CancellationToken ct)
    {
        var connection = new MySqlConnection(connectionString);
        try { await connection.OpenAsync(ct); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static MySqlCommand Polecenie(MySqlConnection db, string sql, params (string Name, object Value)[] parametry)
    {
        var command = new MySqlCommand(sql, db);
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
}
