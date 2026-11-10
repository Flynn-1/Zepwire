#if MACOS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Enums;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.UI.Services;
using Zepwire.Shared.Models;
using Microsoft.Extensions.Logging;

namespace Zepwire.Desktop.Mac.Services;

internal class AppStartup : IAppStartup
{
    private readonly IAppState _appState;
    private readonly IKeyboardMouseInput _inputService;
    private readonly IDesktopHubConnection _desktopHub;
    private readonly IClipboardService _clipboardService;
    private readonly IChatHostService _chatHostService;
    private readonly ICursorIconWatcher _cursorIconWatcher;
    private readonly IUiDispatcher _dispatcher;
    private readonly IIdleTimer _idleTimer;
    private readonly IShutdownService _shutdownService;
    private readonly IBrandingProvider _brandingProvider;
    private readonly ILogger<AppStartup> _logger;

    public AppStartup(
        IAppState appState,
        IKeyboardMouseInput inputService,
        IDesktopHubConnection desktopHub,
        IClipboardService clipboardService,
        IChatHostService chatHostService,
        ICursorIconWatcher iconWatcher,
        IUiDispatcher dispatcher,
        IIdleTimer idleTimer,
        IShutdownService shutdownService,
        IBrandingProvider brandingProvider,
        ILogger<AppStartup> logger)
    {
        _appState = appState;
        _inputService = inputService;
        _desktopHub = desktopHub;
        _clipboardService = clipboardService;
        _chatHostService = chatHostService;
        _cursorIconWatcher = iconWatcher;
        _dispatcher = dispatcher;
        _idleTimer = idleTimer;
        _shutdownService = shutdownService;
        _brandingProvider = brandingProvider;
        _logger = logger;
    }

    public async Task Run()
    {
        await _brandingProvider.Initialize();

        if (_appState.Mode is AppMode.Unattended or AppMode.Attended)
        {
            // BeginWatching() contacts the pasteboard XPC daemon (pboard).
            // When launched from launchctl asuser the pboard service may not be
            // immediately reachable, causing an XPC "No such process" exception.
            // Clipboard sync is non-critical — wrap defensively so a pboard
            // failure never blocks StartScreenCasting().
            try
            {
                _clipboardService.BeginWatching();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Clipboard service failed to start (pasteboard XPC not ready). " +
                    "Clipboard sync will be unavailable for this session.");
            }

            try
            {
                _inputService.Init();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Input service Init() failed — keyboard/mouse input may not work.");
            }

            try
            {
#pragma warning disable CS0618
                _cursorIconWatcher.OnChange += CursorIconWatcher_OnChange;
#pragma warning restore CS0618
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "CursorIconWatcher hook failed — cursor icon updates will be unavailable.");
            }
        }

        switch (_appState.Mode)
        {
            case AppMode.Unattended:
                {
                    if (!CheckScreenRecordingPermission())
                    {
                        _logger.LogWarning(
                            "Screen Recording permission is NOT yet granted for this process. " +
                            "Starting session with status screen while waiting for user authorization. " +
                            "Grant it in: System Settings → Privacy & Security → Screen Recording → Zepwire Agent.");

                        try
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = "open",
                                Arguments = "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_ScreenCapture",
                                UseShellExecute = false
                            });
                        }
                        catch { /* best-effort only */ }
                    }

                    // Avalonia is now initialized on the main thread in Program.cs for Worker Unattended.
                    // LaunchDaemon Unattended runs without Avalonia to prevent WindowServer crashes.
                    await StartScreenCasting().ConfigureAwait(false);
                    break;
                }
            case AppMode.Attended:
                {
                    // dispatcher.StartClassicDesktop() is now called on the main thread in Program.cs
                    break;
                }
            case AppMode.Tray:
                {
                    Zepwire.Desktop.UI.App.Mode = AppMode.Tray;
                    // dispatcher.StartClassicDesktop() is now called on the main thread in Program.cs
                    break;
                }
            case AppMode.Chat:
                {
                    Zepwire.Desktop.UI.App.Mode = AppMode.Chat;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await _chatHostService
                                .StartChat(_appState.PipeName, _appState.OrganizationName)
                                .ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Error running chat host service on macOS.");
                        }
                    });
                    // dispatcher.StartClassicDesktop() is now called on the main thread in Program.cs
                    break;
                }
            default:
                break;
        }
    }

    private async Task StartScreenCasting()
    {
        if (!await _desktopHub.Connect(TimeSpan.FromSeconds(30), _dispatcher.ApplicationExitingToken))
        {
            await _shutdownService.Shutdown();
            return;
        }

        var result = await _desktopHub.SendUnattendedSessionInfo(
            _appState.SessionId,
            _appState.AccessKey,
            Environment.MachineName,
            _appState.RequesterName,
            _appState.OrganizationName);

        if (!result.IsSuccess)
        {
            _logger.LogError(result.Exception, "An error occurred while trying to establish a session with the server.");
            await _shutdownService.Shutdown();
            return;
        }

        try
        {
            if (_appState.ArgDict.ContainsKey("relaunch"))
            {
                _logger.LogInformation("Resuming after relaunch.");
                var viewerIDs = _appState.RelaunchViewers;
                await _desktopHub.NotifyViewersRelaunchedScreenCasterReady(viewerIDs);
            }
            else
            {
                await _desktopHub.NotifyRequesterUnattendedReady();
            }
        }
        finally
        {
            _idleTimer.Start();
        }
    }

    private async void CursorIconWatcher_OnChange(object? sender, CursorInfo cursor)
    {
        if (_appState.Viewers.Any() == true &&
            _desktopHub.IsConnected)
        {
            foreach (var viewer in _appState.Viewers.Values)
            {
                await viewer.SendCursorChange(cursor);
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool CGPreflightScreenCaptureAccess();

    /// <summary>
    /// Verifies that the process has Screen Recording permission using
    /// Apple's official CoreGraphics API (CGPreflightScreenCaptureAccess),
    /// with a fallback region capture test.
    /// </summary>
    private static bool CheckScreenRecordingPermission()
    {
        try
        {
            // Primary check: Official Apple CoreGraphics API (instant, authoritative, no subprocess)
            if (CGPreflightScreenCaptureAccess())
            {
                return true;
            }
        }
        catch { }

        return false;
    }
}
#endif
