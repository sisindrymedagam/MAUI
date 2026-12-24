using Android.App.Assist;
using Android.Text;
using Android.Views;
using Android.Views.Autofill;

namespace Passkeeper.Platforms.Android.Autofill;

/// <summary>What the autofill service found on the screen being filled.</summary>
public sealed record ParsedForm(AutofillId PasswordId, AutofillId? UsernameId, string? WebDomain, string PackageName);

public static class AutofillParser
{
    public static ParsedForm? Parse(AssistStructure structure)
    {
        List<(AutofillId Id, string[] Hints, bool IsPassword)> fields = [];
        string? webDomain = null;

        for (int i = 0; i < structure.WindowNodeCount; i++)
        {
            AssistStructure.ViewNode? root = structure.GetWindowNodeAt(i)?.RootViewNode;
            if (root is not null)
                Walk(root, fields, ref webDomain);
        }

        int passwordIndex = fields.FindIndex(f => f.IsPassword);
        if (passwordIndex < 0)
            return null;

        AutofillId? username = null;
        // Prefer an explicit username/email hint, otherwise the closest text field before the password.
        foreach ((AutofillId id, string[] hints, bool isPassword) in fields)
        {
            if (!isPassword && hints.Any(h => h is "username" or "emailAddress" or "email"))
            {
                username = id;
                break;
            }
        }
        username ??= passwordIndex > 0 ? fields[passwordIndex - 1].Id : null;

        string package = structure.ActivityComponent?.PackageName ?? "";
        return new ParsedForm(fields[passwordIndex].Id, username, webDomain, package);
    }

    private static void Walk(AssistStructure.ViewNode node, List<(AutofillId, string[], bool)> fields, ref string? webDomain)
    {
        if (string.IsNullOrEmpty(webDomain) && !string.IsNullOrEmpty(node.WebDomain))
            webDomain = node.WebDomain;

        if (node.AutofillId is { } id && node.AutofillType == AutofillType.Text)
        {
            string[] hints = node.GetAutofillHints() ?? [];
            InputTypes variation = node.InputType & InputTypes.MaskVariation;
            bool isPassword = hints.Contains("password") ||
                variation is InputTypes.TextVariationPassword or InputTypes.TextVariationVisiblePassword or InputTypes.TextVariationWebPassword;
            fields.Add((id, hints, isPassword));
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            AssistStructure.ViewNode? child = node.GetChildAt(i);
            if (child is not null)
                Walk(child, fields, ref webDomain);
        }
    }
}
