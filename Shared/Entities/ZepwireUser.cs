using Microsoft.AspNetCore.Identity;
using Zepwire.Shared.Models;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class ZepwireUser : IdentityUser
{
    public ICollection<AlertRecipient> AlertRecipients { get; set; } = new List<AlertRecipient>();

    public List<DeviceGroup> DeviceGroups { get; set; } = new();
    public bool IsAdministrator { get; set; }
    public bool IsServerAdmin { get; set; }
    public bool IsL1Technician { get; set; }

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationID { get; set; } = null!;

    public List<SavedScript> SavedScripts { get; set; } = new();
    public List<ScriptSchedule> ScriptSchedules { get; set; } = new();

    [JsonIgnore]
    public override string? PasswordHash { get => base.PasswordHash; set => base.PasswordHash = value; }

    [JsonIgnore]
    public override string? SecurityStamp { get => base.SecurityStamp; set => base.SecurityStamp = value; }

    [JsonIgnore]
    public override string? ConcurrencyStamp { get => base.ConcurrencyStamp; set => base.ConcurrencyStamp = value; }

    [JsonIgnore]
    public string? TempPassword { get; set; }
    public DateTimeOffset? TempPasswordExpiresAt { get; set; }
    public bool IsRootServerAdmin { get; set; }
    public bool IsServerAdminApproved { get; set; } = true;
    public bool MustChangePasswordOnLogin { get; set; }
    public bool HasAttemptedFirstLogin { get; set; }
    public DateTimeOffset? FirstLoginAttemptedAt { get; set; }

    public ZepwireUserOptions? UserOptions { get; set; }
}
