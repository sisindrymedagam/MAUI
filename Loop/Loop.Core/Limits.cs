namespace Loop.Core;

public static class Age
{
    public const string Little = "3-4";
    public const string Middle = "5-8";
    public const string Older = "9-12";
    public static readonly string[] All = [Little, Middle, Older];

    public static string Label(string group) => group.Replace('-', '–');
}

/// <summary>Loop is Off or 5–30, Learn 10–60, in steps of 5. Null Loop means Off.</summary>
public static class LimitRanges
{
    public const int Step = 5;
    public const int LoopMax = 30, LoopMin = 5, LearnMin = 10, LearnMax = 60;

    public static (int? Loop, int Learn) Starting(string ageGroup) => ageGroup switch
    {
        Age.Little => (null, 15),
        Age.Older => (20, 40),
        _ => (15, 30)
    };

    /// <summary>Plus/minus for the Loop control. Below 5 is Off; plus from Off goes to 5.</summary>
    public static int? StepLoop(int? current, int direction)
    {
        int now = current ?? 0;
        int next = Math.Clamp(now + direction * Step, 0, LoopMax);
        return next < LoopMin ? null : next;
    }

    public static int StepLearn(int current, int direction) => Math.Clamp(current + direction * Step, LearnMin, LearnMax);
}

/// <summary>
/// The limits on this phone. Less time applies on leaving Settings, more time starts tomorrow.
/// Pending values wait for their day.
/// </summary>
public class LimitState
{
    public int? Loop { get; set; }
    public int Learn { get; set; } = 30;
    public int? PendingLoop { get; set; }
    public bool HasPendingLoop { get; set; }
    public int? PendingLearn { get; set; }
    public string? PendingFrom { get; set; }   // yyyy-MM-dd, the day it starts
    public DateTime ChangedAtUtc { get; set; }

    public static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public void Roll(DateOnly today)
    {
        if (PendingFrom == null || string.CompareOrdinal(PendingFrom, Day(today)) > 0) return;
        if (HasPendingLoop) Loop = PendingLoop;
        if (PendingLearn != null) Learn = PendingLearn.Value;
        HasPendingLoop = false; PendingLoop = null; PendingLearn = null; PendingFrom = null;
    }

    public void SetLoop(int? minutes, DateOnly today)
    {
        Roll(today);
        if ((minutes ?? 0) <= (Loop ?? 0)) { Loop = minutes; HasPendingLoop = false; PendingLoop = null; }
        else { HasPendingLoop = true; PendingLoop = minutes; PendingFrom = Day(today.AddDays(1)); }
        Tidy();
    }

    public void SetLearn(int minutes, DateOnly today)
    {
        Roll(today);
        if (minutes <= Learn) { Learn = minutes; PendingLearn = null; }
        else { PendingLearn = minutes; PendingFrom = Day(today.AddDays(1)); }
        Tidy();
    }

    private void Tidy() { if (!HasPendingLoop && PendingLearn == null) PendingFrom = null; }

    /// <summary>What the Settings screen shows: the pending value if there is one, else the current one.</summary>
    public int? ShownLoop => HasPendingLoop ? PendingLoop : Loop;
    public int ShownLearn => PendingLearn ?? Learn;
}
