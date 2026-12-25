using System.Security.Cryptography;

namespace Loop.Core;

public enum PinProblem { None, NotFourDigits, SameAsCurrent, Repeated, Run }

public static class PinRules
{
    public const string TooSimpleMessage = "Too easy to guess. Avoid repeats and runs like 1234.";

    /// <summary>Four digits; not the current PIN; not 7777; not a run such as 1234 or 4321.</summary>
    public static PinProblem Check(string? pin, string? current = null)
    {
        if (pin is not { Length: 4 } || !pin.All(char.IsAsciiDigit)) return PinProblem.NotFourDigits;
        if (current != null && pin == current) return PinProblem.SameAsCurrent;
        if (pin.Distinct().Count() == 1) return PinProblem.Repeated;
        int[] d = pin.Select(c => c - '0').ToArray();
        bool up = true, down = true;
        for (int i = 1; i < 4; i++)
        {
            if (d[i] != d[i - 1] + 1) up = false;
            if (d[i] != d[i - 1] - 1) down = false;
        }
        return up || down ? PinProblem.Run : PinProblem.None;
    }
}

/// <summary>Salted hash, stored as "iterations.salt.hash". The PIN itself is never stored, logged or sent.</summary>
public static class PinHasher
{
    private const int Iterations = 100_000;

    public static string Hash(string pin)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string pin, string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return false;
        string[] parts = stored.Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0], out int iterations)) return false;
        try
        {
            byte[] salt = Convert.FromBase64String(parts[1]);
            byte[] expected = Convert.FromBase64String(parts[2]);
            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }
}

/// <summary>
/// Five wrong tries lock the PIN for five minutes. One lock covers the PIN check and Change PIN.
/// The state is a small string so it can be kept across restarts.
/// </summary>
public class PinLock
{
    public const int MaxTries = 5;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(5);

    public int Failures { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }

    public bool IsLocked(DateTime nowUtc) => LockedUntilUtc != null && nowUtc < LockedUntilUtc;
    public TimeSpan Remaining(DateTime nowUtc) => IsLocked(nowUtc) ? LockedUntilUtc!.Value - nowUtc : TimeSpan.Zero;

    /// <summary>Returns true if the PIN was right. While locked, nothing is checked.</summary>
    public bool TryUnlock(string pin, string? storedHash, DateTime nowUtc)
    {
        if (IsLocked(nowUtc)) return false;
        if (LockedUntilUtc != null) { LockedUntilUtc = null; Failures = 0; } // the lock ran out
        if (PinHasher.Verify(pin, storedHash)) { Failures = 0; return true; }
        Failures++;
        if (Failures >= MaxTries) LockedUntilUtc = nowUtc + LockFor;
        return false;
    }

    public void Reset() { Failures = 0; LockedUntilUtc = null; }

    public string Serialize() => $"{Failures}|{LockedUntilUtc?.Ticks ?? 0}";

    public static PinLock Parse(string? s)
    {
        PinLock l = new();
        string[] p = (s ?? "").Split('|');
        if (p.Length == 2 && int.TryParse(p[0], out int f) && long.TryParse(p[1], out long t))
        {
            l.Failures = Math.Clamp(f, 0, MaxTries);
            if (t > 0) l.LockedUntilUtc = new DateTime(t, DateTimeKind.Utc);
        }
        return l;
    }
}
