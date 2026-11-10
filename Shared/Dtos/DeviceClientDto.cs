using Zepwire.Shared.Models;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;

namespace Zepwire.Shared.Dtos;

[DataContract]
public class DeviceClientDto
{
    [DataMember]
    public string AgentVersion { get; set; } = string.Empty;

    [DataMember]
    public double CpuUtilization { get; set; }

    [DataMember]
    public string CurrentUser { get; set; } = string.Empty;

    [DataMember]
    public string DeviceName { get; set; } = string.Empty;

    [DataMember]
    public List<Drive> Drives { get; set; } = new();

    [DataMember]
    public string ID { get; set; } = string.Empty;

    [DataMember]
    public bool Is64Bit { get; set; }

    [DataMember]
    public bool IsOnline { get; set; }

    [DataMember]
    public string[] MacAddresses { get; set; } = Array.Empty<string>();

    [DataMember]
    public string OrganizationID { get; set; } = string.Empty;

    [DataMember]
    public Architecture OSArchitecture { get; set; }

    [DataMember]
    public string OSDescription { get; set; } = string.Empty;

    [DataMember]
    public string DeviceModel { get; set; } = string.Empty;

    [DataMember]
    public string Manufacturer { get; set; } = string.Empty;

    [DataMember]
    public string SerialNumber { get; set; } = string.Empty;

    [DataMember]
    public string Platform { get; set; } = string.Empty;

    [DataMember]
    public int ProcessorCount { get; set; }

    [DataMember]
    public string PublicIP { get; set; } = string.Empty;

    [DataMember]
    public double TotalMemory { get; set; }

    [DataMember]
    public double TotalStorage { get; set; }

    [DataMember]
    public double UsedMemory { get; set; }

    [DataMember]
    public double UsedStorage { get; set; }

    [DataMember]
    public string Motherboard { get; set; } = string.Empty;

    [DataMember]
    public string ProcessorName { get; set; } = string.Empty;

    [DataMember]
    public string BiosVersion { get; set; } = string.Empty;

    [DataMember]
    public string BiosReleaseDate { get; set; } = string.Empty;

    [DataMember]
    public string DisplayAdapters { get; set; } = string.Empty;

    [DataMember]
    public string FirewallStatus { get; set; } = string.Empty;

    [DataMember]
    public string NetVersion { get; set; } = string.Empty;

    [DataMember]
    public int ActiveServices { get; set; }

    [DataMember]
    public string AntivirusProduct { get; set; } = string.Empty;

    [DataMember]
    public string WindowsDisplayVersion { get; set; } = string.Empty;

    [DataMember]
    public string WindowsInstallationType { get; set; } = string.Empty;

    [DataMember]
    public string DomainName { get; set; } = string.Empty;

    [DataMember]
    public string WindowsVersion { get; set; } = string.Empty;
}
