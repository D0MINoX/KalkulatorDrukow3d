using Microsoft.Extensions.Logging;

using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            builder.Services.AddSingleton<KalkulatorApiClient>();
            builder.Services.AddSingleton<ApiConfigurationService>();
            builder.Services.AddSingleton<DrukarkaService>();
            builder.Services.AddSingleton<KompatybilnoscService>();
            builder.Services.AddSingleton<HarmonogramService>();
            builder.Services.AddSingleton<ZamowienieService>();
            builder.Services.AddSingleton(_ => new ProdukcjaService(FileSystem.AppDataDirectory));

            return builder.Build();
        }
    }
}
