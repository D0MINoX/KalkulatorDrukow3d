using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D;

public partial class JsonPreviewPage : ContentPage
{
    private readonly DrukarkaService store;

    public JsonPreviewPage(DrukarkaService store)
    {
        InitializeComponent();
        this.store = store;
        filePath.Text = store.FilePath;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        try
        {
            jsonContent.Text = await store.ReadJsonAsync();
        }
        catch (Exception)
        {
            jsonContent.Text = "";
            await DisplayAlertAsync("Nie udało się odczytać pliku", "Plik danych jest niedostępny.", "OK");
        }
    }

    private async void RefreshClicked(object? sender, EventArgs e) => await RefreshAsync();

    private async void CopyClicked(object? sender, EventArgs e)
    {
        await Clipboard.Default.SetTextAsync(jsonContent.Text ?? "[]");
        await DisplayAlertAsync("Skopiowano", "Zawartość JSON znajduje się w schowku.", "OK");
    }

   
}
