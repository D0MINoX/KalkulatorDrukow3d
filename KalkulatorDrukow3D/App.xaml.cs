using Microsoft.Extensions.DependencyInjection;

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

        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AppShell());
        }
    }
}
