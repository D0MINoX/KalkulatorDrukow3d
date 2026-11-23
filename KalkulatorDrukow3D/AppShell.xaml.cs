using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D
{
    public partial class AppShell : Shell
    {
        private readonly KalkulatorApiClient api = App.GetService<KalkulatorApiClient>();

        public AppShell()
        {
            InitializeComponent();
            UserEmailLabel.Text = api.CurrentUser?.Email ?? "";
        }

        private async void LogoutClicked(object? sender, EventArgs e)
        {
            await api.LogoutAsync();
            if (Window is { } window)
                window.Page = new AccountPage(api);
        }
    }
}
