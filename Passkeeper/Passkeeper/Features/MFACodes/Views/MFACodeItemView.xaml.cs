namespace Passkeeper.Features.MFACodes.Views;

public partial class MFACodeItemView : ContentView
{
    public MFACodeItemView()
    {
        InitializeComponent();
    }

    private async void OnCopyClicked(object sender, EventArgs e)
    {
        if (BindingContext is MFACodeDto mfaCode)
        {
            await ClipboardHelper.CopySensitiveAsync(mfaCode.Code.Replace(" ", ""));
            await ToastHelper.ShowAsync("Code copied (clears in 30s)");
        }
    }
}
