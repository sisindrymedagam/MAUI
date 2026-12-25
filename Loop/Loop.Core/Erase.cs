namespace Loop.Core;

/// <summary>
/// Named keys. Sign out removes named keys one by one and never clears everything;
/// only a full reset may clear all.
/// </summary>
public static class Keys
{
    // Preferences (non-secret)
    public const string ServerAddress = "server_address";
    public const string UserEmail = "user_email";
    public const string ChildId = "child_id";
    public const string ChildName = "child_name";
    public const string ChildAge = "child_age";
    public const string Limits = "limits_json";
    public const string ScreenTime = "screen_time_json";
    public const string LastChange = "sync_after";
    public const string LastSyncUtc = "last_sync_utc";
    public const string PinFailures = "pin_lock";
    public const string LoopHistory = "loop_history";
    public const string ResetPending = "reset_pending";
    public const string SignOutPending = "signout_pending";
    public const string Onboarded = "onboarded";
    public const string FamilyTimeZone = "family_tz";
    public const string UnsentUsage = "unsent_usage";
    public const string UnsentProgress = "unsent_progress";
    public const string SyncFailedNote = "sync_failed_note";
    public const string ServerToday = "server_today";

    // Secure storage
    public const string AccessToken = "access_token";
    public const string AccessExpires = "access_expires";
    public const string RefreshToken = "refresh_token";
    public const string PinHash = "pin_hash";
    public const string DeviceId = "device_id";

    public static readonly string[] SecureKeys = [AccessToken, AccessExpires, RefreshToken, PinHash, DeviceId];
}

public enum EraseKind { SignOut, FullReset }

public static class ErasePlan
{
    /// <summary>Preferences removed one by one on sign out. Server address, today's minutes and lesson progress stay.</summary>
    public static readonly string[] SignOutPreferences =
    [
        Keys.UserEmail, Keys.ChildId, Keys.ChildName, Keys.ChildAge, Keys.Limits, Keys.LastChange, Keys.LastSyncUtc,
        Keys.PinFailures, Keys.LoopHistory, Keys.FamilyTimeZone, Keys.Onboarded, Keys.SyncFailedNote
    ];

    public static bool KeepsServerAddress(EraseKind k) => k == EraseKind.SignOut;
    public static bool KeepsTodaysMinutes(EraseKind k) => k == EraseKind.SignOut;
    public static bool ClearsEverything(EraseKind k) => k == EraseKind.FullReset;
    public static bool ErasesSavedContent(EraseKind k) => true;
    public static bool ErasesSignInAndPin(EraseKind k) => true;

    /// <summary>After sign out the parent signs in again (2); after a full reset the phone starts at server setup (1).</summary>
    public static int NextScreen(EraseKind k) => k == EraseKind.SignOut ? 2 : 1;
}
