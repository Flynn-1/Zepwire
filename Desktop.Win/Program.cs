using Avalonia;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.Shared.Startup;
using Zepwire.Desktop.UI;
using Zepwire.Desktop.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Zepwire.Desktop.Win.Startup;
using Zepwire.Shared.Services;
using Zepwire.Shared.Utilities;
using System.Diagnostics;
using System.Runtime.Versioning;
using Zepwire.Desktop.UI.Startup;
using System.Threading;

namespace Zepwire.Desktop.Win;

public class Program
{
    private static Mutex? _trayMutex;

    // This is needed for the visual designer to work.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();


    [SupportedOSPlatform("windows")]
    public static async Task Main(string[] args)
    {
        var version = AppVersionHelper.GetAppVersion();
        var logger = new FileLogger("Zepwire_Desktop", version, "Program.cs");
        var filePath = Environment.ProcessPath ?? Environment.GetCommandLineArgs().First();
        var serverUrl = Debugger.IsAttached ? "https://localhost:5001" : string.Empty;
        var getEmbeddedResult =  EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(filePath);
        if (getEmbeddedResult.IsSuccess)
        {
            serverUrl = getEmbeddedResult.Value.ServerUrl.AbsoluteUri;
        }
        else
        {
            logger.LogWarning(getEmbeddedResult.Exception, "Failed to extract embedded server data.");
        }

        // Prevent multiple tray instances via Mutex
        if (args.Contains("--mode") && args.Contains("Tray"))
        {
            // Kill any legacy tray processes from prior versions to prevent duplicate icons
            try
            {
                var processes = Process.GetProcessesByName("Zepwire_Desktop");
                foreach (var p in processes)
                {
                    if (p.Id != Environment.ProcessId)
                    {
                        p.Kill();
                    }
                }
            }
            catch { }

            try
            {
                _trayMutex = new Mutex(true, "Global\\Zepwire_Desktop_Tray_Mutex", out var createdNew);
                if (!createdNew)
                {
                    logger.LogInformation("Tray icon is already running. Exiting.");
                    Environment.Exit(0);
                    return;
                }
            }
            catch (UnauthorizedAccessException)
            {
                logger.LogWarning("Access to Global\\Zepwire_Desktop_Tray_Mutex denied. Falling back to Local mutex.");
                try
                {
                    _trayMutex = new Mutex(true, "Local\\Zepwire_Desktop_Tray_Mutex", out var createdNewLocal);
                    if (!createdNewLocal)
                    {
                        logger.LogInformation("Tray icon is already running locally. Exiting.");
                        Environment.Exit(0);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to create local tray Mutex.");
                }
            }
        }

        var services = new ServiceCollection();

        services.AddSingleton<IEmbeddedServerDataProvider>(EmbeddedServerDataProvider.Instance);

        services.AddRemoteControlXplat();
        services.AddRemoteControlUi();
        services.AddRemoteControlWindows();

        services.AddLogging(builder =>
        {
            if (EnvironmentHelper.IsDebug)
            {
                builder.SetMinimumLevel(LogLevel.Debug);
            }
            builder.AddProvider(new FileLoggerProvider("Zepwire_Desktop", version));
        });

        var provider = services.BuildServiceProvider();

        var appState = provider.GetRequiredService<IAppState>();

        if (getEmbeddedResult.IsSuccess)
        {
            appState.OrganizationId = getEmbeddedResult.Value.OrganizationId;
            appState.Host = getEmbeddedResult.Value.ServerUrl.AbsoluteUri;
        }

        if (appState.ArgDict.TryGetValue("org-id", out var orgId) && !string.IsNullOrWhiteSpace(orgId))
        {
            appState.OrganizationId = orgId;
        }

        if (appState.ArgDict.TryGetValue("host", out var hostArg) && !string.IsNullOrWhiteSpace(hostArg))
        {
            serverUrl = hostArg;
            appState.Host = hostArg;
        }

        // If serverUrl is still empty (e.g. launched via Windows Registry Run key without command-line args),
        // fall back to Windows Registry HKLM\Software\Zepwire or ConnectionInfo.json.
        if (string.IsNullOrEmpty(serverUrl))
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };
                    foreach (var view in views)
                    {
                        using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(
                            Microsoft.Win32.RegistryHive.LocalMachine,
                            view);
                        using var key = baseKey.OpenSubKey(@"Software\Zepwire");
                        if (key != null)
                        {
                            var regHost = key.GetValue("HostUrl")?.ToString();
                            var regOrgId = key.GetValue("OrgId")?.ToString();
                            if (!string.IsNullOrWhiteSpace(regHost))
                            {
                                serverUrl = regHost;
                                appState.Host = regHost;
                                if (!string.IsNullOrWhiteSpace(regOrgId) && string.IsNullOrEmpty(appState.OrganizationId))
                                {
                                    appState.OrganizationId = regOrgId;
                                }
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to read configuration from Windows Registry fallback.");
            }

            if (string.IsNullOrEmpty(serverUrl))
            {
                try
                {
                    var connectionInfoPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ConnectionInfo.json");
                    if (System.IO.File.Exists(connectionInfoPath))
                    {
                        var json = System.IO.File.ReadAllText(connectionInfoPath);
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("Host", out var h))
                        {
                            var fileHost = h.GetString();
                            if (!string.IsNullOrWhiteSpace(fileHost))
                            {
                                serverUrl = fileHost;
                                appState.Host = fileHost;
                            }
                        }
                        if (doc.RootElement.TryGetProperty("OrganizationID", out var o) && string.IsNullOrEmpty(appState.OrganizationId))
                        {
                            appState.OrganizationId = o.GetString() ?? string.Empty;
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to read configuration from ConnectionInfo.json fallback.");
                }
            }
        }

        var result = await provider.UseRemoteControlClient(
            args,
            "The remote control client for Zepwire.",
            serverUrl,
            false);

        if (!result.IsSuccess)
        {
            logger.LogError(result.Exception, "Failed to start remote control client.");
            Environment.Exit(1);
        }

        var dispatcher = provider.GetRequiredService<IUiDispatcher>();

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, dispatcher.ApplicationExitingToken);
        }
        catch (OperationCanceledException) { }

        _trayMutex?.Dispose();

        // Output type is WinExe, so we need to explicitly exit.
        Environment.Exit(0);
    }
}