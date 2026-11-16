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

        private readonly SklepApiService api;

        public App(SklepApiService api)
        {
            this.api = api;
            InitializeComponent();
            UserAppTheme = AppTheme.Dark;
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AccountPage(api));
        }
    }
}
