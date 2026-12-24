using Android.App;
using Android.Content;
using Android.OS;
using Android.Service.Autofill;
using Android.Widget;

namespace Passkeeper.Platforms.Android.Autofill;

[Service(Name = "com.passkeeper.PasskeeperAutofillService", Label = "Passkeeper", Exported = true,
    Permission = "android.permission.BIND_AUTOFILL_SERVICE")]
[IntentFilter(["android.service.autofill.AutofillService"])]
public class PasskeeperAutofillService : AutofillService
{
    public override void OnFillRequest(FillRequest request, CancellationSignal cancellationSignal, FillCallback callback)
    {
        AssistStructureHolder holder = new(request.FillContexts);
        ParsedForm? form = holder.Structure is null ? null : AutofillParser.Parse(holder.Structure);

        // Nothing to fill, or we can't tell which site/app it is: stay out of the way.
        if (form is null || (string.IsNullOrEmpty(form.WebDomain) && string.IsNullOrEmpty(form.PackageName)) ||
            form.PackageName == PackageName)
        {
            callback.OnSuccess(null);
            return;
        }

        // The vault is locked behind the PIN, so every fill goes through the authentication activity.
        Intent auth = new(this, typeof(AutofillAuthActivity));
        auth.PutExtra(AutofillAuthActivity.ExtraDomain, form.WebDomain ?? "");
        auth.PutExtra(AutofillAuthActivity.ExtraPackage, form.PackageName);
        auth.PutExtra(AutofillAuthActivity.ExtraPasswordId, form.PasswordId);
        if (form.UsernameId is not null)
            auth.PutExtra(AutofillAuthActivity.ExtraUsernameId, form.UsernameId);

        PendingIntent? pending = PendingIntent.GetActivity(this, 0, auth,
            PendingIntentFlags.CancelCurrent | PendingIntentFlags.Immutable | PendingIntentFlags.OneShot);
        RemoteViews presentation = new(PackageName, Resource.Layout.autofill_item);
        presentation.SetTextViewText(Resource.Id.autofill_text, "Unlock Passkeeper");

        var ids = form.UsernameId is null
            ? new[] { form.PasswordId }
            : new[] { form.UsernameId, form.PasswordId };

        FillResponse response = new FillResponse.Builder()
            .SetAuthentication(ids, pending?.IntentSender, presentation)
            .Build();
        callback.OnSuccess(response);
    }

    public override void OnSaveRequest(SaveRequest request, SaveCallback callback) => callback.OnSuccess();

    private sealed class AssistStructureHolder
    {
        public global::Android.App.Assist.AssistStructure? Structure { get; }

        public AssistStructureHolder(IList<FillContext>? contexts)
        {
            Structure = contexts is { Count: > 0 } ? contexts[^1].Structure : null;
        }
    }
}
