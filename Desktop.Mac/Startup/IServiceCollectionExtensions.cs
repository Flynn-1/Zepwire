#if MACOS
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Startup;
using Microsoft.Extensions.DependencyInjection;
using Zepwire.Desktop.Mac.Services;
using Zepwire.Desktop.UI.Services;
using Zepwire.Desktop.UI.Startup;

namespace Zepwire.Desktop.Mac.Startup;

public static class IServiceCollectionExtensions
{
    public static void AddRemoteControlMac(this IServiceCollection services)
    {
        services.AddRemoteControlXplat();
        services.AddRemoteControlUi();

        services.AddSingleton<IAppStartup, AppStartup>();
        services.AddSingleton<ICursorIconWatcher, CursorIconWatcherMac>();
        services.AddSingleton<IKeyboardMouseInput, KeyboardMouseInputMac>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IAudioCapturer, AudioCapturerMac>();
        services.AddTransient<IScreenCapturer, ScreenCapturerMac>();
        services.AddScoped<IFileTransferService, FileTransferServiceMac>();
        services.AddSingleton<ISessionIndicator, SessionIndicator>();
        services.AddSingleton<IShutdownService, ShutdownServiceMac>();
    }
}
#endif
