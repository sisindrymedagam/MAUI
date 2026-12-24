using Passkeeper.Security;
using Passkeeper.Services;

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

    /// <summary>Re-checks the PIN (when one is set) before secrets leave or enter the vault.</summary>
    private async Task<bool> ConfirmPinAsync(string message)
    {
        if (!await PinService.HasPinAsync())
            return true;

        string? entered = await DisplayPromptAsync("Confirm PIN", message,
            keyboard: Keyboard.Numeric, maxLength: PinPolicy.PinLength);
        if (!string.IsNullOrEmpty(entered) && await PinService.VerifyAsync(entered) == PinResult.Success)
            return true;

        await DisplayAlert("Error", "PIN verification failed.", "OK");
        return false;
    }

    private BackupService GetBackupService() =>
        Handler?.MauiContext?.Services.GetRequiredService<BackupService>()
        ?? throw new InvalidOperationException("Backup service unavailable.");

    private async void OnExportDataClicked(object sender, EventArgs e)
    {
        try
        {
            if (!await ConfirmPinAsync("Enter your PIN to export a backup:"))
                return;

            string? password = await DisplayPromptAsync("Backup password",
                $"Choose a password to encrypt the backup (min {BackupCrypto.MinPasswordLength} characters). You will need it to restore. It cannot be recovered.",
                maxLength: 128);
            if (string.IsNullOrEmpty(password))
                return;
            if (password.Length < BackupCrypto.MinPasswordLength)
            {
                await DisplayAlert("Too short", $"Use at least {BackupCrypto.MinPasswordLength} characters.", "OK");
                return;
            }
            string? again = await DisplayPromptAsync("Confirm password", "Enter the backup password again:", maxLength: 128);
            if (again != password)
            {
                await DisplayAlert("Error", "Passwords don't match.", "OK");
                return;
            }

            if (await GetBackupService().ExportAsync(password))
                await DisplayAlert("Backup saved", "Keep the file and its password somewhere safe.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to export data: {ex.Message}", "OK");
        }
    }

    private async void OnRestoreBackupClicked(object sender, EventArgs e)
    {
        try
        {
            if (!await ConfirmPinAsync("Enter your PIN to restore a backup:"))
                return;

            FileResult? picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select a Passkeeper backup" });
            if (picked is null)
                return;

            byte[] file;
            await using (Stream stream = await picked.OpenReadAsync())
            {
                if (stream.CanSeek && stream.Length > 50 * 1024 * 1024)
                {
                    await DisplayAlert("Error", "That file is too large to be a Passkeeper backup.", "OK");
                    return;
                }
                using MemoryStream buffer = new();
                await stream.CopyToAsync(buffer);
                file = buffer.ToArray();
            }

            string? password = await DisplayPromptAsync("Backup password", "Enter the password used when the backup was created:", maxLength: 128);
            if (string.IsNullOrEmpty(password))
                return;

            RestoreResult r = await GetBackupService().RestoreAsync(file, password);
            await DisplayAlert("Restore complete",
                $"Passwords added: {r.PasswordsAdded} (skipped {r.PasswordsSkipped} duplicates)\n2FA codes added: {r.CodesAdded} (skipped {r.CodesSkipped} duplicates)", "OK");
        }
        catch (BackupException ex)
        {
            await DisplayAlert("Restore failed", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to restore: {ex.Message}", "OK");
        }
    }

    private async void OnImportCsvClicked(object sender, EventArgs e)
    {
        try
        {
            if (!await ConfirmPinAsync("Enter your PIN to import passwords:"))
                return;

            FileResult? picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select a Chrome or Bitwarden CSV export" });
            if (picked is null)
                return;

            string csv;
            await using (Stream stream = await picked.OpenReadAsync())
            {
                if (stream.CanSeek && stream.Length > 20 * 1024 * 1024)
                {
                    await DisplayAlert("Error", "That file is too large to be a password export.", "OK");
                    return;
                }
                using StreamReader reader = new(stream);
                csv = await reader.ReadToEndAsync();
            }

            RestoreResult r = await GetBackupService().ImportCsvAsync(csv);
            await DisplayAlert("Import complete",
                $"Passwords added: {r.PasswordsAdded} (skipped {r.PasswordsSkipped} duplicates)\n2FA codes added: {r.CodesAdded} (skipped {r.CodesSkipped} duplicates)\n\nThe CSV file is NOT encrypted. Delete it now.", "OK");
        }
        catch (BackupException ex)
        {
            await DisplayAlert("Import failed", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to import: {ex.Message}", "OK");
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