using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class DeviceNetworkDiagnostics
{
    [Key]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [Required]
    public string DeviceID { get; set; } = null!;

    [JsonIgnore]
    public Device? Device { get; set; }

    public string DiagnosticsJson { get; set; } = "{}";

    public DateTimeOffset LastSynced { get; set; } = DateTimeOffset.Now;
}
