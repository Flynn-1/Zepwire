using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class DeviceSecurityPosture
{
    [Key]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    [Required]
    public string DeviceID { get; set; } = null!;

    [JsonIgnore]
    public Device? Device { get; set; }

    public int Score { get; set; }

    public string PostureJson { get; set; } = "{}";

    public string BitLockerKeysJson { get; set; } = "{}";

    public DateTimeOffset LastSynced { get; set; } = DateTimeOffset.Now;
}
