using Passkeeper.Security;
using Plugin.Maui.Biometric;

namespace Passkeeper.Features.Settings.Pages;

public partial class SecuritySettingsPage : ContentPage
{
    public SecuritySettingsPage()
    {
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        ResetBiometricSwitch(Preferences.Get("use_biometrics", false));

        int autoLockIndex = Preferences.Get("auto_lock_index", 0);
        AutoLockPicker.SelectedIndex = autoLockIndex;
    }

    private bool _suppressBiometricEvent;

    /// <summary>Asks for the current PIN when one exists. Returns true when the caller may proceed.</summary>
    private async Task<bool> ConfirmCurrentPinAsync()
    {
        if (!await PinService.HasPinAsync())
            return true;

        string? entered = await DisplayPromptAsync("Current PIN", "Enter your current PIN to continue:",
            keyboard: Keyboard.Numeric, maxLength: PinPolicy.PinLength);
        if (string.IsNullOrEmpty(entered))
            return false;

        PinResult result = await PinService.VerifyAsync(entered);
        if (result == PinResult.Success)
            return true;

        await DisplayAlert("Error", result == PinResult.LockedOut
            ? "Too many attempts. Please wait before trying again."
            : "Incorrect PIN.", "OK");
        return false;
    }

    private async void OnSetOrChangePinClicked(object sender, EventArgs e)
    {
        if (!await ConfirmCurrentPinAsync())
            return;

        string? pin = await DisplayPromptAsync("Set PIN", $"Enter a new {PinPolicy.PinLength}-digit PIN:",
            keyboard: Keyboard.Numeric, maxLength: PinPolicy.PinLength);
        if (pin is null)
            return;

        if (!PinPolicy.IsValidFormat(pin))
        {
            await DisplayAlert("Error", $"PIN must be exactly {PinPolicy.PinLength} digits.", "OK");
            return;
        }
        if (PinPolicy.IsTooWeak(pin))
        {
            await DisplayAlert("Weak PIN", "Choose a PIN that is not a repeated or sequential pattern.", "OK");
            return;
        }

        string? confirm = await DisplayPromptAsync("Confirm PIN", "Enter the new PIN again:",
            keyboard: Keyboard.Numeric, maxLength: PinPolicy.PinLength);
        if (confirm != pin)
        {
            await DisplayAlert("Error", "PINs don't match.", "OK");
            return;
        }

        await PinService.SetPinAsync(pin);
        await DisplayAlert("Success", "PIN set successfully.", "OK");
    }

    private async void OnRemovePinClicked(object sender, EventArgs e)
    {
        if (!await PinService.HasPinAsync())
            return;
        if (!await ConfirmCurrentPinAsync())
            return;

        bool confirm = await DisplayAlert("Remove PIN", "Are you sure you want to remove the PIN lock?", "Yes", "No");
        if (confirm)
        {
            PinService.RemovePin();
            Preferences.Remove("use_biometrics");
            _suppressBiometricEvent = true;
            BiometricSwitch.IsToggled = false;
            _suppressBiometricEvent = false;
            await DisplayAlert("Success", "PIN removed successfully.", "OK");
        }
    }

    private async void OnBiometricToggled(object sender, ToggledEventArgs e)
    {
        if (_suppressBiometricEvent)
            return;

        if (e.Value && !await PinService.HasPinAsync())
        {
            await DisplayAlert("PIN required", "Set a PIN first; biometrics unlock the app in place of the PIN.", "OK");
            ResetBiometricSwitch(false);
            return;
        }

        if (!e.Value && Preferences.Get("use_biometrics", false))
        {
            if (!await ConfirmCurrentPinAsync())
            {
                ResetBiometricSwitch(true);
                return;
            }
        }

        if (e.Value)
        {
            BiometricType[] enrolledBioMetrics = await BiometricAuthenticationService.Default.GetEnrolledBiometricTypesAsync();
            if (enrolledBioMetrics.Length > 0)
            {
                AuthenticationRequest authenticationRequest = new()
                {
                    AllowPasswordAuth = true, // A chance to fallback to password auth
                    Title = "Authenticate", // On iOS only the title is relevant, everything else is unused. 
                    Subtitle = "Please authenticate using your biometric data",
                    NegativeText = "Use Password", // if AllowPasswordAuth is set to true don't use this it will throw an exception on Android
                    Description = "Biometric authentication is required for access",
                    AuthStrength = AuthenticatorStrength.Strong // Only relevant on Android
                };

                AuthenticationResponse result = await BiometricAuthenticationService.Default.AuthenticateAsync(authenticationRequest, CancellationToken.None);

                if (result.Status == BiometricResponseStatus.Success)
                {
                    Preferences.Set("use_biometrics", true);
                }
                else
                {
                    ResetBiometricSwitch(false);
                    Preferences.Set("use_biometrics", false);
                }
            }
            else
            {
                await DisplayAlert("Unavailable", "Biometric authentication is not available on this device.", "OK");
                ResetBiometricSwitch(false);
            }
        }
        else
        {
            Preferences.Set("use_biometrics", false);
        }
    }

    private async void OnEnableAutofillClicked(object sender, EventArgs e)
    {
        try
        {
            Android.Content.Intent intent = new(Android.Provider.Settings.ActionRequestSetAutofillService);
            intent.SetData(Android.Net.Uri.Parse("package:" + AppInfo.PackageName));
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            Android.App.Application.Context.StartActivity(intent);
        }
        catch (Exception)
        {
            await DisplayAlert("Autofill", "Open Android Settings → Passwords & accounts → Autofill service and choose Passkeeper.", "OK");
        }
    }

    private void ResetBiometricSwitch(bool value)
    {
        _suppressBiometricEvent = true;
        BiometricSwitch.IsToggled = value;
        _suppressBiometricEvent = false;
    }

    private void OnAutoLockChanged(object sender, EventArgs e)
    {
        Preferences.Set("auto_lock_index", AutoLockPicker.SelectedIndex);
    }
}