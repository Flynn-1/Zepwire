using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zepwire.Shared.Entities;

/// <summary>
/// A first-connect attempt from an agent that presented no valid enrolment
/// secret (F-01). The attempt is recorded — rate-limited per source IP — so a
/// technician can review it and either issue an enrolment secret for the
/// device or ignore it. Pending requests never authenticate a device.
/// </summary>
public class PendingDeviceRequest
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    /// <summary>Device ID the agent claims (its local GUID).</summary>
    [StringLength(100)]
    public string? ClaimedDeviceID { get; set; }

    /// <summary>Organization ID the agent claims.</summary>
    [StringLength(100)]
    public string? ClaimedOrganizationID { get; set; }

    [StringLength(200)]
    public string? DeviceName { get; set; }

    [StringLength(200)]
    public string? Manufacturer { get; set; }

    [StringLength(200)]
    public string? SerialNumber { get; set; }

    [StringLength(200)]
    public string? Platform { get; set; }

    [StringLength(100)]
    public string? SourceIP { get; set; }

    /// <summary>Why enrolment was refused (length-capped, no secrets).</summary>
    [StringLength(500)]
    public string? Reason { get; set; }

    public DateTimeOffset FirstSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public int AttemptCount { get; set; } = 1;

    /// <summary>Pending | Approved | Dismissed</summary>
    [StringLength(20)]
    public string Status { get; set; } = "Pending";
}
