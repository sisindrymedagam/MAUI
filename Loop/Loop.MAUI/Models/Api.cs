namespace Loop.MAUI.Models;

public record TokensDto(string AccessToken, DateTime AccessExpires, string RefreshToken, int DeviceId, string FamilyName, string TimeZone);
public record HealthDto(string App, string Version);

public record ProgressDto(int LessonId, int LastStep, bool Finished);

public class ChildDto
{
    public int Id { get; set; }
    public string Nickname { get; set; } = "";
    public string AgeGroup { get; set; } = "5-8";
    public int? LoopMinutes { get; set; }
    public int LearnMinutes { get; set; }
    public int? PendingLoopMinutes { get; set; }
    public int? PendingLearnMinutes { get; set; }
    public DateTime ChangedAt { get; set; }
    public int UsedLoopSeconds { get; set; }
    public int UsedLearnSeconds { get; set; }
    public List<ProgressDto> Progress { get; set; } = [];
}

public class ChildrenDto
{
    public string Today { get; set; } = "";
    public string TimeZone { get; set; } = "";
    public List<ChildDto> Children { get; set; } = [];
}

public record VideoDto(int Id, int Version, int Seconds, long Bytes, string Url);
public record LoopItemDto(int VideoId, int[] ChildIds, string Title, string AddedBy);
public record ChapterDto(int Id, string Name, string Info, int Order);
public record StepDto(int Order, int VideoId, string Say, string? Tip);
public record LessonDto(int Id, int ChapterId, string Name, string[] Ages, int Minutes, string Materials, bool NeedsGrownUp, StepDto[] Steps);
public record DeletedDto(string Type, int Id);

public class SyncDto
{
    public long Next { get; set; }
    public bool More { get; set; }
    public List<VideoDto> Videos { get; set; } = [];
    public List<LoopItemDto> Loop { get; set; } = [];
    public List<ChapterDto> Chapters { get; set; } = [];
    public List<LessonDto> Lessons { get; set; } = [];
    public List<DeletedDto> Deleted { get; set; } = [];
}
