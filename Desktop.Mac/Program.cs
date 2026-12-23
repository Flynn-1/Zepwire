
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.Shared.Startup;
using Zepwire.Desktop.UI.Services;
using Zepwire.Shared.Services;
using Zepwire.Shared.Utilities;
using Zepwire.Desktop.Mac.Startup;
using Zepwire.Desktop.Shared.Enums;

namespace Zepwire.Desktop.Mac;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var version = AppVersionHelper.GetAppVersion();
        var logger = new FileLogger("Zepwire_Desktop_Mac", version, "Program.cs");
        var filePath = Environment.ProcessPath ?? Environment.GetCommandLineArgs().First();
        var serverUrl = Debugger.IsAttached ? "http://localhost:5000" : string.Empty;
        
        var getEmbeddedResult = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(filePath);
        if (!getEmbeddedResult.IsSuccess)
        {
            // Fallback: check bundle directory if running in .app (e.g. Zepwire Desktop[...].app)
            var dirName = System.IO.Path.GetDirectoryName(filePath);
            if (dirName != null)
            {
                var bundleRoot = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(dirName));
                if (bundleRoot != null && bundleRoot.EndsWith(".app"))
                {
                    getEmbeddedResult = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(bundleRoot);
                    if (!getEmbeddedResult.IsSuccess)
                    {
                        var parentDir = System.IO.Path.GetDirectoryName(bundleRoot);
                        if (parentDir != null)
                        {
                            getEmbeddedResult = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(parentDir);
                        }
                    }
                }
            }
        }

        if (getEmbeddedResult.IsSuccess)
        {
            serverUrl = getEmbeddedResult.Value.ServerUrl.AbsoluteUri;
        }

        var services = new ServiceCollection();
        services.AddSingleton<IEmbeddedServerDataProvider, EmbeddedServerDataProvider>();
        services.AddRemoteControlMac();

        services.AddLogging(builder =>
        {
            if (EnvironmentHelper.IsDebug)
            {
                builder.SetMinimumLevel(LogLevel.Debug);
            }
            builder.AddProvider(new FileLoggerProvider("Zepwire_Desktop_Mac", version));
        });

        var provider = services.BuildServiceProvider();
        var appState = provider.GetRequiredService<IAppState>();

        if (getEmbeddedResult.IsSuccess)
        {
            appState.OrganizationId = getEmbeddedResult.Value.OrganizationId;
            appState.Host = getEmbeddedResult.Value.ServerUrl.AbsoluteUri;
        }

        if (appState.ArgDict.TryGetValue("org-id", out var orgId))
        {
            appState.OrganizationId = orgId;
        }

        var modeArg = args.SkipWhile(a => a != "--mode" && a != "-m").Skip(1).FirstOrDefault();
        if (!string.IsNullOrEmpty(modeArg) && Enum.TryParse<Zepwire.Desktop.Shared.Enums.AppMode>(modeArg, true, out var parsedMode))
        {
            appState.Mode = parsedMode;
        }
        else if (filePath.Contains("Zepwire_Tray") || filePath.Contains("Zepwire Tray.app"))
        {
            appState.Mode = AppMode.Tray;
        }
        else
        {
            appState.Mode = AppMode.Attended;
        }

        var sessionIdArg = args.SkipWhile(a => a != "--session-id" && a != "-s").Skip(1).FirstOrDefault();

        bool isPermissionCheck = args.Contains("--request-permissions") || args.Contains("--check-permissions") || args.Contains("--check-permissions-file");
        if (isPermissionCheck)
        {
            try
            {
                await provider.UseRemoteControlClient(args, "The remote control client for Zepwire on macOS.", serverUrl, false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to start remote control client on macOS.");
            }
            return;
        }

        bool isWorker = !string.IsNullOrEmpty(sessionIdArg);
        bool needsGui = appState.Mode == AppMode.Tray || appState.Mode == AppMode.Chat || appState.Mode == AppMode.Attended || (appState.Mode == AppMode.Unattended && isWorker);

        _ = Task.Run(async () =>
        {
            try
            {
                if (needsGui)
                {
                    await Zepwire.Desktop.UI.App.FrameworkReady.Task;
                }

                var result = await provider.UseRemoteControlClient(
                    args,
                    "The remote control client for Zepwire on macOS.",
                    serverUrl,
                    false);

                if (!result.IsSuccess)
                {
                    logger.LogError(result.Exception, "Failed to start remote control client on macOS.");
                    Environment.Exit(1);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to start remote control client on macOS.");
                Environment.Exit(1);
            }
        });

        Console.WriteLine("Press Ctrl + C to exit.");

        var shutdownService = provider.GetRequiredService<IShutdownService>();
        Console.CancelKeyPress += async (s, e) =>
        {
            await shutdownService.Shutdown();
        };

        var dispatcher = provider.GetRequiredService<IUiDispatcher>();
        
        if (needsGui)
        {
            Zepwire.Desktop.UI.App.Mode = appState.Mode;
            
            if (appState.Mode == AppMode.Tray || appState.Mode == AppMode.Unattended)
            {
                Zepwire.Desktop.Native.MacOS.AppKit.SetActivationPolicy(Zepwire.Desktop.Native.MacOS.NSApplicationActivationPolicy.Accessory);
            }

            dispatcher.StartClassicDesktop();
        }
        else
        {
            // LaunchDaemon (no SessionId) runs without Avalonia to avoid WindowServer crashes
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, dispatcher.ApplicationExitingToken);
            }
            catch (TaskCanceledException) { }
        }
    }
}
