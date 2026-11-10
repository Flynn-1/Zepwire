#nullable enable
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class BrandingInfo
{
    public static BrandingInfo Default => new();

    public byte[] Icon { get; set; } = [];

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string Id { get; set; } = null!;

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationId { get; set; } = null!;

    [StringLength(25)]
    public string Product { get; set; } = "Zepwire";

    [StringLength(7)]
    public string PrimaryColor { get; set; } = "#2a80b9";

    [StringLength(7)]
    public string SecondaryColor { get; set; } = "#34495e";
}
