using Zepwire.Desktop.Shared.Abstractions;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Services;
using Zepwire.Desktop.Shared.Services;
using System.Diagnostics;
using Zepwire.Shared.Utilities;
using Zepwire.Desktop.Shared.Startup;
using Zepwire.Desktop.Linux.Startup;
using Zepwire.Desktop.UI.Services;
using Avalonia;
using Zepwire.Desktop.UI;

namespace Zepwire.Desktop.Linux;

public class Program
{
    // This is needed for the visual designer to work.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    public static async Task Main(string[] args)
    {
        var version = AppVersionHelper.GetAppVersion();
        var logger = new FileLogger("Zepwire_Desktop", version, "Program.cs");
        var filePath = Environment.ProcessPath ?? Environment.GetCommandLineArgs().First();
        var serverUrl = Debugger.IsAttached ? "http://localhost:5000" : string.Empty;
        var getEmbeddedResult = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(filePath);
        if (getEmbeddedResult.IsSuccess)
        {
            serverUrl = getEmbeddedResult.Value.ServerUrl.AbsoluteUri;
        }
        else
        {
            logger.LogWarning(getEmbeddedResult.Exception, "Failed to extract embedded server data.");
        }

        var services = new ServiceCollection();

        services.AddSingleton<IEmbeddedServerDataProvider, EmbeddedServerDataProvider>();
        services.AddRemoteControlLinux();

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

        if (appState.ArgDict.TryGetValue("org-id", out var orgId))
        {
            appState.OrganizationId = orgId;
        }

        var modeArg = args.SkipWhile(a => a != "--mode" && a != "-m").Skip(1).FirstOrDefault();
        if (!string.IsNullOrEmpty(modeArg) && Enum.TryParse<Zepwire.Desktop.Shared.Enums.AppMode>(modeArg, true, out var parsedMode))
        {
            appState.Mode = parsedMode;
        }
        else if (filePath.Contains("Zepwire_Tray"))
        {
            appState.Mode = Zepwire.Desktop.Shared.Enums.AppMode.Tray;
        }
        else
        {
            appState.Mode = Zepwire.Desktop.Shared.Enums.AppMode.Attended;
        }

        var sessionIdArg = args.SkipWhile(a => a != "--session-id" && a != "-s").Skip(1).FirstOrDefault();
        var dispatcher = provider.GetRequiredService<IUiDispatcher>();
        bool isWorker = !string.IsNullOrEmpty(sessionIdArg);
        bool needsUiThread = appState.Mode is Zepwire.Desktop.Shared.Enums.AppMode.Tray
            or Zepwire.Desktop.Shared.Enums.AppMode.Chat
            or Zepwire.Desktop.Shared.Enums.AppMode.Attended
            || (appState.Mode == Zepwire.Desktop.Shared.Enums.AppMode.Unattended && isWorker);

        if (needsUiThread)
        {
            // Avalonia must start on the main thread; run the client startup
            // (which dispatches into AppStartup) on a background task.
            _ = Task.Run(async () =>
            {
                try
                {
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
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to start remote control client.");
                    Environment.Exit(1);
                }
            });

            Zepwire.Desktop.UI.App.Mode = appState.Mode;
            dispatcher.StartClassicDesktop();
            return;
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


        Console.WriteLine("Press Ctrl + C to exit.");

        var shutdownService = provider.GetRequiredService<IShutdownService>();
        Console.CancelKeyPress += async (s, e) =>
        {
            await shutdownService.Shutdown();
        };

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, dispatcher.ApplicationExitingToken);
        }
        catch (TaskCanceledException) { }
    }
}