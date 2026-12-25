using System.ComponentModel.DataAnnotations;

namespace Loop.Web.Entities;

public static class AgeGroups
{
    public const string Little = "3-4";
    public const string Middle = "5-8";
    public const string Older = "9-12";
    public static readonly string[] All = [Little, Middle, Older];
}

public enum VideoStatus { Draft = 0, Converting = 1, Ready = 2, Failed = 3 }

/// <summary>Rows that phones sync carry a rising change number.</summary>
public interface IChanged
{
    long ChangeNumber { get; set; }
}

public class Family
{
    public int Id { get; set; }
    [Required] public string Name { get; set; } = "My family";
    /// <summary>IANA name. The day for limits follows this, not the phone's clock.</summary>
    [Required] public string TimeZone { get; set; } = "Asia/Kolkata";
}

public class Device
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int FamilyId { get; set; }
    [Required] public string Name { get; set; } = string.Empty;
    public string? RefreshTokenHash { get; set; }
    public string? PreviousRefreshTokenHash { get; set; }
    public DateTime CreatedOn { get; set; }
    public DateTime LastSeen { get; set; }
    public DateTime? RevokedOn { get; set; }
}

public class Child
{
    public int Id { get; set; }
    public int FamilyId { get; set; }
    [Required] public string Nickname { get; set; } = string.Empty;
    [Required] public string AgeGroup { get; set; } = AgeGroups.Middle;
}

/// <summary>
/// Minutes per day, null Loop = Off. A higher value starts tomorrow (Pending*), a lower one starts today.
/// </summary>
public class ScreenLimit
{
    public int Id { get; set; }
    public int ChildId { get; set; }
    public int? LoopMinutes { get; set; }
    public int LearnMinutes { get; set; }
    public int? PendingLoopMinutes { get; set; }
    public int? PendingLearnMinutes { get; set; }
    public DateOnly? PendingFrom { get; set; }
    public DateTime ChangedAt { get; set; }
}

public class DailyUsage
{
    public int Id { get; set; }
    public int ChildId { get; set; }
    public int DeviceId { get; set; }
    public DateOnly Date { get; set; }
    public int LoopSeconds { get; set; }
    public int LearnSeconds { get; set; }
}

/// <summary>Which children see a Loop video. No rows means every child in the family.</summary>
public class LoopVideoChild
{
    public int Id { get; set; }
    public int ShortId { get; set; }
    public int ChildId { get; set; }
}

public class Chapter : IChanged
{
    public int Id { get; set; }
    /// <summary>Null for starter chapters, which every family sees read-only.</summary>
    public int? FamilyId { get; set; }
    [Required] public string Name { get; set; } = string.Empty;
    public string Info { get; set; } = string.Empty;
    public int Order { get; set; }
    public long ChangeNumber { get; set; }
}

public class Lesson : IChanged
{
    public int Id { get; set; }
    public int ChapterId { get; set; }
    public int? FamilyId { get; set; }
    [Required] public string Name { get; set; } = string.Empty;
    public int Minutes { get; set; }
    public string Materials { get; set; } = string.Empty;
    public bool NeedsGrownUp { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>Starter lesson key, so a content pack update finds it again.</summary>
    public string? PackKey { get; set; }
    public long ChangeNumber { get; set; }
}

public class LessonAge
{
    public int Id { get; set; }
    public int LessonId { get; set; }
    [Required] public string AgeGroup { get; set; } = string.Empty;
}

public class LessonStep
{
    public int Id { get; set; }
    public int LessonId { get; set; }
    public int Order { get; set; }
    public int? ShortId { get; set; }
    [Required] public string Instruction { get; set; } = string.Empty;
    public string? Tip { get; set; }
}

public class LessonProgress
{
    public int Id { get; set; }
    public int ChildId { get; set; }
    public int LessonId { get; set; }
    public int LastStep { get; set; }
    public DateTime? FinishedOn { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class ChangeCounter
{
    public int Id { get; set; }
    [ConcurrencyCheck] public long Value { get; set; }
}

public class UploadSession
{
    public Guid Id { get; set; }
    public int FamilyId { get; set; }
    public int UserId { get; set; }
    [Required] public string FileName { get; set; } = string.Empty;
    public long Size { get; set; }
    public long Received { get; set; }
    /// <summary>"Loop" or "Step"</summary>
    [Required] public string Purpose { get; set; } = "Loop";
    [Required] public string Title { get; set; } = string.Empty;
    /// <summary>Set when a new file replaces an existing video.</summary>
    public int? ReplaceShortId { get; set; }
    public DateTime CreatedOn { get; set; }
}

/// <summary>A family hiding a starter lesson. Their own lessons use Lesson.Enabled instead.</summary>
public class HiddenLesson
{
    public int Id { get; set; }
    public int FamilyId { get; set; }
    public int LessonId { get; set; }
}
