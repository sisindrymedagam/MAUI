using Passkeeper.Security;
using Plugin.Maui.Biometric;

namespace Passkeeper.Features.Onboarding.Pages;

public partial class PinLockPage : ContentPage
{
    public PinLockPage()
    {
        InitializeComponent();
        PinKeyboard.PinSubmitted += OnPinSubmitted;
        PinKeyboard.PinCleared += OnPinCleared;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        bool useBiometrics = Preferences.Get("use_biometrics", false);
        if (useBiometrics)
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
                SetShellPage();
            }
        }
    }

    private async void OnPinSubmitted(object? sender, string pin)
    {
        PinResult result = await PinService.VerifyAsync(pin);
        if (result == PinResult.Success)
        {
            ErrorLabel.IsVisible = false;
            SetShellPage();
            return;
        }

        PinKeyboard.ClearPin();
        if (result == PinResult.LockedOut)
        {
            TimeSpan left = await PinService.RemainingLockoutAsync();
            ErrorLabel.Text = $"Too many attempts. Try again in {FormatWait(left)}.";
        }
        else
        {
            ErrorLabel.Text = "Incorrect PIN. Please try again.";
        }
        ErrorLabel.IsVisible = true;

        try
        {
            HapticFeedback.Default.Perform(HapticFeedbackType.LongPress);
        }
        catch
        {
            // Haptic feedback not available on all devices
        }
    }

    private static string FormatWait(TimeSpan span) =>
        span.TotalMinutes >= 1 ? $"{Math.Ceiling(span.TotalMinutes)} min" : $"{Math.Ceiling(span.TotalSeconds)} s";

    private void OnPinCleared(object? sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
    }

    private static void SetShellPage() => App.ShowMain();
}
