using Zepwire.Shared.Attributes;
using Zepwire.Shared.Models;
using System.ComponentModel.DataAnnotations;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class Device
{

    [Sortable]
    [Display(Name = "Agent Version")]
    public string? AgentVersion { get; set; }

    public ICollection<Alert>? Alerts { get; set; }

    [StringLength(100)]
    [Sortable]
    [Display(Name = "Alias")]
    public string? Alias { get; set; }

    [Sortable]
    [Display(Name = "CPU Utilization")]
    public double CpuUtilization { get; set; }

    [Sortable]
    [Display(Name = "Current User")]
    public string? CurrentUser { get; set; }

    public DeviceGroup? DeviceGroup { get; set; }
    public string? DeviceGroupID { get; set; }

    [Sortable]
    [Display(Name = "Device Name")]
    public string? DeviceName { get; set; }
    public List<Drive>? Drives { get; set; }

    [Key]
    public string ID { get; set; } = Guid.NewGuid().ToString();

    public bool Is64Bit { get; set; }
    public bool IsOnline { get; set; }

    [Sortable]
    [Display(Name = "Last Online")]
    public DateTimeOffset LastOnline { get; set; }

    [Display(Name = "MAC Addresses")]
    public string[] MacAddresses { get; set; } = Array.Empty<string>();

    [StringLength(5000)]
    public string? Notes { get; set; }

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationID { get; set; } = null!;
    public Architecture OSArchitecture { get; set; }

    [Sortable]
    [Display(Name = "OS Description")]
    public string? OSDescription { get; set; }

    [Sortable]
    [Display(Name = "Device Model")]
    public string? DeviceModel { get; set; }

    [Sortable]
    [Display(Name = "Manufacturer")]
    public string? Manufacturer { get; set; }

    [Sortable]
    [Display(Name = "Serial Number")]
    public string? SerialNumber { get; set; }

    [Sortable]
    [Display(Name = "Platform")]
    public string? Platform { get; set; }

    [Sortable]
    [Display(Name = "Processor Count")]
    public int ProcessorCount { get; set; }

    public string? PublicIP { get; set; }

    [JsonIgnore]
    public List<ScriptResult> ScriptResults { get; set; } = new();

    [JsonIgnore]
    public List<ScriptRun> ScriptRuns { get; set; } = new();

    [JsonIgnore]
    public List<ScriptSchedule> ScriptSchedules { get; set; } = new();

    [JsonIgnore]
    public List<DevicePatch> DevicePatches { get; set; } = new();

    [JsonIgnore]
    public string? ServerVerificationToken { get; set; }

    /// <summary>
    /// SHA-256 hash (hex) of the one-time enrolment secret an admin issued for
    /// this device record, or null once consumed / not required. The plaintext
    /// secret is never stored. New devices must prove possession of the secret
    /// on first connect (F-01); it is cleared after first successful enrolment.
    /// </summary>
    [JsonIgnore]
    public string? EnrollmentSecretHash { get; set; }

    /// <summary>
    /// Legacy token-less devices may re-enrol without proof only until this
    /// instant (F-01 time-boxed grace window). New devices never get one.
    /// </summary>
    [JsonIgnore]
    public DateTimeOffset? EnrollmentGraceUntil { get; set; }

    [StringLength(200)]
    [Sortable]
    [Display(Name = "Tags")]
    public string? Tags { get; set; }

    [Sortable]
    [Display(Name = "Memory Total")]
    public double TotalMemory { get; set; }

    [Sortable]
    [Display(Name = "Storage Total")]
    public double TotalStorage { get; set; }

    [Sortable]
    [Display(Name = "Memory Used")]
    public double UsedMemory { get; set; }

    [Sortable]
    [Display(Name = "Memory Used %")]
    public double UsedMemoryPercent
    {
        get
        {
            if (TotalMemory == 0)
            {
                return 0;
            }
            return UsedMemory / TotalMemory;
        }
    }

    [Sortable]
    [Display(Name = "Storage Used")]
    public double UsedStorage { get; set; }

    [Sortable]
    [Display(Name = "Storage Used %")]
    public double UsedStoragePercent
    {
        get
        {
            if (TotalStorage == 0)
            {
                return 0;
            }
            return UsedStorage / TotalStorage;
        }
    }

    public string? Motherboard { get; set; }
    public string? ProcessorName { get; set; }
    public string? BiosVersion { get; set; }
    public string? BiosReleaseDate { get; set; }
    public string? DisplayAdapters { get; set; }
    public string? FirewallStatus { get; set; }
    public string? NetVersion { get; set; }
    public int ActiveServices { get; set; }
    public string? AntivirusProduct { get; set; }
    public string? WindowsDisplayVersion { get; set; }
    public string? WindowsInstallationType { get; set; }
    public string? DomainName { get; set; }
    public string? WindowsVersion { get; set; }
}