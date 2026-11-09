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
            if (!loaded) { await store.LoadAsync(); loaded = true; }
            PrinterList.ItemsSource = store.Printers.Select(p => new DrukarkaListItemViewModel(p)).ToList();
            Summary.Text = $"Drukarki: {store.Printers.Count}\nAktywne: {store.Printers.Count(p => p.Status == StatusDrukarki.Aktywna)}";
        }
        catch (Exception)
        {
            await DisplayAlertAsync("Nie udało się odczytać danych", "Plik drukarek jest niedostępny lub uszkodzony. Nie nadpisano zapisanych danych. Spróbuj ponownie uruchomić aplikację.", "OK");
        }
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

    private async void PreviewJsonClicked(object? sender, EventArgs e)
    {
        if (loaded) await Navigation.PushAsync(new JsonPreviewPage(store));
    }
}


