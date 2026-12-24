using System;

namespace Zepwire.Shared.Models;

public class EnrollmentToken
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganizationID { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? DefaultDeviceGroupId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string TokenPrefix { get; set; } = string.Empty;
    public string? EncryptedToken { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public int? MaxUses { get; set; }
    public int UsedCount { get; set; }
    public bool IsRevoked { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}

public class EnrollmentTokenSummaryDto
{
    public string Id { get; set; } = string.Empty;
    public string OrganizationID { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? DefaultDeviceGroupId { get; set; }
    public string TokenPrefix { get; set; } = string.Empty;
    public DateTimeOffset? ExpiresAt { get; set; }
    public int? MaxUses { get; set; }
    public int UsedCount { get; set; }
    public bool IsRevoked { get; set; }
    public bool CanReveal { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
}
