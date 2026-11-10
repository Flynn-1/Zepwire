using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class DevicePatch
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public DateTimeOffset CreatedOn { get; set; } = DateTimeOffset.Now;

    [Required]
    public string DeviceID { get; set; } = null!;

    [JsonIgnore]
    public Device? Device { get; set; }

    [Required]
    [MaxLength(200)]
    public string PatchId { get; set; } = null!; // e.g. KB Number or App ID

    [Required]
    [MaxLength(500)]
    public string Title { get; set; } = null!;

    [MaxLength(100)]
    public string? Severity { get; set; }

    public bool IsInstalled { get; set; }

    [MaxLength(50)]
    public string? CurrentVersion { get; set; }

    [MaxLength(50)]
    public string? AvailableVersion { get; set; }

    [MaxLength(50)]
    public string? Status { get; set; } = "Available";

    [MaxLength(50)]
    public string? PatchType { get; set; } = "OS";

    public DateTimeOffset? UpdatedOn { get; set; }
}
