using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class MdmConfig
{
    [Key]
    [StringLength(100)]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [StringLength(100)]
    public string? OrganizationID { get; set; }

    [JsonIgnore]
    public string? PushCertP12Base64 { get; set; }

    [JsonIgnore]
    [StringLength(1000)]
    public string? PushCertPassword { get; set; }

    [StringLength(255)]
    public string? PushTopic { get; set; }

    [StringLength(500)]
    public string? PushCertSubject { get; set; }

    public DateTimeOffset? PushCertExpiresAt { get; set; }

    [JsonIgnore]
    public string? IdentityCaP12Base64 { get; set; }

    [JsonIgnore]
    [StringLength(1000)]
    public string? IdentityCaPassword { get; set; }

    public bool AutoPushPppcOnEnroll { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class MdmDevice
{
    [Key]
    [StringLength(100)]
    public string UDID { get; set; } = string.Empty;

    [StringLength(100)]
    public string? OrganizationID { get; set; }

    [StringLength(100)]
    public string? SerialNumber { get; set; }

    [StringLength(200)]
    public string? DeviceName { get; set; }

    [StringLength(200)]
    public string? ModelName { get; set; }

    [StringLength(100)]
    public string? Model { get; set; }

    [StringLength(50)]
    public string? OSVersion { get; set; }

    [StringLength(50)]
    public string? BuildVersion { get; set; }

    [JsonIgnore]
    [StringLength(500)]
    public string? PushMagic { get; set; }

    [JsonIgnore]
    [StringLength(1000)]
    public string? DeviceTokenBase64 { get; set; }

    [JsonIgnore]
    public string? UnlockTokenBase64 { get; set; }

    public bool FileVaultEnabled { get; set; }

    [StringLength(1000)]
    public string? FileVaultRecoveryKey { get; set; }

    public string? InstalledProfilesJson { get; set; }

    public string? AvailableUpdatesJson { get; set; }

    public bool? SipEnabled { get; set; }

    public bool? IsSupervised { get; set; }

    public bool? ActivationLockManageable { get; set; }

    public double? AvailableDeviceCapacityGb { get; set; }

    public double? TotalDeviceCapacityGb { get; set; }

    public string? UsersJson { get; set; }

    public string? InstalledAppsJson { get; set; }

    public string? ManagedAppsJson { get; set; }

    public string? InstalledCertsJson { get; set; }

    [StringLength(1000)]
    public string? ActivationLockBypassCode { get; set; }

    [StringLength(50)]
    public string Status { get; set; } = "Enrolled";

    public DateTimeOffset EnrolledAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset LastCheckIn { get; set; } = DateTimeOffset.UtcNow;
}

public class MdmCommand
{
    [Key]
    [StringLength(100)]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [StringLength(100)]
    public string MdmDeviceUDID { get; set; } = string.Empty;

    [StringLength(100)]
    public string? OrganizationID { get; set; }

    [Required]
    [StringLength(100)]
    public string RequestType { get; set; } = string.Empty;

    [StringLength(200)]
    public string DisplayLabel { get; set; } = string.Empty;

    public string PayloadXml { get; set; } = string.Empty;

    [StringLength(50)]
    public string Status { get; set; } = "Pending";

    [StringLength(1000)]
    public string? ErrorMessage { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? CompletedAt { get; set; }
}

public class MdmPolicyTemplate
{
    [Key]
    [StringLength(100)]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [StringLength(100)]
    public string? OrganizationID { get; set; }

    [Required]
    [StringLength(150)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string PolicyType { get; set; } = "security";

    public string PayloadJson { get; set; } = "{}";

    public bool AutoApplyOnEnroll { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
