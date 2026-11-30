using KalkulatorDrukow3D.Models;
using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class MainPage : ContentPage
{
    private readonly DrukarkaService store = App.GetService<DrukarkaService>();
    private bool loaded;

    public MainPage() => InitializeComponent();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            loaded = false;
            await store.LoadAsync();
            loaded = true;
            ImportButton.IsVisible = store.JestPlikDoImportu;
            PokazDrukarki();
        }
        catch (ApiException ex)
        {
            PrinterList.ItemsSource = null;
            await DisplayAlertAsync("Nie udało się pobrać drukarek", ex.Message, "OK");
        }
    }

    private void PokazDrukarki()
    {
        PrinterList.ItemsSource = store.Printers.Select(p => new DrukarkaListItemViewModel(p)).ToList();
        TotalCount.Text = store.Printers.Count.ToString();
        ActiveCount.Text = store.Printers.Count(p => p.Status == StatusDrukarki.Aktywna).ToString();
        PrintingCount.Text = store.Printers.Count(p => p.Status == StatusDrukarki.Drukuje).ToString();
    }

    private async void ImportClicked(object? sender, EventArgs e)
    {
        if (!loaded) return;
        ImportButton.IsEnabled = false;
        try
        {
            if (!await DisplayAlertAsync("Import drukarek", "Skopiować lokalne drukarki na aktualnie zalogowane konto?", "Importuj", "Anuluj"))
                return;
            await store.ImportujLokalneAsync();
            PokazDrukarki();
            await DisplayAlertAsync("Import drukarek", "Drukarki są zapisane na koncie.", "OK");
        }
        catch (Exception ex) when (ex is ApiException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            await DisplayAlertAsync("Import drukarek", ex.Message, "OK");
        }
        finally { ImportButton.IsEnabled = true; }
    }

    private async void AddClicked(object? sender, EventArgs e)
    {
        if (loaded) await Navigation.PushAsync(new PrinterEditorPage(store, new Drukarka()));
    }

    private async void EditClicked(object? sender, EventArgs e)
    {
        if (loaded && sender is Button { CommandParameter: Drukarka printer })
            await Navigation.PushAsync(new PrinterEditorPage(store, printer));
    }

    private async void ToggleStatusClicked(object? sender, EventArgs e)
    {
        if (!loaded || sender is not Button { CommandParameter: Drukarka printer } button) return;
        button.IsEnabled = false;
        try
        {
            var nowyStatus = printer.Status == StatusDrukarki.Aktywna
                ? StatusDrukarki.Nieaktywna
                : StatusDrukarki.Aktywna;
            await store.ZmianaStatusuAsync(printer.Id, nowyStatus);
            PokazDrukarki();
        }
        catch (Exception ex) when (ex is ApiException or InvalidOperationException)
        {
            await DisplayAlertAsync("Zmiana statusu", ex.Message, "OK");
        }
        finally { button.IsEnabled = true; }
    }

}


