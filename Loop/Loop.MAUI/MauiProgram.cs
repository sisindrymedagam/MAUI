using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Core;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;
using Microsoft.Extensions.Logging;

namespace Loop.MAUI;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        MauiAppBuilder builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: false)
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        builder.Services.AddSingleton<ISecureStorageService, SecureStorageService>();
        builder.Services.AddSingleton<Store>();
        builder.Services.AddSingleton<Downloads>();
        builder.Services.AddSingleton<ServerClient>();
        builder.Services.AddSingleton<Session>();
        builder.Services.AddSingleton<SyncEngine>();
        builder.Services.AddSingleton<ScreenTimeService>();
        builder.Services.AddSingleton<PinService>();
        builder.Services.AddSingleton<EraseService>();
        builder.Services.AddSingleton<Host>();

        MauiApp app = builder.Build();
        Ioc.Services = app.Services;
        return app;
    }
}
