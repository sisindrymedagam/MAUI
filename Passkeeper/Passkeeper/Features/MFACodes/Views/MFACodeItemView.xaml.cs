namespace Passkeeper.Features.MFACodes.Views;

public partial class MFACodeItemView : ContentView
{
    private static int _clipboardGeneration;

    public MFACodeItemView()
    {
        InitializeComponent();
    }

    private async void OnCopyClicked(object sender, EventArgs e)
    {
        if (BindingContext is MFACodeDto mfaCode)
        {
            string code = mfaCode.Code.Replace(" ", "");
            await Clipboard.SetTextAsync(code);
            await ToastHelper.ShowAsync("Code copied (clears in 30s)");

            // Wipe the clipboard after 30s unless something newer has been copied since.
            int generation = ++_clipboardGeneration;
            _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(async _ =>
            {
                if (generation == _clipboardGeneration && await Clipboard.GetTextAsync() == code)
                {
                    await MainThread.InvokeOnMainThreadAsync(() => Clipboard.SetTextAsync(string.Empty));
                }
            });
        }
    }
}
