namespace Loop.Core;

public enum Mode { Loop, Learn }

/// <summary>
/// Minutes used today. Only playing video counts; replays count; paused and making time do not.
/// The server's count for today is combined with this phone's by taking the higher one.
/// Once Loop runs out it stays closed for the rest of the day, even after a restart (the flag is part of the state).
/// </summary>
public class ScreenTimeState
{
    public string Day { get; set; } = "";
    public double LoopSeconds { get; set; }
    public double LearnSeconds { get; set; }
    public string? LoopClosedOn { get; set; }
    /// <summary>Seconds other phones used today (from the server), so two phones share one limit.</summary>
    public double ServerLoopSeconds { get; set; }
    public double ServerLearnSeconds { get; set; }

    public static string DayKey(DateOnly d) => LimitState.Day(d);

    /// <summary>A new day starts from zero. Server numbers for an older day are dropped too.</summary>
    public void RollTo(DateOnly today)
    {
        string key = DayKey(today);
        if (Day == key) return;
        Day = key; LoopSeconds = 0; LearnSeconds = 0; ServerLoopSeconds = 0; ServerLearnSeconds = 0;
        if (LoopClosedOn != key) LoopClosedOn = null;
    }

    public double UsedSeconds(Mode m) => m == Mode.Loop ? Math.Max(LoopSeconds, ServerLoopSeconds) : Math.Max(LearnSeconds, ServerLearnSeconds);

    /// <summary>Take the higher of the phone's and the server's total for today.</summary>
    public void MergeServer(int loopSeconds, int learnSeconds)
    {
        ServerLoopSeconds = Math.Max(ServerLoopSeconds, loopSeconds);
        ServerLearnSeconds = Math.Max(ServerLearnSeconds, learnSeconds);
    }

    public void Add(Mode m, double seconds)
    {
        if (seconds <= 0) return;
        if (m == Mode.Loop) LoopSeconds = Math.Max(LoopSeconds, ServerLoopSeconds) + seconds;
        else LearnSeconds = Math.Max(LearnSeconds, ServerLearnSeconds) + seconds;
    }

    /// <summary>Whole minutes left, rounded up so "1 min left" shows until it truly ends.</summary>
    public int MinutesLeft(Mode m, int? limitMinutes)
    {
        if (limitMinutes == null) return 0;
        double left = limitMinutes.Value * 60 - UsedSeconds(m);
        return left <= 0 ? 0 : (int)Math.Ceiling(left / 60);
    }

    public bool IsOut(Mode m, int? limitMinutes) => limitMinutes == null || UsedSeconds(m) >= limitMinutes.Value * 60;

    public bool LoopClosedToday(DateOnly today) => LoopClosedOn == DayKey(today);

    /// <summary>Call whenever Loop time may have ended. Closing is permanent for the day.</summary>
    public bool CloseLoopIfOut(int? loopLimit, DateOnly today)
    {
        if (LoopClosedToday(today)) return true;
        if (loopLimit != null && IsOut(Mode.Loop, loopLimit)) { LoopClosedOn = DayKey(today); return true; }
        return false;
    }

    /// <summary>Amber at 5 minutes left or fewer.</summary>
    public static bool IsAmber(int minutesLeft) => minutesLeft is > 0 and <= 5;
}
