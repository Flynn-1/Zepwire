using System.Runtime.Serialization;

namespace Zepwire.Shared.Models;

[DataContract]
public class RemoteControlViewerOptions
{
    [DataMember]
    public bool ShouldRecordSession { get; init; }

    [DataMember]
    public string Platform { get; set; } = "Windows";
}
