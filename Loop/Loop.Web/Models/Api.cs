namespace Loop.Web.Models;

public record LoginV1(string Email, string Password, string? DeviceName);
public record RefreshV1(string RefreshToken);
public record PasswordV1(string Password);
public record TokensV1(string AccessToken, DateTime AccessExpires, string RefreshToken, int DeviceId, string FamilyName, string TimeZone);

public record ChildCreateV1(string Nickname, string AgeGroup);
public record ChildUpdateV1(string Nickname, string AgeGroup);
/// <summary>LoopMinutes null = Off. Either field may be left out to keep it.</summary>
public record LimitsV1(int? LoopMinutes, int? LearnMinutes, bool LoopOff = false);

public record ProgressV1(int ChildId, int LessonId, int LastStep, bool Finished);
public record UsageV1(int ChildId, string Date, int LoopSeconds, int LearnSeconds);

public record VideoV1(int Id, int Version, int Seconds, long Bytes, string Url);
public record LoopItemV1(int VideoId, int[] ChildIds, string Title, string AddedBy);
public record ChapterV1(int Id, string Name, string Info, int Order);
public record StepV1(int Order, int VideoId, string Say, string? Tip);
public record LessonV1(int Id, int ChapterId, string Name, string[] Ages, int Minutes, string Materials, bool NeedsGrownUp, StepV1[] Steps);
public record DeletedV1(string Type, int Id);

public class SyncV1
{
    public long Next { get; set; }
    public bool More { get; set; }
    public List<VideoV1> Videos { get; set; } = [];
    public List<LoopItemV1> Loop { get; set; } = [];
    public List<ChapterV1> Chapters { get; set; } = [];
    public List<LessonV1> Lessons { get; set; } = [];
    public List<DeletedV1> Deleted { get; set; } = [];
}
