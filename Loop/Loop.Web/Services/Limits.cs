using Loop.Web.Data;
using Loop.Web.Entities;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Services;

public class Limits(TimeProvider time)
{
    public static bool ValidLoop(int? m) => m == null || (m is >= 5 and <= 30 && m % 5 == 0);
    public static bool ValidLearn(int m) => m is >= 10 and <= 60 && m % 5 == 0;

    public static (int? Loop, int Learn) Defaults(string ageGroup) => ageGroup switch
    {
        AgeGroups.Little => (null, 15),
        AgeGroups.Older => (20, 40),
        _ => (15, 30)
    };

    /// <summary>Today in the family's time zone (not the phone's clock).</summary>
    public DateOnly Today(Family family)
    {
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(family.TimeZone); }
        catch (Exception) { tz = TimeZoneInfo.Utc; }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), tz).DateTime);
    }

    /// <summary>Moves a waiting higher limit into force once its day arrives.</summary>
    public static void Roll(ScreenLimit l, DateOnly today)
    {
        if (l.PendingFrom != null && l.PendingFrom <= today)
        {
            if (l.PendingLoopMinutes != null) l.LoopMinutes = l.PendingLoopMinutes;
            if (l.PendingLearnMinutes != null) l.LearnMinutes = l.PendingLearnMinutes.Value;
            l.PendingLoopMinutes = null;
            l.PendingLearnMinutes = null;
            l.PendingFrom = null;
        }
    }

    /// <summary>A lower limit starts today, a higher one tomorrow.</summary>
    public void Apply(ScreenLimit l, Family family, LimitsV1Change change)
    {
        DateOnly today = Today(family);
        Roll(l, today);
        DateOnly tomorrow = today.AddDays(1);

        if (change.SetLoop)
        {
            int now = l.LoopMinutes ?? 0, wanted = change.Loop ?? 0;
            if (wanted <= now) { l.LoopMinutes = change.Loop; l.PendingLoopMinutes = null; }
            else { l.PendingLoopMinutes = change.Loop; l.PendingFrom = tomorrow; }
        }
        if (change.Learn != null)
        {
            if (change.Learn <= l.LearnMinutes) { l.LearnMinutes = change.Learn.Value; l.PendingLearnMinutes = null; }
            else { l.PendingLearnMinutes = change.Learn; l.PendingFrom = tomorrow; }
        }
        if (l.PendingLoopMinutes == null && l.PendingLearnMinutes == null) l.PendingFrom = null;
        l.ChangedAt = time.GetUtcNow().UtcDateTime;
    }

    public record LimitsV1Change(bool SetLoop, int? Loop, int? Learn);

    public async Task<ScreenLimit> ForChildAsync(ApplicationDbContext db, Child child, Family family)
    {
        ScreenLimit? l = await db.ScreenLimits.FirstOrDefaultAsync(x => x.ChildId == child.Id);
        if (l == null)
        {
            (int? loop, int learn) = Defaults(child.AgeGroup);
            l = new ScreenLimit { ChildId = child.Id, LoopMinutes = loop, LearnMinutes = learn, ChangedAt = time.GetUtcNow().UtcDateTime };
            db.ScreenLimits.Add(l);
        }
        Roll(l, Today(family));
        return l;
    }
}
