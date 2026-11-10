#nullable enable
using System.ComponentModel.DataAnnotations;

namespace Zepwire.Shared.Models;

public class DeviceSetupOptions
{
    [StringLength(100)]
    public string? DeviceAlias { get; set; }

    [StringLength(100)]
    public string? DeviceGroupName { get; set; }

    [StringLength(100)]
    [RegularExpression(@"^[a-zA-Z0-9_\-\.]*$", ErrorMessage = "DeviceID contains invalid characters.")]
    public string? DeviceID { get; set; }

    [StringLength(100)]
    [RegularExpression(@"^[a-zA-Z0-9_\-]*$", ErrorMessage = "OrganizationID contains invalid characters.")]
    public string? OrganizationID { get; set; }
}
