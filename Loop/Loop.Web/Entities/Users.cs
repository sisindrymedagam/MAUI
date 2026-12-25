using System.ComponentModel.DataAnnotations;

namespace Loop.Web.Entities;

public class User
{
    [Key]
    public int Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    public int FamilyId { get; set; }

    /// <summary>Changes when the password changes; every older session stops working.</summary>
    [Required]
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

    [Required]
    public string Role { get; set; } = Roles.Parent;

    public DateTime CreatedOn { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? UpdatedOn { get; set; }

    public string? UpdatedBy { get; set; }
}
