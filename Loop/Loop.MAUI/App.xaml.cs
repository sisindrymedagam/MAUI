using Loop.MAUI.Screens;
using Loop.MAUI.Services;
using Loop.MAUI.Ui;
using Loop.Core;

namespace Loop.MAUI;

public partial class App : Application
{
    public App()
    {
        UserAppTheme = AppTheme.Dark;
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        Host host = Ioc.Get<Host>();
        Window window = new(host);
        window.Created += async (_, _) => await StartAsync(host);
        window.Stopped += (_, _) => Leave(host);
        window.Deactivated += (_, _) => Leave(host);
        window.Resumed += (_, _) => _ = Ioc.Get<SyncEngine>().SyncAsync();
        return window;
    }

    private static async Task StartAsync(Host host)
    {
        // A reset or sign-out that was interrupted is finished before any screen shows
        await Ioc.Get<EraseService>().FinishPendingAsync();
        Session session = Ioc.Get<Session>();
        Screen first;
        if (string.IsNullOrEmpty(Prefs.Get(Keys.ServerAddress))) first = new ServerSetupScreen();
        else if (string.IsNullOrEmpty(session.Email) || !session.Onboarded) first = new SignInScreen();
        else first = new HomeScreen();
        await host.ReplaceAsync(first);
    }

    private static void Leave(Host host)
    {
        Ioc.Get<ScreenTimeService>().StopAll();
        _ = host.LockSettingsIfOpenAsync();
    }
}
