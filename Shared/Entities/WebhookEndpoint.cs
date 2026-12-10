using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class WebhookEndpoint
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public DateTimeOffset CreatedOn { get; set; } = DateTimeOffset.Now;

    [Required]
    [MaxLength(2000)]
    public string Url { get; set; } = null!;

    [MaxLength(100)]
    public string? Name { get; set; }

    [JsonIgnore]
    [MaxLength(1000)]
    public string? SecretToken { get; set; }

    public bool IsEnabled { get; set; } = true;

    [JsonIgnore]
    public Organization? Organization { get; set; }

    [Required]
    public string OrganizationID { get; set; } = null!;
}
