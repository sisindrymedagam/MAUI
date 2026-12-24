using Android.App;
using Android.Content;
using Android.OS;
using Android.Service.Autofill;
using Android.Text;
using Android.Views.Autofill;
using Android.Widget;
using Passkeeper.Features.Password.Services;
using Passkeeper.Security;

namespace Passkeeper.Platforms.Android.Autofill;

/// <summary>Asks for the PIN, then returns the matching logins to the autofill framework.</summary>
[Activity(Name = "com.passkeeper.AutofillAuthActivity", Exported = false, Theme = "@android:style/Theme.Translucent.NoTitleBar",
    ExcludeFromRecents = true, NoHistory = true)]
public class AutofillAuthActivity : Activity
{
    public const string ExtraDomain = "domain";
    public const string ExtraPackage = "package";
    public const string ExtraPasswordId = "password_id";
    public const string ExtraUsernameId = "username_id";

    protected override async void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.SetFlags(global::Android.Views.WindowManagerFlags.Secure, global::Android.Views.WindowManagerFlags.Secure);

        try
        {
            if (await PinService.HasPinAsync())
                ShowPinDialog();
            else
                await FinishWithResultAsync();
        }
        catch (Exception)
        {
            Cancel();
        }
    }

    private void ShowPinDialog(string? error = null)
    {
        EditText input = new(this)
        {
            InputType = InputTypes.ClassNumber | InputTypes.NumberVariationPassword,
            Hint = $"{PinPolicy.PinLength}-digit PIN"
        };
        input.SetFilters([new InputFilterLengthFilter(PinPolicy.PinLength)]);

        new AlertDialog.Builder(this)!
            .SetTitle("Unlock Passkeeper")!
            .SetMessage(error)!
            .SetView(input)!
            .SetCancelable(false)!
            .SetPositiveButton("Unlock", async (_, _) => await VerifyAsync(input.Text ?? ""))!
            .SetNegativeButton("Cancel", (_, _) => Cancel())!
            .Show();
    }

    private async Task VerifyAsync(string pin)
    {
        PinResult result = await PinService.VerifyAsync(pin);
        if (result == PinResult.Success)
        {
            await FinishWithResultAsync();
            return;
        }

        string message = result == PinResult.LockedOut ? "Too many attempts. Try again later." : "Incorrect PIN.";
        if (result == PinResult.LockedOut)
        {
            Toast.MakeText(this, message, ToastLength.Long)?.Show();
            Cancel();
        }
        else
        {
            ShowPinDialog(message);
        }
    }

    private async Task FinishWithResultAsync()
    {
        string domain = Intent?.GetStringExtra(ExtraDomain) ?? "";
        string package = Intent?.GetStringExtra(ExtraPackage) ?? "";
        AutofillId? passwordId = Intent?.GetParcelableExtra(ExtraPasswordId, Java.Lang.Class.FromType(typeof(AutofillId))) as AutofillId;
        AutofillId? usernameId = Intent?.GetParcelableExtra(ExtraUsernameId, Java.Lang.Class.FromType(typeof(AutofillId))) as AutofillId;
        if (passwordId is null)
        {
            Cancel();
            return;
        }

        PasswordStorageService? service = IPlatformApplication.Current?.Services.GetService<PasswordStorageService>();
        List<PasswordDto> matches = service is null ? [] :
            [.. (await service.GetListAsync()).Where(p => CredentialMatcher.Matches(p.Url, domain, package)).Take(5)];

        if (matches.Count == 0)
        {
            Toast.MakeText(this, "No saved login for this site", ToastLength.Short)?.Show();
            Cancel();
            return;
        }

        FillResponse.Builder response = new();
        foreach (PasswordDto match in matches)
        {
            global::Android.Widget.RemoteViews presentation = new(PackageName, Resource.Layout.autofill_item);
            presentation.SetTextViewText(Resource.Id.autofill_text, match.Username);

            Dataset.Builder dataset = new(presentation);
            if (usernameId is not null)
                dataset.SetValue(usernameId, AutofillValue.ForText(match.Username));
            dataset.SetValue(passwordId, AutofillValue.ForText(match.Password));
            response.AddDataset(dataset.Build());
        }

        Intent reply = new();
        reply.PutExtra(AutofillManager.ExtraAuthenticationResult, response.Build());
        SetResult(Result.Ok, reply);
        Finish();
    }

    private void Cancel()
    {
        SetResult(Result.Canceled);
        Finish();
    }
}
