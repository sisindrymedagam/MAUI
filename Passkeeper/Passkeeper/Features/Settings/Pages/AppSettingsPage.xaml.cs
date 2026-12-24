using Passkeeper.Security;

namespace Passkeeper.Features.Settings.Pages;

public partial class AppSettingsPage : ContentPage
{
    public AppSettingsPage()
    {
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        int themeIndex = Preferences.Get("theme_index", 0);
        ThemePicker.SelectedIndex = themeIndex;

        string version = AppInfo.VersionString;
        string build = AppInfo.BuildString;
        AppVersionLabel.Text = $"Version: {version} (Build {build})";

#if ANDROID
        BatteryStatusLabel.Text = "Battery optimization is ON (background may be limited)";
#else
        BatteryStatusLabel.Text = "Battery settings not supported on this platform.";
#endif
    }

    private void OnThemeChanged(object sender, EventArgs e)
    {
        Preferences.Set("theme_index", ThemePicker.SelectedIndex);

        // Apply theme
        AppTheme theme = ThemePicker.SelectedIndex switch
        {
            1 => AppTheme.Light,
            2 => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };

        if (Application.Current != null)
        {
            Application.Current.UserAppTheme = theme;
        }
    }

    private async void OnOpenBatterySettingsClicked(object sender, EventArgs e)
    {
#if ANDROID
        //BatteryHelper.PlatformOpenBatteryOptimizationSettings();
        await DisplayAlert("Not Implemented", "Battery settings feature not yet implemented.", "OK");
#else
        await DisplayAlert("Not Supported", "Battery settings are only available on Android.", "OK");
#endif
    }

    private async void OnCheckForUpdatesClicked(object sender, EventArgs e)
    {
#if ANDROID
        string url = $"https://play.google.com/store/apps/details?id={AppInfo.PackageName}";
#elif IOS
        var appStoreId = "1234567890"; // TODO: Replace with your app's ID
        var url = $"https://apps.apple.com/app/id{appStoreId}";
#else
        string url = "https://yourwebsite.com";
#endif
        await Launcher.Default.OpenAsync(url);
    }

    private async void OnExportDataClicked(object sender, EventArgs e)
    {
        try
        {
            // TODO: Implement data export functionality
            await DisplayAlert("Export Data", "Data export feature will be implemented in a future update.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to export data: {ex.Message}", "OK");
        }
    }

    private async void OnClearDataClicked(object sender, EventArgs e)
    {
        bool confirm = await DisplayAlert("Clear All Data",
            "This will permanently delete all your passwords and settings. This action cannot be undone.",
            "Clear All", "Cancel");

        if (!confirm)
            return;

        if (await PinService.HasPinAsync())
        {
            string? entered = await DisplayPromptAsync("Confirm PIN", "Enter your PIN to erase all data:",
                keyboard: Keyboard.Numeric, maxLength: PinPolicy.PinLength);
            if (string.IsNullOrEmpty(entered) || await PinService.VerifyAsync(entered) != PinResult.Success)
            {
                await DisplayAlert("Error", "PIN verification failed. Nothing was deleted.", "OK");
                return;
            }
        }

        try
        {
            VaultDatabase vault = Handler?.MauiContext?.Services.GetRequiredService<VaultDatabase>()
                ?? throw new InvalidOperationException("Vault service unavailable.");
            await vault.DestroyAsync();

            string logs = Path.Combine(FileSystem.AppDataDirectory, "Logs");
            if (Directory.Exists(logs))
                Directory.Delete(logs, recursive: true);

            SecureStorage.RemoveAll();
            Preferences.Clear();

            await DisplayAlert("Success", "All data has been erased. The app will close.", "OK");
            Application.Current?.Quit();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to clear data: {ex.Message}", "OK");
        }
    }
}