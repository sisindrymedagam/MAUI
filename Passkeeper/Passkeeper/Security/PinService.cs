namespace Passkeeper.Security;

public enum PinResult { Success, Wrong, LockedOut }

/// <summary>Stores the PIN as a salted hash and enforces the lockout schedule across app restarts.</summary>
public static class PinService
{
    private const string HashKey = "pin_hash";
    private const string LegacyKey = "app_pin";
    private const string FailuresKey = "pin_failures";
    private const string LockedUntilKey = "pin_locked_until";

    public static async Task<bool> HasPinAsync() =>
        !string.IsNullOrEmpty(await SecureStorage.GetAsync(HashKey)) ||
        !string.IsNullOrEmpty(await SecureStorage.GetAsync(LegacyKey));

    public static async Task SetPinAsync(string pin)
    {
        await SecureStorage.SetAsync(HashKey, PinPolicy.Hash(pin));
        SecureStorage.Remove(LegacyKey);
        await ResetFailuresAsync();
    }

    public static void RemovePin()
    {
        SecureStorage.Remove(HashKey);
        SecureStorage.Remove(LegacyKey);
        SecureStorage.Remove(FailuresKey);
        SecureStorage.Remove(LockedUntilKey);
    }

    public static async Task<TimeSpan> RemainingLockoutAsync()
    {
        string? raw = await SecureStorage.GetAsync(LockedUntilKey);
        if (long.TryParse(raw, out long ticks))
        {
            TimeSpan left = new DateTime(ticks, DateTimeKind.Utc) - DateTime.UtcNow;
            // A clock moved far backwards must not extend the lock beyond the longest possible lockout.
            if (left > TimeSpan.Zero && left <= PinPolicy.LockoutFor(int.MaxValue))
                return left;
        }
        return TimeSpan.Zero;
    }

    public static async Task<PinResult> VerifyAsync(string pin)
    {
        if (await RemainingLockoutAsync() > TimeSpan.Zero)
            return PinResult.LockedOut;

        string? hash = await SecureStorage.GetAsync(HashKey);
        bool ok;
        if (!string.IsNullOrEmpty(hash))
        {
            ok = PinPolicy.Verify(pin, hash);
        }
        else
        {
            // Legacy plaintext PIN from earlier builds: verify once, then upgrade to a hash.
            string? legacy = await SecureStorage.GetAsync(LegacyKey);
            ok = !string.IsNullOrEmpty(legacy) && legacy == pin;
            if (ok && PinPolicy.IsValidFormat(pin))
                await SetPinAsync(pin);
            else if (ok)
                await SecureStorage.SetAsync(HashKey, PinPolicy.Hash(pin));
        }

        if (ok)
        {
            await ResetFailuresAsync();
            return PinResult.Success;
        }

        int failures = int.TryParse(await SecureStorage.GetAsync(FailuresKey), out int f) ? f + 1 : 1;
        await SecureStorage.SetAsync(FailuresKey, failures.ToString());
        TimeSpan lockout = PinPolicy.LockoutFor(failures);
        if (lockout > TimeSpan.Zero)
            await SecureStorage.SetAsync(LockedUntilKey, (DateTime.UtcNow + lockout).Ticks.ToString());
        return lockout > TimeSpan.Zero ? PinResult.LockedOut : PinResult.Wrong;
    }

    private static Task ResetFailuresAsync()
    {
        SecureStorage.Remove(FailuresKey);
        SecureStorage.Remove(LockedUntilKey);
        return Task.CompletedTask;
    }
}
