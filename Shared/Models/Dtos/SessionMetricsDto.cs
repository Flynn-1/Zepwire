using MessagePack;
using System.Runtime.Serialization;

namespace Zepwire.Shared.Models.Dtos;

[DataContract]
public class SessionMetricsDto
{
    [SerializationConstructor]
    public SessionMetricsDto(double mbps, double fps, double roundTripLatency, bool isGpuAccelerated, string captureEngine = "", string videoCodec = "")
    {
        Mbps = mbps;
        Fps = fps;
        RoundTripLatency = roundTripLatency;
        IsGpuAccelerated = isGpuAccelerated;
        CaptureEngine = captureEngine ?? string.Empty;
        VideoCodec = videoCodec ?? string.Empty;
    }

    [DataMember]
    public double Mbps { get; }

    [DataMember]
    public double Fps { get; }

    [DataMember]
    public double RoundTripLatency { get; }

    [DataMember]
    public bool IsGpuAccelerated { get; }

    [DataMember]
    public string CaptureEngine { get; }

    [DataMember]
    public string VideoCodec { get; }
}
