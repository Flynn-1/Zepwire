using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Services;
using System;
using System.Threading.Tasks;
using System.Linq;

namespace Zepwire.Agent.Services.MacOS;

public class DeviceInfoGeneratorMac : DeviceInfoGeneratorBase, IDeviceInformationService
{
    private readonly ICpuUtilizationSampler _cpuUtilSampler;

    public DeviceInfoGeneratorMac(
        ICpuUtilizationSampler cpuUtilSampler,
        ILogger<DeviceInfoGeneratorMac> logger)
        : base(logger)
    {
        _cpuUtilSampler = cpuUtilSampler;
    }

    public Task<DeviceClientDto> CreateDevice(string deviceId, string orgId)
    {
        var device = GetDeviceBase(deviceId, orgId);
        device.Platform = "MacOS";
        device.CpuUtilization = _cpuUtilSampler.CurrentUtilization;

        try
        {
            var (usedStorage, totalStorage) = GetSystemDriveInfo();
            device.Drives = GetAllDrives();
            device.UsedStorage = usedStorage;
            device.TotalStorage = totalStorage;

            device.Manufacturer = "Apple Inc.";
            device.DeviceModel = RunCommandOutput("/usr/sbin/sysctl", "-n hw.model");
            device.ProcessorName = RunCommandOutput("/usr/sbin/sysctl", "-n machdep.cpu.brand_string");
            
            // Serial Number
            var hwData = RunCommandOutput("/usr/sbin/system_profiler", "SPHardwareDataType");
            var hwLines = hwData.Split('\n');
            var serialLine = hwLines.FirstOrDefault(l => l.Contains("Serial Number"));
            device.SerialNumber = serialLine != null ? serialLine.Split(':').Last().Trim() : "Unknown";

            var firmwareLine = hwLines.FirstOrDefault(l =>
                l.Contains("System Firmware Version", StringComparison.OrdinalIgnoreCase) ||
                l.Contains("Boot ROM Version", StringComparison.OrdinalIgnoreCase));
            var firmwareVersion = firmwareLine != null ? firmwareLine.Split(':', 2).Last().Trim() : "";
            var loaderLine = hwLines.FirstOrDefault(l => l.Contains("OS Loader Version", StringComparison.OrdinalIgnoreCase));
            var loaderVersion = loaderLine != null ? loaderLine.Split(':', 2).Last().Trim() : "";
            device.BiosVersion = !string.IsNullOrWhiteSpace(firmwareVersion)
                ? firmwareVersion
                : loaderVersion;

            var romDateOutput = RunCommandOutput("/usr/sbin/ioreg", "-p IODeviceTree -r -n rom -d 1");
            var releaseDateLine = romDateOutput.Split('\n')
                .FirstOrDefault(l => l.Contains("\"release-date\"", StringComparison.OrdinalIgnoreCase));
            if (releaseDateLine != null)
            {
                var parts = releaseDateLine.Split('<');
                if (parts.Length > 1)
                {
                    var hex = parts[1].Trim().TrimEnd('>', '"', ' ').Replace(" ", "");
                    if (hex.Length >= 2 && hex.Length % 2 == 0)
                    {
                        var bytes = Enumerable.Range(0, hex.Length / 2)
                            .Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16))
                            .Where(b => b >= 32 && b <= 126)
                            .ToArray();
                        device.BiosReleaseDate = System.Text.Encoding.ASCII.GetString(bytes).Trim();
                    }
                }
            }
            if (string.IsNullOrWhiteSpace(device.BiosReleaseDate) &&
                !string.IsNullOrWhiteSpace(device.BiosVersion))
            {
                device.BiosReleaseDate = loaderVersion != "" ? $"OS Loader {loaderVersion}" : "Apple Firmware";
            }
            
            device.Motherboard = device.DeviceModel;
            
            // OS Version & Build
            device.WindowsVersion = RunCommandOutput("/usr/bin/sw_vers", "-productVersion"); // Generic field mapping for macOS Version
            device.WindowsDisplayVersion = RunCommandOutput("/usr/bin/sw_vers", "-buildVersion"); // Generic field mapping for macOS Build

            var memStr = RunCommandOutput("/usr/sbin/sysctl", "-n hw.memsize");
            if (long.TryParse(memStr, out var memBytes))
            {
                device.TotalMemory = Math.Round((double)memBytes / 1024 / 1024 / 1024, 2);
                device.UsedMemory = 0; // Approximated
            }

            // Current User
            var user = RunCommandOutput("/usr/bin/stat", "-f \"%Su\" /dev/console");
            device.CurrentUser = user;

            // Antivirus
            device.AntivirusProduct = "XProtect";

            // Firewall
            var fw = RunCommandOutput("/usr/libexec/ApplicationFirewall/socketfilterfw", "--getglobalstate");
            device.FirewallStatus = fw.Contains("enabled") ? "Active" : "Disabled";

            // Display Adapters
            device.DisplayAdapters = "Built-in Display";

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting macOS full device info.");
        }

        return Task.FromResult(device);
    }

    private string RunCommandOutput(string fileName, string args)
    {
        try
        {
            using var process = new System.Diagnostics.Process();
            process.StartInfo.FileName = fileName;
            process.StartInfo.Arguments = args;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;
            process.Start();

            var output = process.StandardOutput.ReadToEnd()?.Trim() ?? "";
            process.WaitForExit(3000);
            return output;
        }
        catch
        {
            return "";
        }
    }
}
