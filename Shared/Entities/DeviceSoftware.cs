using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class DeviceSoftware
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public DateTimeOffset LastSynced { get; set; } = DateTimeOffset.Now;

    [Required]
    public string DeviceID { get; set; } = null!;

    [JsonIgnore]
    public Device? Device { get; set; }

    [Required]
    [MaxLength(300)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Version { get; set; } = string.Empty;

    [MaxLength(300)]
    public string Publisher { get; set; } = string.Empty;

    [MaxLength(100)]
    public string InstallDate { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string UninstallString { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Architecture { get; set; } = string.Empty;
}
