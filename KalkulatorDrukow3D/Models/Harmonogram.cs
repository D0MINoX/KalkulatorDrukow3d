namespace KalkulatorDrukow3D.Models;

public sealed record Harmonogram
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DrukarkaId { get; init; }
    public List<PrzydzialDruku> ListaPrzydzialow { get; init; } = [];

    public void DodajPrzydzial(PrzydzialDruku przydzial)
    {
        ArgumentNullException.ThrowIfNull(przydzial);
        if (przydzial.DataZakonczenia <= przydzial.DataRozpoczecia)
            throw new ArgumentException("Koniec musi następować po początku.", nameof(przydzial));
        if (ListaPrzydzialow.Any(p => p.Id == przydzial.Id))
            throw new ArgumentException("Przydział już istnieje.", nameof(przydzial));
        if (ListaPrzydzialow.Any(p => przydzial.DataRozpoczecia < p.DataZakonczenia && przydzial.DataZakonczenia > p.DataRozpoczecia))
            throw new ArgumentException("Termin koliduje z innym przydziałem.", nameof(przydzial));
        ListaPrzydzialow.Add(przydzial);
    }

    public bool UsunPrzydzial(Guid id) => ListaPrzydzialow.RemoveAll(p => p.Id == id) > 0;
}
