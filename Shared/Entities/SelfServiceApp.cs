using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zepwire.Shared.Entities;

public class SelfServiceApp
{
    [Key]
    [StringLength(100)]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    [Required]
    [StringLength(1000)]
    public string DownloadUrl { get; set; } = string.Empty;

    [StringLength(100)]
    public string Category { get; set; } = "Utility";

    [StringLength(50)]
    public string Version { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? UninstallArguments { get; set; }

    [StringLength(1000)]
    public string? UninstallPath { get; set; }

    [StringLength(100)]
    public string? TargetGroupId { get; set; }

    [StringLength(50)]
    public string? TargetOS { get; set; } = "All";

    [StringLength(50)]
    public string? TargetArchitecture { get; set; } = "All";

    [StringLength(64)]
    public string? SHA256Hash { get; set; }

    public Organization? Organization { get; set; }

    [StringLength(100)]
    public string? OrganizationID { get; set; }

    [NotMapped]
    [StringLength(1000)]
    public string? IconUrl { get; set; }
}
