using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services.Linux;

public class DeviceInfoGeneratorLinux : DeviceInfoGeneratorBase, IDeviceInformationService
{
    private readonly IProcessInvoker _processInvoker;
    private readonly ICpuUtilizationSampler _cpuUtilSampler;

    public DeviceInfoGeneratorLinux(
        IProcessInvoker processInvoker, 
        ICpuUtilizationSampler cpuUtilSampler,
        ILogger<DeviceInfoGeneratorLinux> logger)
        : base(logger)
    {
        _processInvoker = processInvoker;
        _cpuUtilSampler = cpuUtilSampler;
    }

    public Task<DeviceClientDto> CreateDevice(string deviceId, string orgId)
    {
        var device = GetDeviceBase(deviceId, orgId);

        try
        {

            var (usedStorage, totalStorage) = GetSystemDriveInfo();
            var (usedMemory, totalMemory) = GetMemoryInGB();

            device.CurrentUser = GetCurrentUser();
            device.Drives = GetAllDrives();
            device.UsedStorage = usedStorage;
            device.TotalStorage = totalStorage;
            device.UsedMemory = usedMemory;
            device.TotalMemory = totalMemory;
            device.CpuUtilization = _cpuUtilSampler.CurrentUtilization;

            try
            {
                var vendor = System.IO.File.Exists("/sys/class/dmi/id/sys_vendor") ? System.IO.File.ReadAllText("/sys/class/dmi/id/sys_vendor").Trim() : "";
                var model = System.IO.File.Exists("/sys/class/dmi/id/product_name") ? System.IO.File.ReadAllText("/sys/class/dmi/id/product_name").Trim() : "";
                device.Manufacturer = vendor;
                device.DeviceModel = model;
                
                string[] serialPaths = {
                    "/sys/class/dmi/id/product_serial",
                    "/sys/class/dmi/id/board_serial",
                    "/sys/class/dmi/id/chassis_serial"
                };
                foreach (var path in serialPaths)
                {
                    if (System.IO.File.Exists(path))
                    {
                        var s = System.IO.File.ReadAllText(path).Trim();
                        if (!string.IsNullOrWhiteSpace(s) && 
                            !s.Equals("None", StringComparison.OrdinalIgnoreCase) && 
                            !s.Equals("Default string", StringComparison.OrdinalIgnoreCase) &&
                            !s.Equals("To Be Filled By O.E.M.", StringComparison.OrdinalIgnoreCase))
                        {
                            device.SerialNumber = s;
                            break;
                        }
                    }
                }
                if (string.IsNullOrEmpty(device.SerialNumber))
                {
                    try
                    {
                        var dmiOut = _processInvoker.InvokeProcessOutput("dmidecode", "-s system-serial-number");
                        if (!string.IsNullOrWhiteSpace(dmiOut) && !dmiOut.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
                        {
                            device.SerialNumber = dmiOut.Trim();
                        }
                    }
                    catch {}
                }

                var boardVendor = System.IO.File.Exists("/sys/class/dmi/id/board_vendor") ? System.IO.File.ReadAllText("/sys/class/dmi/id/board_vendor").Trim() : "";
                var boardName = System.IO.File.Exists("/sys/class/dmi/id/board_name") ? System.IO.File.ReadAllText("/sys/class/dmi/id/board_name").Trim() : "";
                device.Motherboard = string.IsNullOrWhiteSpace(boardVendor) ? boardName : $"{boardVendor} {boardName}";

                device.BiosVersion = System.IO.File.Exists("/sys/class/dmi/id/bios_version") ? System.IO.File.ReadAllText("/sys/class/dmi/id/bios_version").Trim() : "";
                device.BiosReleaseDate = System.IO.File.Exists("/sys/class/dmi/id/bios_date") ? System.IO.File.ReadAllText("/sys/class/dmi/id/bios_date").Trim() : "";
                if (string.IsNullOrWhiteSpace(device.BiosVersion))
                {
                    try
                    {
                        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "dmidecode",
                            Arguments = "-s bios-version",
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        });
                        if (p != null)
                        {
                            var outStr = p.StandardOutput.ReadToEnd().Trim();
                            p.WaitForExit(3000);
                            if (p.ExitCode == 0 && !string.IsNullOrWhiteSpace(outStr))
                            {
                                device.BiosVersion = outStr.Split('\n').FirstOrDefault()?.Trim() ?? "";
                            }
                        }
                    }
                    catch { }
                }
                if (string.IsNullOrWhiteSpace(device.BiosReleaseDate))
                {
                    try
                    {
                        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "dmidecode",
                            Arguments = "-s bios-release-date",
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        });
                        if (p != null)
                        {
                            var outStr = p.StandardOutput.ReadToEnd().Trim();
                            p.WaitForExit(3000);
                            if (p.ExitCode == 0 && !string.IsNullOrWhiteSpace(outStr))
                            {
                                device.BiosReleaseDate = outStr.Split('\n').FirstOrDefault()?.Trim() ?? "";
                            }
                        }
                    }
                    catch { }
                }

