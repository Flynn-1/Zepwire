using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Entities;

namespace Zepwire.Agent.Services;

public interface IWindowsUpdateService
{
    Task<List<DevicePatch>> ScanForUpdatesAsync();
    Task InstallUpdatesAsync(Action<string, int>? onProgress = null);
}

public class WindowsUpdateService : IWindowsUpdateService
{
    private readonly ILogger<WindowsUpdateService> _logger;

    public WindowsUpdateService(ILogger<WindowsUpdateService> logger)
    {
        _logger = logger;
    }

    public async Task<List<DevicePatch>> ScanForUpdatesAsync()
    {
        var patches = new List<DevicePatch>();
        try
        {
            if (!OperatingSystem.IsWindows()) return patches;

            await Task.Run(() =>
            {
#pragma warning disable CA1416
                Type? updateSessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
#pragma warning restore CA1416
                if (updateSessionType == null) return;
                dynamic? updateSession = Activator.CreateInstance(updateSessionType);
                if (updateSession == null) return;
                dynamic updateSearcher = updateSession.CreateUpdateSearcher();
                
                // Search for uninstalled and unhidden updates
                dynamic searchResult = updateSearcher.Search("IsInstalled=0 and IsHidden=0");
                
                foreach (dynamic update in searchResult.Updates)
                {
                    patches.Add(new DevicePatch
                    {
                        PatchId = update.Identity.UpdateID,
                        Title = update.Title,
                        Severity = "OS Update", // We can use something specific for OS
                        IsInstalled = false
                    });
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan for Windows updates.");
        }
        return patches;
    }

    public async Task InstallUpdatesAsync(Action<string, int>? onProgress = null)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) return;

            await Task.Run(() =>
            {
                _logger.LogInformation("Starting Windows Update installation via COM API...");
                onProgress?.Invoke("Initiating Windows Update...", 10);
#pragma warning disable CA1416
                Type? updateSessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
#pragma warning restore CA1416
                if (updateSessionType == null) return;
                
                dynamic? updateSession = Activator.CreateInstance(updateSessionType);
                if (updateSession == null) return;

                dynamic updateSearcher = updateSession.CreateUpdateSearcher();
                dynamic searchResult = updateSearcher.Search("IsInstalled=0 and IsHidden=0");

                if (searchResult.Updates.Count == 0)
                {
                    _logger.LogInformation("No Windows updates found to install.");
                    onProgress?.Invoke("No Windows updates found to install.", 40);
                    return;
                }

                _logger.LogInformation($"Found {searchResult.Updates.Count} Windows updates. Starting download...");
                onProgress?.Invoke($"Downloading {searchResult.Updates.Count} Windows updates...", 20);
                
                // Download
                dynamic downloader = updateSession.CreateUpdateDownloader();
                downloader.Updates = searchResult.Updates;
                downloader.Download();

                _logger.LogInformation("Windows updates downloaded. Starting installation...");
                onProgress?.Invoke("Installing Windows updates...", 35);
                
                // Install
                dynamic installer = updateSession.CreateUpdateInstaller();
                installer.Updates = searchResult.Updates;
                installer.Install();
                
                _logger.LogInformation("Windows updates installation complete.");
                onProgress?.Invoke("Windows updates installation complete.", 45);
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to install Windows updates.");
            onProgress?.Invoke($"Failed to install Windows updates: {ex.Message}", 45);
        }
    }
}
