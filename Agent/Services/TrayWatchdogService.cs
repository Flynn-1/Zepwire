using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zepwire.Agent.Interfaces;

namespace Zepwire.Agent.Services;

public class TrayWatchdogService : BackgroundService
{
    private readonly IAppLauncher _appLauncher;
    private readonly ILogger<TrayWatchdogService> _logger;

    public TrayWatchdogService(IAppLauncher appLauncher, ILogger<TrayWatchdogService> logger)
    {
        _appLauncher = appLauncher;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("TrayWatchdogService is starting.");

        // Wait a bit before first check to let everything start up
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_appLauncher.IsTrayRunning())
                {
                    _logger.LogInformation("Tray icon process not found. Attempting to relaunch...");
                    _appLauncher.LaunchTray();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while checking tray icon status.");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