                if (System.IO.File.Exists("/proc/cpuinfo"))
                {
                    var cpuLines = System.IO.File.ReadAllLines("/proc/cpuinfo");
                    var modelNameLine = cpuLines.FirstOrDefault(l => l.Contains("model name", StringComparison.OrdinalIgnoreCase));
                    if (modelNameLine != null)
                    {
                        var parts = modelNameLine.Split(':');
                        if (parts.Length > 1)
                        {
                            device.ProcessorName = parts[1].Trim();
                        }
                    }
                }

                try
                {
                    var lspciOut = _processInvoker.InvokeProcessOutput("lspci", "");
                    if (!string.IsNullOrEmpty(lspciOut))
                    {
                        var vgaLines = lspciOut.Split('\n')
                            .Where(l => l.Contains("VGA compatible controller", StringComparison.OrdinalIgnoreCase) || l.Contains("3D controller", StringComparison.OrdinalIgnoreCase))
                            .Select(l => {
                                var parts = l.Split(':');
                                return parts.Length > 2 ? parts[2].Trim() : l.Trim();
                            })
                            .ToList();
                        if (vgaLines.Count > 0)
                        {
                            device.DisplayAdapters = string.Join(", ", vgaLines);
                        }
                    }
                }
                catch {}
                if (string.IsNullOrEmpty(device.DisplayAdapters))
                {
                    device.DisplayAdapters = "Standard Linux Display Adapter";
                }

                device.FirewallStatus = "Disabled";
                try
                {
                    var ufwOut = _processInvoker.InvokeProcessOutput("ufw", "status");
                    if (ufwOut != null && ufwOut.Contains("active", StringComparison.OrdinalIgnoreCase))
                    {
                        device.FirewallStatus = "Active";
                    }
                    else
                    {
                        var fwCmdOut = _processInvoker.InvokeProcessOutput("firewall-cmd", "--state");
                        if (fwCmdOut != null && fwCmdOut.Contains("running", StringComparison.OrdinalIgnoreCase))
                        {
                            device.FirewallStatus = "Active";
                        }
                    }
                }
                catch {}

                try
                {
                    var systemctlOut = _processInvoker.InvokeProcessOutput("systemctl", "list-units --state=running --no-legend --plain");
                    if (!string.IsNullOrEmpty(systemctlOut))
                    {
                        device.ActiveServices = systemctlOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
                    }
                }
                catch {}

                device.AntivirusProduct = "N/A";
                try
                {
                    var clamStatus = _processInvoker.InvokeProcessOutput("systemctl", "is-active clamav-daemon");
                    if (clamStatus != null && clamStatus.Contains("active", StringComparison.OrdinalIgnoreCase))
                    {
                        device.AntivirusProduct = "ClamAV";
                    }
                }
                catch {}

                try
                {
                    device.DomainName = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().DomainName;
                }
                catch {}
                if (string.IsNullOrEmpty(device.DomainName) && System.IO.File.Exists("/etc/resolv.conf"))
                {
                    var resolvLines = System.IO.File.ReadAllLines("/etc/resolv.conf");
                    var domainLine = resolvLines.FirstOrDefault(l => l.StartsWith("domain ", StringComparison.OrdinalIgnoreCase) || l.StartsWith("search ", StringComparison.OrdinalIgnoreCase));
                    if (domainLine != null)
                    {
                        device.DomainName = domainLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() ?? "";
                    }
                }

                device.NetVersion = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;

                // Populate Linux Kernel Version
                try
                {
                    var unameOut = _processInvoker.InvokeProcessOutput("uname", "-r")?.Trim();
                    if (!string.IsNullOrEmpty(unameOut))
                    {
                        device.WindowsVersion = unameOut;
                    }
                }
                catch {}

