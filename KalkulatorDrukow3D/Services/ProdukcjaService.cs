using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class ProdukcjaService(string katalogDanych)
{
    private string Sciezka(Uri sklep)
    {
        var klucz = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sklep.AbsoluteUri.TrimEnd('/'))));
        return Path.Combine(katalogDanych, $"kolejka-{klucz}.json");
    }

    public bool MaLokalnyPlik(Uri sklep) => File.Exists(Sciezka(sklep));

    public void UsunLokalnyPlik(Uri sklep)
    {
        var path = Sciezka(sklep);
        if (File.Exists(path))
            File.Delete(path);
    }

    public async Task<List<Harmonogram>> WczytajAsync(Uri sklep)
    {
        var path = Sciezka(sklep);
        if (!File.Exists(path)) return [];
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<Harmonogram>>(stream)
            ?? throw new InvalidDataException("Plik kolejki jest pusty.");
    }

    public async Task ZapiszAsync(Uri sklep, IReadOnlyList<Harmonogram> harmonogramy)
    {
        var path = Sciezka(sklep);
        var temporary = path + ".tmp";
        await using (var stream = File.Create(temporary))
            await JsonSerializer.SerializeAsync(stream, harmonogramy);
        File.Move(temporary, path, overwrite: true);
    }

    public static IEnumerable<PrzydzialDruku> Przydzialy(IEnumerable<Harmonogram> harmonogramy) =>
        harmonogramy.SelectMany(x => x.ListaPrzydzialow);

    public static bool MaPostep(PrzydzialDruku przydzial) =>
        przydzial.Zadanie.Status is StatusZadaniaDruku.Drukuje or StatusZadaniaDruku.Ukonczone;

    public static bool WidocznyWKolejce(PrzydzialDruku przydzial) =>
        przydzial.Zadanie.Status != StatusZadaniaDruku.Ukonczone || !przydzial.UkrytyPoSynchronizacji;

    public static List<Harmonogram> UkryjZsynchronizowane(
        IEnumerable<Harmonogram> harmonogramy,
        IReadOnlyDictionary<int, string> statusySklepu) =>
        harmonogramy.Select(harmonogram => harmonogram with
        {
            ListaPrzydzialow = harmonogram.ListaPrzydzialow.Select(przydzial =>
                przydzial.Zadanie.Status == StatusZadaniaDruku.Ukonczone &&
                przydzial.Zadanie.Zamowienie.IdSklepu is int id &&
                statusySklepu.TryGetValue(id, out var status) &&
                status is "Printing" or "Ready" or "Shipped" or "Completed"
                    ? przydzial with { UkrytyPoSynchronizacji = true }
                    : przydzial).ToList()
        }).ToList();

    public static bool CzyMoznaPlanowac(ZamowienieApi order, ISet<int?> lokalnieRozpoczete) =>
        order.Status is "Paid" or "Accepted" ||
        (order.Status == "Printing" && lokalnieRozpoczete.Contains(order.Id));

    public static string? StatusDoWyslania(ZamowienieApi order, IEnumerable<PrzydzialDruku> przydzialy)
    {
        if (order.Status is not ("Paid" or "Accepted" or "Printing")) return null;
        var zadania = przydzialy.Where(x => x.Zadanie.Zamowienie.IdSklepu == order.Id).ToList();
        if (order.Items.Count > 0 && order.Items.All(item => zadania.Any(x =>
            x.Zadanie.IdPozycjiSklepu == item.Id &&
            x.Zadanie.LiczbaSztuk == item.Quantity &&
            x.Zadanie.Status == StatusZadaniaDruku.Ukonczone)))
            return "Ready";

        return order.Status != "Printing" && zadania.Any(MaPostep) ? "Printing" : null;
    }
}
