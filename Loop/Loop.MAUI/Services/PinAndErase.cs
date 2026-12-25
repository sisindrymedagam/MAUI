using Loop.Core;

namespace Loop.MAUI.Services;

/// <summary>The parent PIN: a salted hash in secure storage and one lock shared by the PIN check and Change PIN.</summary>
public class PinService(ISecureStorageService secure)
{
    public bool Unlocked { get; private set; }

    public async Task<bool> HasPinAsync() => !string.IsNullOrEmpty(await secure.GetAsync(Keys.PinHash));

    private PinLock Lock() => PinLock.Parse(Prefs.Get(Keys.PinFailures));
    private void Save(PinLock l) => Prefs.Set(Keys.PinFailures, l.Serialize());

    public TimeSpan LockRemaining() => Lock().Remaining(DateTime.UtcNow);

    public enum Result { Ok, Wrong, Locked }

    public async Task<Result> CheckAsync(string pin)
    {
        PinLock l = Lock();
        if (l.IsLocked(DateTime.UtcNow)) return Result.Locked;
        bool ok = l.TryUnlock(pin, await secure.GetAsync(Keys.PinHash), DateTime.UtcNow);
        Save(l);
        if (ok) Unlocked = true;
        return ok ? Result.Ok : l.IsLocked(DateTime.UtcNow) ? Result.Locked : Result.Wrong;
    }

    /// <summary>Verifies the current PIN without opening Settings (used by Change PIN; shares the same lock).</summary>
    public async Task<Result> VerifyAsync(string pin)
    {
        bool was = Unlocked;
        Result r = await CheckAsync(pin);
        Unlocked = was;
        return r;
    }

    public async Task<bool> SetAsync(string pin)
    {
        if (PinRules.Check(pin) != PinProblem.None) return false;
        bool saved = await secure.SetAsync(Keys.PinHash, PinHasher.Hash(pin));
        if (saved) { Prefs.Remove(Keys.PinFailures); }
        return saved;
    }

    public async Task<PinProblem> CheckNewAsync(string pin)
    {
        // The current PIN is refused as a new PIN; compare by hash, never by stored text
        PinProblem p = PinRules.Check(pin);
        if (p != PinProblem.None) return p;
        return PinHasher.Verify(pin, await secure.GetAsync(Keys.PinHash)) ? PinProblem.SameAsCurrent : PinProblem.None;
    }

    public void Lock_() => Unlocked = false;
}

/// <summary>
/// Sign out and full reset. Both remove named keys; only a full reset clears everything.
/// A reset that is interrupted is finished at the next launch, before any screen shows.
/// </summary>
public class EraseService(ServerClient server, ISecureStorageService secure, Store store, SyncEngine sync, Session session, PinService pin)
{
    public static bool Pending => Prefs.Get(Keys.ResetPending) != null || Prefs.Get(Keys.SignOutPending) != null;

    /// <summary>Tries to send unsent minutes and progress. Returns false if it could not; the parent is warned and may continue.</summary>
    public async Task<bool> SendUnsentAsync()
    {
        try
        {
            bool usage = await sync.SendUsageAsync();
            bool progress = true;
            foreach (ProgressRow p in (await store.ProgressAsync()).Where(p => p.Unsent))
            {
                var r = await server.ProgressAsync(session.ChildId, p.LessonId, p.LastStep, p.Finished);
                if (r.Ok) await store.MarkProgressSentAsync(p.LessonId); else progress = false;
            }
            return usage && progress;
        }
        catch (Exception) { return false; }
    }

    public async Task SignOutAsync()
    {
        Prefs.Set(Keys.SignOutPending, "1");
        await server.LogoutAsync();
        await FinishSignOutAsync();
    }

    public async Task FullResetAsync()
    {
        Prefs.Set(Keys.ResetPending, "1");
        await FinishResetAsync();
    }

    /// <summary>Called once at launch.</summary>
    public async Task FinishPendingAsync()
    {
        if (Prefs.Get(Keys.ResetPending) != null) await FinishResetAsync();
        else if (Prefs.Get(Keys.SignOutPending) != null) await FinishSignOutAsync();
    }

    private async Task FinishSignOutAsync()
    {
        server.ClearTokens();
        foreach (string k in Keys.SecureKeys) secure.Remove(k);
        await store.EraseContentAsync(includeProgress: false);
        Downloads.EraseAll();
        foreach (string k in ErasePlan.SignOutPreferences) Prefs.Remove(k);   // named keys only, never Clear()
        Prefs.Remove(Keys.LoopHistory);
        pin.Lock_();
        session.Reload();
        Prefs.Remove(Keys.SignOutPending);
    }

    private async Task FinishResetAsync()
    {
        server.ClearTokens();
        foreach (string k in Keys.SecureKeys) secure.Remove(k);
        await store.EraseContentAsync(includeProgress: true);
        Downloads.EraseAll();
        Preferences.Default.Clear();   // only a full reset may clear everything
        pin.Lock_();
        session.Reload();
    }
}
