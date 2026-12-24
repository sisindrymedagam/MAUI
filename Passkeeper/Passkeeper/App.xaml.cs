using Passkeeper.Features.Onboarding.Pages;
using Passkeeper.Security;

namespace Passkeeper
{
    public partial class App : Application
    {
        private static readonly int[] AutoLockMinutes = [0, 1, 5, 15, 30, 60];

        private AppShell? _shell;
        private DateTime? _stoppedAtUtc;

        public App()
        {
            int themeIndex = Preferences.Get("theme_index", 0);
            AppTheme theme = themeIndex switch
            {
                1 => AppTheme.Light,
                2 => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };

            if (Current != null)
            {
                Current.UserAppTheme = theme;
            }
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            bool hasPin = Task.Run(PinService.HasPinAsync).GetAwaiter().GetResult();
            bool introDone = Task.Run(() => SecureStorage.GetAsync("intro_done")).GetAwaiter().GetResult() == "1";

            Page first = hasPin ? new PinLockPage()
                : introDone ? GetShell()
                : new SetupPinPage();

            Window window = new(first);
            window.Stopped += (_, _) => _stoppedAtUtc = DateTime.UtcNow;
            window.Resumed += async (_, _) => await LockIfNeededAsync(window);
            return window;
        }

        /// <summary>Shows the main UI after a successful unlock or PIN setup. The shell is reused so navigation state survives a re-lock.</summary>
        public static void ShowMain()
        {
            if (Current is App app && app.Windows.Count > 0)
            {
                app.Windows[0].Page = app.GetShell();
            }
        }

        private AppShell GetShell() => _shell ??= new AppShell();

        private async Task LockIfNeededAsync(Window window)
        {
            DateTime? stoppedAt = _stoppedAtUtc;
            _stoppedAtUtc = null;
            if (stoppedAt is null || window.Page is PinLockPage || !await PinService.HasPinAsync())
                return;

            int index = Math.Clamp(Preferences.Get("auto_lock_index", 0), 0, AutoLockMinutes.Length - 1);
            if (DateTime.UtcNow - stoppedAt.Value >= TimeSpan.FromMinutes(AutoLockMinutes[index]))
            {
                window.Page = new PinLockPage();
            }
        }
    }
}
