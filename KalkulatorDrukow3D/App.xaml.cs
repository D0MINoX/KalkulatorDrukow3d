using Microsoft.Extensions.DependencyInjection;

using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D
{
    public partial class App : Application
    {
        public static T GetService<T>() where T : notnull
        {
            var services = Current?.Handler?.MauiContext?.Services;
            if (services is null)
                throw new InvalidOperationException("Usługi aplikacji nie są jeszcze dostępne.");
            return services.GetRequiredService<T>();
        }

        private readonly KalkulatorApiClient api;

        public App(KalkulatorApiClient api)
        {
            this.api = api;
            this.api.SessionExpired += OnSessionExpired;
            InitializeComponent();
            UserAppTheme = AppTheme.Dark;
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AccountPage(api));
#if WINDOWS
            window.Width = 1280;
            window.Height = 820;
            window.MinimumWidth = 960;
            window.MinimumHeight = 680;
#endif
            return window;
        }

        private void OnSessionExpired(string message)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                var window = Windows.FirstOrDefault();
                if (window is not null && window.Page is not AccountPage)
                    window.Page = new AccountPage(api, message);
            });
        }
    }
}
