using System.ComponentModel.DataAnnotations;

namespace Zepwire.Shared.Entities;

public class MaintenanceLog
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string OrganizationID { get; set; } = string.Empty;

    public string AssetId { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public string ServiceType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Technician { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
