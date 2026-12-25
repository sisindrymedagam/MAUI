using System.ComponentModel.DataAnnotations;

namespace Loop.Web.Entities;

public class Short : IChanged
{
    [Key]
    public int Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Type { get; set; } = string.Empty;

    public long Size { get; set; }

    /// <summary>Random file name inside the private storage folder.</summary>
    public string? FileKey { get; set; }

    [Required]
    public string URL { get; set; } = string.Empty;

    public int FamilyId { get; set; }

    /// <summary>"Loop" for the feed, "Step" for a lesson step.</summary>
    public string Purpose { get; set; } = "Loop";

    public VideoStatus Status { get; set; } = VideoStatus.Ready;

    public int Seconds { get; set; }

    /// <summary>Goes up when the file is replaced, so phones download it again.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Uploaded file waiting to be converted, inside the private storage folder.</summary>
    public string? SourceKey { get; set; }

    public string? FailureReason { get; set; }

    public long ChangeNumber { get; set; }

    public DateTime CreatedOn { get; set; }

    public string? CreatedBy { get; set; }
}