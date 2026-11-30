using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class OrdersPage : ContentPage
{
    private readonly KalkulatorApiClient api = App.GetService<KalkulatorApiClient>();
    private readonly ZamowienieService zamowienia = App.GetService<ZamowienieService>();
    private readonly ApiConfigurationService configuration = App.GetService<ApiConfigurationService>();
    private IReadOnlyList<ZamowienieApiListItemViewModel> allOrders = [];
    private CancellationTokenSource? refreshLoopCancellation;
    private bool busy;

    public OrdersPage()
    {
        InitializeComponent();
        FilterPicker.SelectedIndex = 0;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            ApiAddressLabel.Text = (await configuration.LoadAsync()).AdresApi?.ToString() ?? "Brak adresu API";
            UpdateSessionPanels();
            if (api.IsLoggedIn)
                await RefreshOrdersAsync();
            StartRefreshLoop();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Konfiguracja API", ex.Message, "OK");
        }
    }

    protected override void OnDisappearing()
    {
        refreshLoopCancellation?.Cancel();
        refreshLoopCancellation?.Dispose();
        refreshLoopCancellation = null;
        base.OnDisappearing();
    }

    private async void LogoutClicked(object? sender, EventArgs e)
    {
        if (busy) return;
        SetBusy(true);
        try
        {
            await api.LogoutAsync();
            allOrders = [];
            OrdersList.ItemsSource = null;
            UpdateSessionPanels();
            if (Window is { } window) window.Page = new AccountPage(api);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void RefreshClicked(object? sender, EventArgs e) => await RefreshOrdersAsync();

    private async void OrdersRefreshing(object? sender, EventArgs e)
    {
        await RefreshOrdersAsync();
        OrdersRefreshView.IsRefreshing = false;
    }

    private async Task RefreshOrdersAsync(bool showErrors = true)
    {
        if (busy || !api.IsLoggedIn) return;
        SetBusy(true);
        try
        {
            var orders = await zamowienia.OdswiezZamowieniaAsync();
            allOrders = orders.Select(x => new ZamowienieApiListItemViewModel(x)).ToList();
            ApplyFilter();
            LastRefreshLabel.Text = $"Ostatnie odświeżenie: {DateTime.Now:HH:mm:ss}";
        }
        catch (ApiException ex)
        {
            UpdateSessionPanels();
            if (showErrors)
                await DisplayAlertAsync("Pobieranie zamówień", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void FilterChanged(object? sender, EventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        var visible = FilterPicker.SelectedIndex == 1
            ? allOrders.Where(x => ZamowienieApiListItemViewModel.IsProductionOrder(x.Source.Status)).ToList()
            : allOrders.ToList();

        OrdersList.ItemsSource = visible;
        VisibleOrderCount.Text = visible.Count.ToString();
        VisibleTaskCount.Text = visible.Sum(x => x.Pozycje.Count).ToString();
    }

    private void UpdateSessionPanels()
    {
        LoginPanel.IsVisible = !api.IsLoggedIn;
        SessionPanel.IsVisible = api.IsLoggedIn;
        ListControls.IsVisible = api.IsLoggedIn;
        OrdersStatsGrid.IsVisible = api.IsLoggedIn;
        OrdersRefreshView.IsVisible = api.IsLoggedIn;
        if (api.CurrentUser is not null)
            SessionLabel.Text = $"Zalogowano: {api.CurrentUser.Email}";
    }

    private void SetBusy(bool value)
    {
        busy = value;
        BusyPanel.IsVisible = value;
    }

    private async void SettingsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//ApiSettingsPage");

    private void StartRefreshLoop()
    {
        refreshLoopCancellation?.Cancel();
        refreshLoopCancellation = new CancellationTokenSource();
        _ = RunRefreshLoopAsync(refreshLoopCancellation.Token);
    }

    private async Task RunRefreshLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var interval = (await configuration.LoadAsync()).InterwalOdswiezania;
                await Task.Delay(interval, cancellationToken);
                if (api.IsLoggedIn)
                    await MainThread.InvokeOnMainThreadAsync(() => RefreshOrdersAsync(false));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
