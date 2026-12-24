using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace Passkeeper.Platforms.Android
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            // Blocks screenshots, screen recording and the recent-apps thumbnail of the vault.
            Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
        }
    }
}
