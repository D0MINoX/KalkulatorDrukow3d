using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.Services;

public sealed class ZamowienieService(SklepApiService api)
{
    public Task<IReadOnlyList<ZamowienieApi>> OdswiezZamowieniaAsync() => api.GetOrdersAsync();

    public static ZleceniePlanowania PrzygotujZlecenie(ZamowienieApi source)
    {
        var order = SklepOrderMapper.ToOrder(source);
        return new()
        {
            Zamowienie = order,
            DataUtworzenia = source.CreatedAt,
            Zadania = source.Items.Select(item => SklepOrderMapper.ToPrintTask(item, order)).ToList()
        };
    }

    public Task ZmienStatusAsync(Uri sklep, int id, string status) => api.ZmienStatusZamowieniaAsync(sklep, id, status);
}
