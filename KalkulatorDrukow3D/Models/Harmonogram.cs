namespace KalkulatorDrukow3D.Models;

public sealed record Harmonogram
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DrukarkaId { get; init; }
    public List<PrzydzialDruku> ListaPrzydzialow { get; init; } = [];

    private static bool CzyZajmujeCzasDrukarki(PrzydzialDruku p) =>
        !p.UkrytyPoSynchronizacji &&
        p.Zadanie?.Status is not (StatusZadaniaDruku.Ukonczone or StatusZadaniaDruku.Nieudane);

    public void DodajPrzydzial(PrzydzialDruku przydzial)
    {
        ArgumentNullException.ThrowIfNull(przydzial);
        if (przydzial.DataZakonczenia <= przydzial.DataRozpoczecia)
            throw new ArgumentException("Koniec musi następować po początku.", nameof(przydzial));
        if (ListaPrzydzialow.Any(p => p.Id == przydzial.Id))
            throw new ArgumentException("Przydział już istnieje.", nameof(przydzial));
        if (CzyZajmujeCzasDrukarki(przydzial) &&
            ListaPrzydzialow.Any(p => CzyZajmujeCzasDrukarki(p) &&
                przydzial.DataRozpoczecia < p.DataZakonczenia &&
                przydzial.DataZakonczenia > p.DataRozpoczecia))
            throw new ArgumentException("Termin koliduje z innym przydziałem.", nameof(przydzial));
        ListaPrzydzialow.Add(przydzial);
    }

    public bool UsunPrzydzial(Guid id) => ListaPrzydzialow.RemoveAll(p => p.Id == id) > 0;
}
