using Microsoft.Extensions.Logging;
using Zepwire.Shared.Entities;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        if (!OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        try
        {
            // SECURITY: Execute winget.exe EXCLUSIVELY from the TrustedInstaller-protected
            // C:\Program Files\WindowsApps\Microsoft.DesktopAppInstaller_* directory.
            // Never search C:\Users\*\AppData\Local\Microsoft\WindowsApps or unverified PATH entries.
            var candidateRoots = new List<string>();
            var progW6432 = Environment.GetEnvironmentVariable("ProgramW6432");
            if (!string.IsNullOrWhiteSpace(progW6432))
            {
                candidateRoots.Add(Path.Combine(progW6432, "WindowsApps"));
            }

            var progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrWhiteSpace(progFiles))
            {
                var pfWinApps = Path.Combine(progFiles, "WindowsApps");
                if (!candidateRoots.Contains(pfWinApps, StringComparer.OrdinalIgnoreCase))
                {
                    candidateRoots.Add(pfWinApps);
                }
            }

            foreach (var winAppsDir in candidateRoots)
            {
                if (!Directory.Exists(winAppsDir))
                {
                    continue;
                }

                var candidates = Directory.GetDirectories(winAppsDir, "Microsoft.DesktopAppInstaller_*")
                    .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase);

                foreach (var dir in candidates)
                {
                    var exe = Path.Combine(dir, "winget.exe");
                    if (File.Exists(exe))
                    {
                        return exe;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not enumerate WindowsApps directory for winget.exe.");
        }

        return string.Empty;
    }

    public async Task<List<DevicePatch>> ScanForPatchesAsync()
    {
        var patches = new List<DevicePatch>();
        
        try
        {
            if (!OperatingSystem.IsWindows()) return patches;

            var wingetExe = ResolveWingetPath();
            if (string.IsNullOrWhiteSpace(wingetExe) || !File.Exists(wingetExe))
            {
                _logger.LogDebug("TrustedInstaller winget.exe not found under Program Files\\WindowsApps; skipping Winget patch scan.");
                return patches;
            }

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
                        var match = Regex.Match(line, @"(?<Name>.+?)\s{2,}(?<Id>[^\s]+)\s{2,}(?<Version>.+?)\s{2,}(?<Available>[^\s]+)\s{2,}(?<Source>[^\s]+)$", RegexOptions.None, TimeSpan.FromSeconds(1));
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