                // Populate Linux Desktop Environment
                try
                {
                    var de = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? Environment.GetEnvironmentVariable("DESKTOP_SESSION");
                    if (!string.IsNullOrEmpty(de))
                    {
                        device.WindowsDisplayVersion = de;
                    }
                }
                catch {}

                // Populate Linux Package Manager
                try
                {
                    if (System.IO.File.Exists("/usr/bin/apt") || System.IO.File.Exists("/usr/bin/apt-get"))
                    {
                        device.WindowsInstallationType = "apt (dpkg)";
                    }
                    else if (System.IO.File.Exists("/usr/bin/pacman"))
                    {
                        device.WindowsInstallationType = "pacman";
                    }
                    else if (System.IO.File.Exists("/usr/bin/dnf") || System.IO.File.Exists("/usr/bin/yum"))
                    {
                        device.WindowsInstallationType = "dnf (rpm)";
                    }
                    else if (System.IO.File.Exists("/usr/bin/zypper"))
                    {
                        device.WindowsInstallationType = "zypper";
                    }
                }
                catch {}
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting BIOS/System details on Linux.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting device info.");
        }

        return Task.FromResult(device);
    }

    private string GetCurrentUser()
    {
        try
        {
            // 1. Try loginctl to find active GUI user
            var loginctlOut = _processInvoker.InvokeProcessOutput("loginctl", "list-sessions --no-legend");
            if (!string.IsNullOrWhiteSpace(loginctlOut))
            {
                var lines = loginctlOut.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3)
                    {
                        var user = parts[2].Trim();
                        if (!IsDisplayManagerOrSystemUser(user))
                        {
                            return user;
                        }
                    }
                }
            }

            // 2. Try who output
            var whoOut = _processInvoker.InvokeProcessOutput("who", "");
            if (!string.IsNullOrWhiteSpace(whoOut))
            {
                var lines = whoOut.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var user = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
                    if (!string.IsNullOrEmpty(user) && !IsDisplayManagerOrSystemUser(user))
                    {
                        return user;
                    }
                }
            }

            // 3. Fallback to LOGNAME/USER env
            var envUser = Environment.GetEnvironmentVariable("LOGNAME") ?? Environment.GetEnvironmentVariable("USER");
            if (!string.IsNullOrEmpty(envUser) && !IsDisplayManagerOrSystemUser(envUser)) return envUser;
        }
        catch {}

        var users = _processInvoker.InvokeProcessOutput("users", "");
        var fallbackUser = users?.Split()?.FirstOrDefault(u => !IsDisplayManagerOrSystemUser(u.Trim()))?.Trim();
        return !string.IsNullOrEmpty(fallbackUser) ? fallbackUser : (users?.Split()?.FirstOrDefault()?.Trim() ?? string.Empty);
    }

    private static bool IsDisplayManagerOrSystemUser(string user)
    {
        if (string.IsNullOrWhiteSpace(user)) return true;
        var lower = user.ToLowerInvariant();
        return lower is "lightdm" or "gdm" or "gdm3" or "sddm" or "nodm" or "root" or "nobody" or "daemon";
    }

    public (double usedGB, double totalGB) GetMemoryInGB()
    {
        try
        {
            var results = _processInvoker.InvokeProcessOutput("cat", "/proc/meminfo");
            var resultsArr = results.Split("\n".ToCharArray());
            var freeKB = resultsArr
                        .FirstOrDefault(x => x.Trim().StartsWith("MemAvailable"))
                        ?.Trim()
                        ?.Split(" ".ToCharArray(), 2)
                        ?.Last() // 9168236 kB
                        ?.Trim()
                        ?.Split(' ')
                        ?.First() // 9168236
                        ?? "0";

            var totalKB = resultsArr
                        .FirstOrDefault(x => x.Trim().StartsWith("MemTotal"))
                        ?.Trim()
                        ?.Split(" ".ToCharArray(), 2)
                        ?.Last() // 16637468 kB
                        ?.Trim()
                        ?.Split(' ')
                        ?.First() // 16637468
                        ?? "0"; 

            var freeGB = Math.Round(double.Parse(freeKB) / 1024 / 1024, 2);
            var totalGB = Math.Round(double.Parse(totalKB) / 1024 / 1024, 2);

            return (totalGB - freeGB, totalGB);
        }
        catch
        {
            return (0, 0);
        }
    }
}
