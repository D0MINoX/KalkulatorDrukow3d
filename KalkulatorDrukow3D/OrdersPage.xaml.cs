using KalkulatorDrukow3D.Services;
using KalkulatorDrukow3D.ViewModels;

namespace KalkulatorDrukow3D;

public partial class OrdersPage : ContentPage
{
    private readonly SklepApiService api = App.GetService<SklepApiService>();
    private readonly ApiConfigurationService configuration = App.GetService<ApiConfigurationService>();
    private IReadOnlyList<ZamowienieApiListItemViewModel> allOrders = [];
    private CancellationTokenSource? refreshLoopCancellation;
    private bool busy;

    public OrdersPage()
    {
        InitializeComponent();
        FilterPicker.SelectedIndex = 0;
        EmailEntry.Text = Preferences.Default.Get("api-admin-email", "");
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

    private async void LoginClicked(object? sender, EventArgs e) => await LoginAsync();
    private async void LoginCompleted(object? sender, EventArgs e) => await LoginAsync();

    private async Task LoginAsync()
    {
        if (busy) return;
        SetBusy(true);
        try
        {
            var result = await api.LoginAsync(EmailEntry.Text ?? "", PasswordEntry.Text ?? "");
            Preferences.Default.Set("api-admin-email", EmailEntry.Text?.Trim() ?? "");
            PasswordEntry.Text = "";
            SessionLabel.Text = $"Zalogowano: {result.User?.Email}";
            UpdateSessionPanels();
            SetBusy(false);
            await RefreshOrdersAsync();
        }
        catch (Exception ex) when (ex is ApiException or ArgumentException)
        {
            await DisplayAlertAsync("Logowanie", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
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
            var orders = await api.GetOrdersAsync();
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
        OrdersSummaryLabel.Text = $"Zamówienia: {visible.Count} • zadania druku: {visible.Sum(x => x.Pozycje.Count)}";
    }

    private void UpdateSessionPanels()
    {
        LoginPanel.IsVisible = !api.IsLoggedIn;
        SessionPanel.IsVisible = api.IsLoggedIn;
        ListControls.IsVisible = api.IsLoggedIn;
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
