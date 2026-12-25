using Loop.Core;
using Loop.MAUI.Models;

namespace Loop.MAUI.Services;

/// <summary>
/// The child this phone is for, their limits and today's minutes. One instance for the whole app.
/// Everything is saved to named preferences so it survives a restart, and nothing here needs the network.
/// </summary>
public class Session
{
    public int ChildId { get => int.TryParse(Prefs.Get(Keys.ChildId), out int v) ? v : 0; set => Prefs.Set(Keys.ChildId, value == 0 ? null : value.ToString()); }
    public string ChildName { get => Prefs.Get(Keys.ChildName) ?? ""; set => Prefs.Set(Keys.ChildName, value); }
    public string AgeGroup { get => Prefs.Get(Keys.ChildAge) ?? Age.Middle; set => Prefs.Set(Keys.ChildAge, value); }
    public string? Email { get => Prefs.Get(Keys.UserEmail); set => Prefs.Set(Keys.UserEmail, value); }
    public bool Onboarded { get => Prefs.Get(Keys.Onboarded) == "1"; set => Prefs.Set(Keys.Onboarded, value ? "1" : null); }

    private LimitState? _limits;
    private ScreenTimeState? _time;

    public LimitState Limits
    {
        get
        {
            if (_limits == null)
            {
                _limits = Prefs.GetJson<LimitState>(Keys.Limits);
                if (_limits == null)
                {
                    (int? loop, int learn) = LimitRanges.Starting(AgeGroup);
                    _limits = new LimitState { Loop = loop, Learn = learn };
                }
            }
            _limits.Roll(FamilyClock.Today());
            return _limits;
        }
    }

    public ScreenTimeState Time
    {
        get
        {
            _time ??= Prefs.GetJson<ScreenTimeState>(Keys.ScreenTime) ?? new ScreenTimeState();
            _time.RollTo(FamilyClock.Today());
            return _time;
        }
    }

    public void SaveLimits() { if (_limits != null) Prefs.SetJson(Keys.Limits, _limits); }
    public void SaveTime() { if (_time != null) Prefs.SetJson(Keys.ScreenTime, _time); }

    /// <summary>Forget the cached objects after sign out or a reset, so the next read starts clean.</summary>
    public void Reload() { _limits = null; _time = null; }

    public int? LoopLimit => Limits.Loop;
    public int LearnLimit => Limits.Learn;
    public bool LoopEnabled => Limits.Loop != null;

    public int LoopMinutesLeft => Time.MinutesLeft(Mode.Loop, Limits.Loop);
    public int LearnMinutesLeft => Time.MinutesLeft(Mode.Learn, Limits.Learn);

    public bool LoopClosed => Time.LoopClosedToday(FamilyClock.Today()) || (Limits.Loop != null && Time.IsOut(Mode.Loop, Limits.Loop));

    public void ApplyChild(ChildDto c)
    {
        ChildId = c.Id; ChildName = c.Nickname; AgeGroup = c.AgeGroup;
        DateOnly today = FamilyClock.Today();
        LimitState l = Limits;
        // The server keeps the latest change; the server's current values replace ours, its waiting values wait
        l.Loop = c.LoopMinutes; l.Learn = c.LearnMinutes;
        l.HasPendingLoop = c.PendingLoopMinutes != null; l.PendingLoop = c.PendingLoopMinutes; l.PendingLearn = c.PendingLearnMinutes;
        l.PendingFrom = (l.HasPendingLoop || l.PendingLearn != null) ? LimitState.Day(today.AddDays(1)) : null;
        l.ChangedAtUtc = c.ChangedAt.ToUniversalTime();
        SaveLimits();
        Time.MergeServer(c.UsedLoopSeconds, c.UsedLearnSeconds);
        SaveTime();
    }
}
