using System.Security.Cryptography;

namespace Passkeeper.Security;

/// <summary>Pure PIN rules: format, salted PBKDF2 hashing and brute-force lockout schedule.</summary>
public static class PinPolicy
{
    public const int PinLength = 6;
    public const int FreeAttempts = 5;
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static bool IsValidFormat(string? pin) =>
        pin is { Length: PinLength } && pin.All(char.IsAsciiDigit);

    /// <summary>Rejects trivially guessable PINs such as 000000, 123456 or 121212.</summary>
    public static bool IsTooWeak(string pin)
    {
        if (pin.Distinct().Count() == 1)
            return true;
        bool ascending = true, descending = true;
        for (int i = 1; i < pin.Length; i++)
        {
            ascending &= pin[i] - pin[i - 1] == 1;
            descending &= pin[i - 1] - pin[i] == 1;
        }
        return ascending || descending || pin.Distinct().Count() == 2 && pin[..2] == pin[2..4] && pin[2..4] == pin[4..];
    }

    public static string Hash(string pin)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"v1${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string pin, string? stored)
    {
        if (string.IsNullOrEmpty(stored))
            return false;
        string[] parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out int iterations) || iterations < 1)
            return false;
        try
        {
            byte[] salt = Convert.FromBase64String(parts[2]);
            byte[] expected = Convert.FromBase64String(parts[3]);
            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Lockout after N consecutive failures: 5 free tries, then 30s, 1m, 5m, 15m, 1h (cap).</summary>
    public static TimeSpan LockoutFor(int consecutiveFailures)
    {
        if (consecutiveFailures < FreeAttempts)
            return TimeSpan.Zero;
        return (consecutiveFailures - FreeAttempts) switch
        {
            0 => TimeSpan.FromSeconds(30),
            1 => TimeSpan.FromMinutes(1),
            2 => TimeSpan.FromMinutes(5),
            3 => TimeSpan.FromMinutes(15),
            _ => TimeSpan.FromHours(1)
        };
    }
}
