using KalkulatorDrukow3D.Models;

namespace KalkulatorDrukow3D.ViewModels;

public sealed class DrukarkaListItemViewModel
{
    public DrukarkaListItemViewModel(Drukarka drukarka) => Drukarka = drukarka;

    public Drukarka Drukarka { get; }
    public string Nazwa => Drukarka.Nazwa;
    public string Model => Drukarka.Model;
    public string MaterialyOpis => $"Materiały: {string.Join(", ", Drukarka.Parametry.Materialy)}";
    public string PoleRoboczeOpis => $"Pole robocze: {Drukarka.Parametry.Szerokosc} × {Drukarka.Parametry.Glebokosc} × {Drukarka.Parametry.Wysokosc} mm (X × Y × Z)";
    public string MozliwosciOpis
    {
        get
        {
            var dysze = Drukarka.Parametry.SredniceDysz.Count > 1
                ? $"dysze {string.Join(" / ", Drukarka.Parametry.SredniceDysz)} mm (założona {Drukarka.Parametry.SrednicaDyszy:0.##} mm)"
                : $"dysza {Drukarka.Parametry.SrednicaDyszy:0.##} mm";
            return $"{(Drukarka.Parametry.Wielokolor ? $"Wielokolor • {Drukarka.Parametry.IloscSzpul} szpul" : "Jeden kolor • 1 szpula")} • {dysze} • {(Drukarka.Parametry.ZamknietaKomora ? "zamknięta komora" : "otwarta komora")}";
        }
    }
    public string StatusOpis => Drukarka.Status switch
    {
        StatusDrukarki.Aktywna => "Aktywna — gotowa do pracy",
        StatusDrukarki.Drukuje => "Drukuje — w trakcie pracy",
        _ => "Nieaktywna — wyłączona z planowania"
    };
    public bool MoznaPrzelaczycStatus => Drukarka.Status != StatusDrukarki.Drukuje;
    public string PrzyciskStatusuTekst => Drukarka.Status == StatusDrukarki.Aktywna ? "Wyłącz" : "Aktywuj";
}
