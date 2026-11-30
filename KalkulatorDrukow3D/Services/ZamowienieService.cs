using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class ZamowienieService(KalkulatorApiClient api)
{
    public Task<IReadOnlyList<ZamowienieApi>> OdswiezZamowieniaAsync() => api.GetOrdersAsync();

    public static ZleceniePlanowania PrzygotujZlecenie(ZamowienieApi source)
    {
        var order = SklepOrderMapper.ToOrder(source);
        return new()
        {
            Zamowienie = order,
            DataUtworzenia = source.CreatedAt,
            Zadania = source.Items.Select(item => SklepOrderMapper.ToPrintTask(item, order)).ToList(),
            PozycjeBezFilamentu = source.Items.Where(i => !i.FilamentInStock).Select(i => i.Id).ToHashSet()
        };
    }

    public Task ZmienStatusAsync(Uri sklep, int id, string status) => api.ZmienStatusZamowieniaAsync(sklep, id, status);

    public Task ZmianaStatusuAsync(Uri sklep, int id, string status) => api.AktualizujStatusAsync(sklep, id, status);

    public Task<IReadOnlyList<WynikZmianyStatusuApi>> ZmienStatusyAsync(
        Uri sklep,
        IReadOnlyList<ZmianaStatusuZamowieniaApi> zmiany,
        CancellationToken cancellationToken = default) =>
        api.ZmienStatusyZamowienAsync(sklep, zmiany, cancellationToken);
}
