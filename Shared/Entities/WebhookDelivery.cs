using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class WebhookDelivery
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [Required]
    public string OrganizationID { get; set; } = string.Empty;

    [Required]
    public string WebhookEndpointID { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = string.Empty;

    public int Attempts { get; set; }

    public bool IsDelivered { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore]
    public Organization? Organization { get; set; }
}
