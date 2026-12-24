namespace Passkeeper.Helpers;

public static class ClipboardHelper
{
    private static int _generation;
    public static readonly TimeSpan ClearAfter = TimeSpan.FromSeconds(30);

    /// <summary>Copies a secret, flags it sensitive on Android 13+ (hides it from the clipboard preview), and wipes it after 30s if unchanged.</summary>
    public static async Task CopySensitiveAsync(string text)
    {
#if ANDROID
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Android.Content.ClipboardManager? manager = Android.App.Application.Context.GetSystemService(Android.Content.Context.ClipboardService) as Android.Content.ClipboardManager;
            Android.Content.ClipData clip = Android.Content.ClipData.NewPlainText("secret", text);
            if (OperatingSystem.IsAndroidVersionAtLeast(33) && clip.Description?.Extras is null)
            {
                clip.Description!.Extras = new Android.OS.PersistableBundle();
                clip.Description.Extras.PutBoolean("android.content.extra.IS_SENSITIVE", true);
            }
            manager?.PrimaryClip = clip;
        });
#else
        await Clipboard.Default.SetTextAsync(text);
#endif
        int generation = ++_generation;
        _ = Task.Run(async () =>
        {
            await Task.Delay(ClearAfter);
            if (generation != _generation)
                return;
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (await Clipboard.Default.GetTextAsync() == text)
                    await Clipboard.Default.SetTextAsync(string.Empty);
            });
        });
        await Task.CompletedTask;
    }
}
