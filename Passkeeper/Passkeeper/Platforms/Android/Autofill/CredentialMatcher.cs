namespace Passkeeper.Platforms.Android.Autofill;

public static class CredentialMatcher
{
    /// <summary>
    /// A saved URL matches a web domain only when the hosts are equal or the page is a true subdomain
    /// ("login.example.com" matches "example.com"; "evilexample.com" does not).
    /// Native apps match entries saved as "androidapp://&lt;package&gt;".
    /// </summary>
    public static bool Matches(string savedUrl, string? webDomain, string packageName)
    {
        if (string.IsNullOrWhiteSpace(savedUrl))
            return false;

        string url = savedUrl.Trim();
        if (url.StartsWith("androidapp://", StringComparison.OrdinalIgnoreCase))
            return url["androidapp://".Length..].TrimEnd('/').Equals(packageName, StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(webDomain))
            return false;

        if (!url.Contains("://"))
            url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return false;

        string saved = uri.Host.ToLowerInvariant();
        string page = webDomain.ToLowerInvariant();
        return page == saved || page.EndsWith("." + saved, StringComparison.Ordinal);
    }
}
