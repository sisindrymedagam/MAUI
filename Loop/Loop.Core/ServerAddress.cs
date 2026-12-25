namespace Loop.Core;

public static class ServerAddress
{
    public const string NotLoopMessage = "No Loop server at that address. Check the spelling.";

    /// <summary>Accepts HTTPS only. Returns the clean base address (no path, no trailing slash) or null.</summary>
    public static string? Normalize(string? input)
    {
        string text = (input ?? "").Trim();
        if (text.Length == 0 || text.Contains(' ')) return null;
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || (!uri.Host.Contains('.') && uri.Host != "localhost")) return null;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }
}
