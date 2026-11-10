using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class AlertRecipient
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public string AlertID { get; set; } = null!;
    [JsonIgnore]
    public Alert? Alert { get; set; }

    public string UserID { get; set; } = null!;
    [JsonIgnore]
    public ZepwireUser? User { get; set; }

    public bool IsRead { get; set; }
}
