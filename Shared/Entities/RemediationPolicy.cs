using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class RemediationPolicy
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public DateTimeOffset CreatedOn { get; set; } = DateTimeOffset.Now;

    [MaxLength(200)]
    public string? Name { get; set; }

    [Required]
    [MaxLength(100)]
    public string AlertType { get; set; } = null!;

    [Required]
    public Guid SavedScriptId { get; set; }

    [JsonIgnore]
    public SavedScript? SavedScript { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Optional OS target filter: "Windows", "macOS", "Linux", or null/empty for all platforms.
    /// </summary>
    [MaxLength(50)]
    public string? TargetOs { get; set; }

    [JsonIgnore]
    public Organization? Organization { get; set; }

    [Required]
    public string OrganizationID { get; set; } = null!;
}
