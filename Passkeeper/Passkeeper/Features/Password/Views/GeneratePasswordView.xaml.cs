using Passkeeper.Security;

namespace Passkeeper.Features.Password.Views;

public partial class GeneratePasswordView : ContentView
{
    public GeneratePasswordView()
    {
        InitializeComponent();
        LengthSlider.Value = 16;
        GeneratePassword();
        _ = new MauiIcon();
    }

    private void OnOptionChanged(object sender, EventArgs e)
    {
        LengthLabel.Text = $"Password Length: {(int)LengthSlider.Value}";
        GeneratePassword();
    }

    private void OnRegenerateClicked(object sender, EventArgs e)
    {
        GeneratePassword();
    }

    private async void OnCopyClicked(object sender, EventArgs e)
    {
        string password = GeneratedPasswordLabel.Text;
        if (!string.IsNullOrWhiteSpace(password) && !password.StartsWith('⚠'))
        {
            await ClipboardHelper.CopySensitiveAsync(password);
            await ToastHelper.ShowAsync("Password copied (clears in 30s).");
        }
        else
        {
            await SnackbarHelper.ShowAsync("No valid password to copy.", TimeSpan.FromSeconds(3), null);
        }
    }

    private void GeneratePassword()
    {
        string? password = PasswordGenerator.Generate((int)LengthSlider.Value,
            LowercaseSwitch.IsToggled, UppercaseSwitch.IsToggled, NumbersSwitch.IsToggled, SpecialSwitch.IsToggled);

        GeneratedPasswordLabel.Text = password ?? "⚠ Please select at least one character type.";
    }
}
