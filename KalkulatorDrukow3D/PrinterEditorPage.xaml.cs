using System.Collections.ObjectModel;
using System.Globalization;
using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class PrinterEditorPage : ContentPage
{
    private readonly DrukarkaService store;
    private readonly Drukarka original;
    private bool busy;
    private bool initializing = true;
    private List<decimal> mountedNozzleValues = [];
    public ObservableCollection<MaterialGroup> MaterialGroups { get; } = [];
    public ObservableCollection<SelectionOption> NozzleOptions { get; } = [];

    public PrinterEditorPage(DrukarkaService store, Drukarka printer)
    {
        this.store = store;
        original = printer;
        InitializeComponent();
        Title = store.Printers.Any(p => p.Id == printer.Id) ? "Edytuj drukarkę" : "Nowa drukarka";
        deleteButton.IsVisible = store.Printers.Any(p => p.Id == printer.Id);
        heading.Text = Title;
        name.Text = printer.Nazwa;
        model.Text = printer.Model;
        width.Text = printer.Parametry.Szerokosc.ToString(CultureInfo.CurrentCulture);
        depth.Text = printer.Parametry.Glebokosc.ToString(CultureInfo.CurrentCulture);
        height.Text = printer.Parametry.Wysokosc.ToString(CultureInfo.CurrentCulture);
        spools.Text = printer.Parametry.IloscSzpul.ToString();
        multicolor.IsToggled = printer.Parametry.Wielokolor;
        enclosed.IsToggled = printer.Parametry.ZamknietaKomora;
        status.SelectedIndex = (int)printer.Status;
        notes.Text = printer.Notatki;

        foreach (var group in FilamentCatalog.Groups)
            MaterialGroups.Add(new MaterialGroup
            {
                Title = group.Group,
                Options = new(group.Materials.Select(m => new SelectionOption
                {
                    Label = m,
                    IsSelected = printer.Parametry.Materialy.Contains(m, StringComparer.OrdinalIgnoreCase)
                }))
            });
        var known = MaterialGroups.SelectMany(g => g.Options).Select(o => o.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        MaterialGroups.Add(new MaterialGroup
        {
            Title = "Własne materiały",
            Options = new(printer.Parametry.Materialy.Where(m => !known.Contains(m))
                .Distinct(StringComparer.OrdinalIgnoreCase).Select(m => new SelectionOption { Label = m, IsSelected = true }))
        });
        var available = printer.Parametry.SredniceDysz.Count > 0 ? printer.Parametry.SredniceDysz : [printer.Parametry.SrednicaDyszy];
        foreach (var diameter in FilamentCatalog.Nozzles.Concat(available).Distinct().Order())
        {
            var option = new SelectionOption { Label = $"{diameter:0.##} mm", Diameter = diameter, IsSelected = available.Contains(diameter) };
            option.PropertyChanged += (_, args) =>
            {
                if (!initializing && args.PropertyName == nameof(SelectionOption.IsSelected))
                    OdswiezZamontowanaDysze();
            };
            NozzleOptions.Add(option);
        }
        OdswiezZamontowanaDysze(printer.Parametry.SrednicaDyszy);
        BindingContext = this;
        initializing = false;
    }

    private void OdswiezZamontowanaDysze(decimal? preferowana = null)
    {
        var wybrana = preferowana ?? (mountedNozzle.SelectedIndex >= 0 && mountedNozzle.SelectedIndex < mountedNozzleValues.Count
            ? mountedNozzleValues[mountedNozzle.SelectedIndex]
            : (decimal?)null);
        mountedNozzleValues = NozzleOptions.Where(p => p.IsSelected).Select(p => p.Diameter).Order().ToList();
        mountedNozzle.ItemsSource = mountedNozzleValues.Select(d => $"{d:0.##} mm").ToList();
        if (mountedNozzleValues.Count == 0)
        {
            mountedNozzle.SelectedIndex = -1;
            return;
        }
        var idx = wybrana is { } w ? mountedNozzleValues.IndexOf(w) : -1;
        mountedNozzle.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private void MulticolorToggled(object? sender, ToggledEventArgs e)
    {
        if (initializing) return;
        if (!e.Value) spools.Text = "1";
        else if (spools.Text == "1") spools.Text = "4";
    }

    private void AddMaterialClicked(object? sender, EventArgs e)
    {
        var value = custom.Text?.Trim();
        if (string.IsNullOrEmpty(value)) return;
        var option = MaterialGroups.SelectMany(g => g.Options)
            .FirstOrDefault(o => string.Equals(o.Label, value, StringComparison.OrdinalIgnoreCase));
        if (option is not null) option.IsSelected = true;
        else MaterialGroups.Last().Options.Add(new SelectionOption { Label = value, IsSelected = true });
        custom.Text = "";
    }

    private void ChoiceTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: SelectionOption option })
            option.IsSelected = !option.IsSelected;
    }

    private async void CancelClicked(object? sender, EventArgs e)
    {
        if (!busy) await Navigation.PopAsync();
    }
    private static bool Positive(Entry entry, out decimal value) =>
        decimal.TryParse(entry.Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value > 0;

    private async void SaveClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        error.IsVisible = false;
        var selectedMaterials = MaterialGroups.SelectMany(g => g.Options).Where(p => p.IsSelected).Select(p => p.Label).ToList();
        var selectedNozzles = NozzleOptions.Where(p => p.IsSelected).Select(p => p.Diameter).Order().ToList();
        if (selectedNozzles.Count == 0) { ShowError("Zaznacz co najmniej jedną średnicę dyszy."); return; }
        var count = 1;
        if (string.IsNullOrWhiteSpace(name.Text) || selectedMaterials.Count == 0)
        { ShowError("Podaj nazwę drukarki i co najmniej jeden materiał."); return; }
        if (!Positive(width, out var x) || !Positive(depth, out var y) || !Positive(height, out var z))
        { ShowError("Wymiary muszą być liczbami większymi od zera. Możesz użyć przecinka lub kropki."); return; }
        if (multicolor.IsToggled && (!int.TryParse(spools.Text, out count) || count < 2))
        { ShowError("Dla druku wielokolorowego podaj całkowitą liczbę szpul, minimum 2."); return; }
        var zamontowana = mountedNozzle.SelectedIndex >= 0 && mountedNozzle.SelectedIndex < mountedNozzleValues.Count
            ? mountedNozzleValues[mountedNozzle.SelectedIndex]
            : selectedNozzles[0];
        var updated = original with
        {
            Nazwa = name.Text.Trim(), Model = model.Text?.Trim() ?? "", Parametry = new ParametryDrukarki { Materialy = selectedMaterials,
            Szerokosc = x, Glebokosc = y, Wysokosc = z, SredniceDysz = selectedNozzles, SrednicaDyszy = zamontowana,
            Wielokolor = multicolor.IsToggled, IloscSzpul = count, ZamknietaKomora = enclosed.IsToggled,
            }, Status = (StatusDrukarki)status.SelectedIndex, Notatki = notes.Text?.Trim() ?? ""
        };
        await CommitAsync(() => store.SaveAsync(updated));
    }

    private async void DeleteClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        busy = true;
        var confirmed = await DisplayAlertAsync("Usuń drukarkę", $"Czy usunąć „{original.Nazwa}”?", "Usuń", "Anuluj");
        busy = false;
        if (confirmed) await CommitAsync(() => store.DeleteAsync(original.Id));
    }
    private async Task CommitAsync(Func<Task> operation)
    {
        busy = true;
        Content.IsEnabled = false;
        try { await operation(); await Navigation.PopAsync(); }
        catch (ApiException ex) { ShowError(ex.Message); }
        finally { busy = false; Content.IsEnabled = true; }
    }
    private void ShowError(string message) { error.Text = message; error.IsVisible = true; }
}






