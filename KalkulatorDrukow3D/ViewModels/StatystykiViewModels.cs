using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D.ViewModels;

public sealed class StatystykaDrukarkiViewModel(StatystykaDrukarkiApi source)
{
    public string Nazwa => source.Nazwa;
    public string Podsumowanie => $"{source.Ukonczone} ukończ. • {source.Nieudane} nieud. • {source.GodzinyDruku:0.#} h";
    public string UdzialOpis => $"{source.UdzialProcent:0.#}%";
    public double UdzialPostep => Math.Clamp(source.UdzialProcent / 100.0, 0, 1);
}

public sealed class StatystykaMaterialuViewModel(StatystykaMaterialuApi source)
{
    public string Material => source.Material;
    public string Podsumowanie => $"{source.LiczbaWydrukow} wydr. • {source.GodzinyDruku:0.#} h";
}

public sealed class WpisHistoriiViewModel(WpisHistoriiWydrukuApi source)
{
    public string Naglowek => $"{source.NumerZamowienia} • {source.NazwaZadania}";
    public string Szczegoly => $"{source.DrukarkaNazwa} • {source.Material} • {source.LiczbaSztuk} szt. • {FormatMinuty(source.CzasMinut)}";
    public string DataOpis => source.Zakonczono.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public bool CzyNieudane => source.Status == StatusZadaniaDruku.Nieudane;
    public string StatusOpis => CzyNieudane ? "NIEUDANY" : "UKOŃCZONY";

    private static string FormatMinuty(int minuty)
    {
        var h = minuty / 60;
        var m = minuty % 60;
        return h > 0 ? $"{h} h {m} min" : $"{m} min";
    }
}
