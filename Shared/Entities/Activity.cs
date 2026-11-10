using System.ComponentModel.DataAnnotations;

namespace Zepwire.Shared.Entities;

public class Activity
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string OrganizationID { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty; // 'assignment', 'return', 'maintenance', 'addition', 'error'
    public string Text { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string? StatusLabel { get; set; }
    public string TimeAgo { get; set; } = string.Empty;

    public string? ActorEmail { get; set; }
    public string? ActorName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
