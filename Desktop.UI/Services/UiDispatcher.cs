using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Zepwire.Shared.Helpers;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Primitives;

namespace Zepwire.Desktop.UI.Services;

public interface IUiDispatcher
{
    CancellationToken ApplicationExitingToken { get; }
    IClipboard? Clipboard { get; }
    Application? CurrentApp { get; }

    Window? MainWindow { get; }

    void Invoke(Action action);
    Task InvokeAsync(Action action, DispatcherPriority priority = default);
    Task InvokeAsync(Func<Task> func, DispatcherPriority priority = default);
    Task<T> InvokeAsync<T>(Func<Task<T>> func, DispatcherPriority priority = default);
    void Post(Action action, DispatcherPriority priority = default);
    Task<bool> Show(Window window, TimeSpan timeout);

    Task ShowDialog(Window window);
    void ShowMainWindow(Window window);

    void ShowWindow(Window window);
    void Shutdown();
    void StartClassicDesktop();
    Task<Result> StartHeadless();
}

internal class UiDispatcher : IUiDispatcher
{
    private static readonly CancellationTokenSource _appCts = new();
    private static readonly TaskCompletionSource _appReadyTcs = new();
    private static Application? _currentApp;
    private readonly ILogger<UiDispatcher> _logger;
    private AppBuilder? _appBuilder;
    private Window? _headlessMainWindow;

    public UiDispatcher(ILogger<UiDispatcher> logger)
    {
        _logger = logger;
    }

    public CancellationToken ApplicationExitingToken => _appCts.Token;

    public IClipboard? Clipboard
    {
        get
        {
            if (CurrentApp?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktopApp)
            {
                return desktopApp.MainWindow?.Clipboard;
            }

            if (CurrentApp?.ApplicationLifetime is ISingleViewApplicationLifetime svApp)
            {
                return TopLevel.GetTopLevel(svApp.MainView)?.Clipboard;
            }

            if (_headlessMainWindow is not null)
            {
                return _headlessMainWindow.Clipboard;
            }

            return null;
        }
    }

    public Application? CurrentApp => _currentApp ?? _appBuilder?.Instance;

    public Window? MainWindow
    {
        get
        {
            if (CurrentApp?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime app)
            {
                return app.MainWindow;
            }

            return _headlessMainWindow;
        }
    }
    public void Invoke(Action action)
    {
        Dispatcher.UIThread.Invoke(action);
    }

    public Task InvokeAsync(Func<Task> func, DispatcherPriority priority = default)
    {

        return Dispatcher.UIThread.InvokeAsync(func, priority);
    }

    public Task<T> InvokeAsync<T>(Func<Task<T>> func, DispatcherPriority priority = default)
    {
        return Dispatcher.UIThread.InvokeAsync(func, priority);
    }

    public async Task InvokeAsync(Action action, DispatcherPriority priority = default)
    {
        await Dispatcher.UIThread.InvokeAsync(action, priority);
    }

    public void Post(Action action, DispatcherPriority priority = default)
    {
        Dispatcher.UIThread.Post(action, priority);
    }

    public async Task<bool> Show(Window window, TimeSpan timeout)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            using var closeSignal = new SemaphoreSlim(0, 1);
            window.Closed += (sender, arg) =>
            {
                closeSignal.Release();
            };

            if (OperatingSystem.IsMacOS())
            {
                Zepwire.Desktop.Native.MacOS.AppKit.ActivateApp(true);
            }
            if (MainWindow is not null && MainWindow.IsVisible)
            {
                window.Show(MainWindow);
            }
            else
            {
                window.Show();
            }
            if (OperatingSystem.IsMacOS())
            {
                window.Activate();
            }
            var result = await closeSignal.WaitAsync(timeout);
            if (!result)
            {
                window.Close();
            }

