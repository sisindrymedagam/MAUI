namespace Loop.Core;

public record LessonInfo(int Id, int ChapterId, string Name, string[] Ages, int Minutes, string Materials, bool NeedsGrownUp, int[] StepVideoIds);

public static class LessonRules
{
    /// <summary>Only the child's age group sees a lesson.</summary>
    public static IEnumerable<LessonInfo> ForAge(IEnumerable<LessonInfo> lessons, string ageGroup) =>
        lessons.Where(l => l.Ages.Contains(ageGroup));

    /// <summary>A lesson starts only when every one of its steps is saved on the phone.</summary>
    public static bool CanStart(LessonInfo lesson, Func<int, bool> isSaved) =>
        lesson.StepVideoIds.Length is 2 or 3 && lesson.StepVideoIds.All(isSaved);

    public static string Who(LessonInfo l) => l.NeedsGrownUp ? "With a grown-up" : "Alone";

    /// <summary>Ages 3–4 always have a grown-up nearby, whatever the label says.</summary>
    public static bool ShowGrownUpNote(string ageGroup) => ageGroup == Age.Little;

    /// <summary>Home offers the unfinished lesson first.</summary>
    public static (int LessonId, int LastStep)? Unfinished(IEnumerable<(int LessonId, int LastStep, bool Finished, DateTime Updated)> progress, Func<int, int> stepCount)
    {
        var p = progress.Where(x => !x.Finished && x.LastStep > 0 && x.LastStep < stepCount(x.LessonId))
                        .OrderByDescending(x => x.Updated).FirstOrDefault();
        return p == default ? null : (p.LessonId, p.LastStep);
    }

    public static string StepLabel(int step, int total) => $"Step {step} of {total}";
}

public static class Messages
{
    public const string WrongPassword = "That email or password isn't right. Try again.";
    public const string NotLoopServer = ServerAddress.NotLoopMessage;
    public const string SessionExpired = "Ask a parent to sign in again.";
    public const string UpdateFailed = "Couldn't check for new videos. Your saved ones still work.";
    public const string PinTooSimple = PinRules.TooSimpleMessage;
    public const string ResetOffline = "Can't reach the server, so today's minutes will be lost. Erase anyway?";
    public const string SendUnsentFailed = "Couldn't send today's minutes and progress. You can still continue.";
    public const string Generic = "Something went wrong. Please try again.";
}
