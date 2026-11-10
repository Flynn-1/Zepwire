using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zepwire.Shared.Entities;

public class Organization
{
    public ICollection<Alert> Alerts { get; set; } = [];

    public ICollection<ApiToken> ApiTokens { get; set; } = [];

    public BrandingInfo? BrandingInfo { get; set; }
    public string? BrandingInfoId { get; set; }

    public ICollection<ScriptResult> ScriptResults { get; set; } = [];

    public ICollection<ScriptRun> ScriptRuns { get; set; } = [];
    public ICollection<SavedScript> SavedScripts { get; set; } = [];

    public ICollection<ScriptSchedule> ScriptSchedules { get; set; } = [];

    public ICollection<DeviceGroup> DeviceGroups { get; set; } = [];

    public ICollection<Device> Devices { get; set; } = [];

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public ICollection<InviteLink> InviteLinks { get; set; } = [];

    public bool IsDefaultOrganization { get; set; }

    public bool IsMspAccount { get; set; }

    public string? ParentOrganizationId { get; set; }

    [StringLength(25)]
    public required string OrganizationName { get; set; }

    public ICollection<ZepwireUser> ZepwireUsers { get; set; } = [];
    public ICollection<SharedFile> SharedFiles { get; set; } = [];
    public ICollection<WebhookEndpoint> WebhookEndpoints { get; set; } = [];
    public ICollection<RemediationPolicy> RemediationPolicies { get; set; } = [];
}