            return result;
        });
    }

    public async Task ShowDialog(Window window)
    {
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (MainWindow is not null && MainWindow.IsVisible && !OperatingSystem.IsMacOS())
            {
                await window.ShowDialog(MainWindow);
            }
            else
            {
                using var closeSignal = new SemaphoreSlim(0, 1);
                window.Closed += (sender, arg) =>
                {
                    closeSignal.Release();
                };
                if (OperatingSystem.IsMacOS())
                {
                    Zepwire.Desktop.Native.MacOS.AppKit.ActivateApp(true);
                }
                if (MainWindow is not null && MainWindow.IsVisible)
                {
                    window.Show(MainWindow);
                }
                else
                {
                    window.Show();
                }
                if (OperatingSystem.IsMacOS())
                {
                    window.Activate();
                }

                await closeSignal.WaitAsync();
            }
        });
    }
    public void ShowMainWindow(Window window)
    {
        Dispatcher.UIThread.Invoke(() =>
        {
            _headlessMainWindow = window;
            if (CurrentApp?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow is null)
            {
                desktop.MainWindow = window;
            }
            window.Show();
        });
    }

    public void ShowWindow(Window window)
    {
        Dispatcher.UIThread.Invoke(() =>
        {
            if (MainWindow is not null)
            {
                window.Show(MainWindow);
            }
            else
            {
                window.Show();
            }
        });
    }

    public void Shutdown()
    {
        _appCts.Cancel();
        if (CurrentApp?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                if (lifetime.TryShutdown())
                {
                    return;
                }
            }
            else
            {
                Dispatcher.UIThread.Post(() => lifetime.TryShutdown());
                return;
            }
        }

        Environment.Exit(0);
    }

    public void StartClassicDesktop()
    {
        try
        {
            Dispatcher.UIThread.UnhandledException += (sender, e) =>
            {
                _logger.LogError(e.Exception, "Unhandled UI thread exception: {Details}", e.Exception.ToString());
                e.Handled = true;
            };

            var args = Environment.GetCommandLineArgs();
            _appBuilder = BuildAvaloniaApp();
            var shutdownMode = App.Mode == Zepwire.Desktop.Shared.Enums.AppMode.Tray 
                ? Avalonia.Controls.ShutdownMode.OnExplicitShutdown 
                : Avalonia.Controls.ShutdownMode.OnLastWindowClose;

            if (OperatingSystem.IsMacOS() && App.Mode == Zepwire.Desktop.Shared.Enums.AppMode.Tray)
            {
                Zepwire.Desktop.Native.MacOS.AppKit.SetActivationPolicy(Zepwire.Desktop.Native.MacOS.NSApplicationActivationPolicy.Accessory);
            }

            _appBuilder.StartWithClassicDesktopLifetime(args, shutdownMode);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while starting foreground app.");
            throw;
        }
    }

    public async Task<Result> StartHeadless()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            var argString = RedactSensitiveArgs(args);
            _logger.LogInformation("Starting dispatcher in unattended mode with args: [{args}].", argString);

            // macOS Cocoa requires NSApp to be initialized on the main thread!
            // We cannot use Task.Run for the initial Avalonia AppBuilder setup.
            _appBuilder = BuildAvaloniaApp();
            if (OperatingSystem.IsMacOS())
            {
                Zepwire.Desktop.Native.MacOS.AppKit.SetActivationPolicy(Zepwire.Desktop.Native.MacOS.NSApplicationActivationPolicy.Accessory);
            }

            _ = Task.Run(() =>
            {
                _appBuilder.Start(RunHeadless, args);
            }, _appCts.Token);

            var waitTask = _appReadyTcs.Task;
            var delayTask = Task.Delay(TimeSpan.FromSeconds(10));
            var completedTask = await Task.WhenAny(waitTask, delayTask).ConfigureAwait(false);

            if (completedTask != waitTask)
            {
                const string err = "Unattended dispatcher failed to start in time.";
                _logger.LogError(err);
                Shutdown();
                return Result.Fail(err);
            }

            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while starting background app.");
            return Result.Fail(ex);
        }
    }
    // Avalonia configuration, don't remove; also used by visual designer.
    private static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Avalonia.MacOSPlatformOptions
            {
                ShowInDock = App.Mode != Zepwire.Desktop.Shared.Enums.AppMode.Tray && App.Mode != Zepwire.Desktop.Shared.Enums.AppMode.Unattended,
                DisableDefaultApplicationMenuItems = true
            })
            .WithInterFont()
            .LogToTrace();

    private static void RunHeadless(Application app, string[] args)
    {
        _currentApp = app;
        _appReadyTcs.TrySetResult();
        app.Run(_appCts.Token);
    }

    private static string RedactSensitiveArgs(string[] args)
    {
        var redacted = new string[args.Length];
        var redactNext = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (redactNext)
            {
                redacted[i] = "[REDACTED]";
                redactNext = false;
                continue;
            }

            if (arg.Equals("-a", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--access-key", StringComparison.OrdinalIgnoreCase))
            {
                redacted[i] = arg;
                redactNext = true;
            }
            else if (arg.StartsWith("--access-key=", StringComparison.OrdinalIgnoreCase))
            {
                redacted[i] = "--access-key=[REDACTED]";
            }
            else if (arg.StartsWith("-a=", StringComparison.OrdinalIgnoreCase))
            {
                redacted[i] = "-a=[REDACTED]";
            }
            else
            {
                redacted[i] = arg;
            }
        }

        return string.Join(" ", redacted);
    }
}
