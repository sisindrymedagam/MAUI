using Loop.MAUI.Pages;
using Loop.MAUI.Services;

namespace Loop.MAUI;

public partial class App : Application
{
    private readonly IServiceProvider serviceProvider;

    public App(IServiceProvider _serviceProvider)
    {
        serviceProvider = _serviceProvider;
        if (Current != null)
        {
            Current.UserAppTheme = AppTheme.Dark;
        }
        InitializeComponent();
    }

    protected override async void OnStart()
    {
        base.OnStart();
        
        // Initialize any startup services here if needed
        await Task.CompletedTask;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // Run off the UI thread so blocking on the result can never deadlock
        AuthService? authService = serviceProvider.GetService<AuthService>();
        bool loggedIn = authService != null && Task.Run(authService.IsLoggedInAsync).GetAwaiter().GetResult();

        Page root = loggedIn ? new MainPage(serviceProvider) : new LoginPage(serviceProvider);
        Window window = new(new NavigationPage(root));
        window.Destroying += (s, e) => App.StopVideoIfPlaying();
        window.Deactivated += (s, e) => App.StopVideoIfPlaying();
        return window;
    }

    private static void StopVideoIfPlaying()
    {
        if (Current?.Windows.FirstOrDefault()?.Page is NavigationPage navigationPage)
        {
            MainPage? shortsPage = navigationPage.CurrentPage as MainPage;
            shortsPage?.StopVideo();
        }
    }
}