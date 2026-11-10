using Microsoft.Extensions.Logging;
using Zepwire.Shared.Entities;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System;
using System.Text.RegularExpressions;

namespace Zepwire.Agent.Services;

public interface IWingetService
{
    Task<List<DevicePatch>> ScanForPatchesAsync();
    string ResolveWingetPath();
}

public class WingetService : IWingetService
{
    private readonly ILogger<WingetService> _logger;

    public WingetService(ILogger<WingetService> logger)
    {
        _logger = logger;
    }

    public string ResolveWingetPath()
    {
        if (!OperatingSystem.IsWindows()) return "winget";

        try
        {
            var winAppsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            if (Directory.Exists(winAppsDir))
            {
                var candidates = Directory.GetDirectories(winAppsDir, "Microsoft.DesktopAppInstaller_*_8wekyb3d8bbwe");
                foreach (var dir in candidates)
                {
                    var exe = Path.Combine(dir, "winget.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
        }
        catch {}

        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var userWinget = Path.Combine(localAppData, "Microsoft", "WindowsApps", "winget.exe");
            if (File.Exists(userWinget)) return userWinget;
        }
        catch {}

        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var usersDir = Path.Combine(root, "Users");
            if (Directory.Exists(usersDir))
            {
                foreach (var uDir in Directory.GetDirectories(usersDir))
                {
                    var uWinget = Path.Combine(uDir, "AppData", "Local", "Microsoft", "WindowsApps", "winget.exe");
                    if (File.Exists(uWinget)) return uWinget;
                }
            }
        }
        catch {}

        return "winget";
    }

    public async Task<List<DevicePatch>> ScanForPatchesAsync()
    {
        var patches = new List<DevicePatch>();
        
        try
        {
            if (!OperatingSystem.IsWindows()) return patches;

            var wingetExe = ResolveWingetPath();
            _logger.LogInformation("Scanning for patches via Winget ({Path})...", wingetExe);

            var startInfo = new ProcessStartInfo
            {
                FileName = wingetExe,
                Arguments = "upgrade --accept-source-agreements",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            if (process != null)
            {
                string output = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();

                var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                bool parseLines = false;
                int idIdx = -1, verIdx = -1, availIdx = -1, srcIdx = -1;
                string? prevLine = null;
                
                foreach (var rawLine in lines)
                {
                    var line = rawLine;
                    if (!parseLines)
                    {
                        if (line.StartsWith("---"))
                        {
                            parseLines = true;
                            if (prevLine != null)
                            {
                                idIdx = prevLine.IndexOf("Id", StringComparison.OrdinalIgnoreCase);
                                verIdx = prevLine.IndexOf("Version", StringComparison.OrdinalIgnoreCase);
                                availIdx = prevLine.IndexOf("Available", StringComparison.OrdinalIgnoreCase);
                                srcIdx = prevLine.IndexOf("Source", StringComparison.OrdinalIgnoreCase);
                            }
                        }
                        else
                        {
                            prevLine = line;
                        }
                        continue;
                    }
                    
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (line.Contains("upgrades available", StringComparison.OrdinalIgnoreCase)) continue;

                    string name = "", id = "", version = "", available = "";

                    if (idIdx > 0 && verIdx > idIdx && availIdx > verIdx && line.Length >= availIdx)
                    {
                        name = line.Substring(0, Math.Min(idIdx, line.Length)).Trim();
                        id = line.Length > idIdx ? line.Substring(idIdx, Math.Min(verIdx - idIdx, line.Length - idIdx)).Trim() : "";
                        version = line.Length > verIdx ? line.Substring(verIdx, Math.Min(availIdx - verIdx, line.Length - verIdx)).Trim() : "";
                        available = srcIdx > availIdx && line.Length > srcIdx 
                            ? line.Substring(availIdx, Math.Min(srcIdx - availIdx, line.Length - availIdx)).Trim() 
                            : (line.Length > availIdx ? line.Substring(availIdx).Trim() : "");
                    }
                    else
                    {
                        // Fallback regex if header indices couldn't be resolved
                        var match = Regex.Match(line, @"(?<Name>.+?)\s{2,}(?<Id>[^\s]+)\s{2,}(?<Version>.+?)\s{2,}(?<Available>[^\s]+)\s{2,}(?<Source>[^\s]+)$");
                        if (match.Success)
                        {
                            name = match.Groups["Name"].Value.Trim();
                            id = match.Groups["Id"].Value.Trim();
                            version = match.Groups["Version"].Value.Trim();
                            available = match.Groups["Available"].Value.Trim();
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                    {
                        patches.Add(new DevicePatch
                        {
                            PatchId = id,
                            Title = name,
                            CurrentVersion = version,
                            AvailableVersion = available,
                            Severity = "App Update",
                            PatchType = "App",
                            Status = "Available",
                            IsInstalled = false
                        });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan for Winget patches.");
        }

        return patches;
    }
}
