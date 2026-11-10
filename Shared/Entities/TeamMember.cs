using System.ComponentModel.DataAnnotations;

namespace Zepwire.Shared.Entities;

public class TeamMember
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string OrganizationID { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string? Avatar { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
