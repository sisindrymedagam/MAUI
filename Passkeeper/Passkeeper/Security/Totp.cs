using OtpNet;

namespace Passkeeper.Security;

public sealed record TotpParameters(string Secret, string Algorithm = "SHA1", int Digits = 6, int Period = 30);

/// <summary>RFC 6238 time-based one-time passwords on top of Otp.NET, plus otpauth:// URI parsing.</summary>
public static class Totp
{
    public static string NormalizeSecret(string secret) =>
        new string(secret.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '=').ToArray()).ToUpperInvariant();

    public static bool IsValidSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
            return false;
        string normalized = NormalizeSecret(secret);
        if (normalized.Length < 16 || normalized.Any(c => !(c is >= 'A' and <= 'Z' || c is >= '2' and <= '7')))
            return false;
        try
        {
            return Base32Encoding.ToBytes(normalized).Length >= 10;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static string Generate(TotpParameters p, DateTime utcNow)
    {
        byte[] key = Base32Encoding.ToBytes(NormalizeSecret(p.Secret));
        OtpNet.Totp totp = new(key, p.Period, ParseMode(p.Algorithm), p.Digits);
        return totp.ComputeTotp(utcNow);
    }

    public static int SecondsRemaining(int period, DateTime utcNow)
    {
        long unix = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).ToUnixTimeSeconds();
        return period - (int)(unix % period);
    }

    public static OtpHashMode ParseMode(string? algorithm) => algorithm?.ToUpperInvariant() switch
    {
        "SHA256" => OtpHashMode.Sha256,
        "SHA512" => OtpHashMode.Sha512,
        _ => OtpHashMode.Sha1
    };

    /// <summary>Parses otpauth://totp/Issuer:account?secret=...&amp;issuer=...&amp;algorithm=...&amp;digits=...&amp;period=...</summary>
    public static bool TryParseUri(string? uri, out string account, out string issuer, out TotpParameters parameters)
    {
        account = issuer = "";
        parameters = new TotpParameters("");
        if (!Uri.TryCreate(uri?.Trim(), UriKind.Absolute, out Uri? u) || u.Scheme != "otpauth" ||
            !u.Host.Equals("totp", StringComparison.OrdinalIgnoreCase))
            return false;

        Dictionary<string, string> query = u.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(kv => kv.Split('=', 2))
            .Where(kv => kv.Length == 2)
            .GroupBy(kv => kv[0].ToLowerInvariant())
            .ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1].Replace('+', ' ')));

        if (!query.TryGetValue("secret", out string? secret) || !IsValidSecret(secret))
            return false;

        string label = Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/'));
        int colon = label.IndexOf(':');
        string labelIssuer = colon >= 0 ? label[..colon].Trim() : "";
        account = (colon >= 0 ? label[(colon + 1)..] : label).Trim();
        issuer = query.TryGetValue("issuer", out string? i) && i.Length > 0 ? i : labelIssuer;

        int digits = query.TryGetValue("digits", out string? d) && int.TryParse(d, out int dv) && dv is 6 or 7 or 8 ? dv : 6;
        int period = query.TryGetValue("period", out string? pr) && int.TryParse(pr, out int pv) && pv is > 0 and <= 300 ? pv : 30;
        string algorithm = query.TryGetValue("algorithm", out string? a) ? a.ToUpperInvariant() : "SHA1";
        if (algorithm is not ("SHA1" or "SHA256" or "SHA512"))
            algorithm = "SHA1";

        parameters = new TotpParameters(NormalizeSecret(secret), algorithm, digits, period);
        return true;
    }
}
