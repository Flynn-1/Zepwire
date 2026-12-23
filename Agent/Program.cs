using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Agent.Services;
using Zepwire.Shared.Utilities;
using Zepwire.Shared.Services;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Runtime.Versioning;
using Zepwire.Agent.Services.Linux;
using Zepwire.Agent.Services.MacOS;
using Zepwire.Agent.Services.Windows;
using Microsoft.Extensions.Hosting;
using System.Linq;
using Microsoft.Win32;
using System.Reflection;
using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Zepwire.Agent.Data;

namespace Zepwire.Agent;

public class Program
{
    public static async Task Main(string[] args)
    {
        try
        {
#if WINDOWS
            if (args.Contains("--uninstall"))
            {
                var uninstaller = new Uninstaller();
                uninstaller.UninstallAgent();
                return;
            }
            if (args.Contains("--mode") || args.Contains("-m"))
            {
                await Zepwire.Desktop.Win.Program.Main(args);
                return;
            }
#endif

#if MACOS
            if (args.Contains("--mode") || args.Contains("-m"))
            {
                await Zepwire.Desktop.Mac.Program.Main(args);
                return;
            }
#endif

#if MACOS
            if (args.Contains("--request-permissions") || args.Contains("--check-permissions") ||
                args.Contains("--check-permissions-file") ||
                (args.Length == 0 && Environment.UserInteractive && Environment.UserName != "root"))
            {
                string? outFile = null;
                int fIdx = Array.IndexOf(args, "--check-permissions-file");
                if (fIdx >= 0 && fIdx < args.Length - 1)
                {
                    outFile = args[fIdx + 1];
                }
                bool shouldPrompt = args.Contains("--request-permissions") ||
                    (args.Length == 0 && Environment.UserInteractive && Environment.UserName != "root");
                RequestMacOSPermissions(wait: false, outFilePath: outFile, prompt: shouldPrompt);
                return;
            }
            if (args.Contains("--wait-for-permissions"))
            {
                RequestMacOSPermissions(wait: true);
                return;
            }
#endif


            var host = Host
                .CreateDefaultBuilder(args)
                .UseWindowsService()
                .UseSystemd()
                .ConfigureServices(RegisterServices)
                .Build();

            await host.StartAsync();

            ApplyEnrollmentTokenArg(args, host.Services);

            await Init(host.Services);

            await host.WaitForShutdownAsync();
        }
        catch (Exception ex)
        {
            var version = AppVersionHelper.GetAppVersion();
            var componentName = Assembly.GetExecutingAssembly().GetName().Name;
            var logger = new FileLogger($"{componentName}", version, "Main");
            logger.LogError(ex, "Error during agent startup.");
            throw;
        }
    }

    private static void ApplyEnrollmentTokenArg(string[] args, IServiceProvider services)
    {
        string? token = null;
        int idx = Array.IndexOf(args, "--enrollment-token");
        if (idx >= 0 && idx < args.Length - 1)
        {
            token = args[idx + 1];
        }
        else
        {
            var prefixed = args.FirstOrDefault(a => a.StartsWith("--enrollment-token=", StringComparison.OrdinalIgnoreCase));
            if (prefixed != null)
            {
                token = prefixed.Substring("--enrollment-token=".Length);
            }
        }
        if (string.IsNullOrWhiteSpace(token))
        {
            token = Environment.GetEnvironmentVariable("ZEPWIRE_ENROLLMENT_TOKEN");
        }
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        var configService = services.GetRequiredService<IConfigService>();
        var info = configService.GetConnectionInfo();
        info.EnrollmentToken = token.Trim();
        configService.SaveConnectionInfo(info);
    }

    private static async Task Init(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILogger<IHost>>();

        try
        {
            var db = services.GetRequiredService<AgentDbContext>();
            await db.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to apply local database migrations.");
        }

        AppDomain.CurrentDomain.UnhandledException += (sender, ex) =>
        {
            if (ex.ExceptionObject is Exception exception)
            {
                logger.LogError(exception, "Unhandled exception in AppDomain.");
            }
            else
            {
                logger.LogError("Unhandled exception in AppDomain.");
            }
        };

        SetWorkingDirectory();

        if (OperatingSystem.IsWindows())
        {
            SetSas(services, logger);
            RegisterUninstallInfo(services, logger);
        }

        // Launch tray first so it runs regardless of connection or update status.
        services.GetRequiredService<IAppLauncher>().LaunchTray();
        
        // Start connection and updates in background task so service startup is not blocked.
        _ = Task.Run(async () =>
        {
            try
            {
                await services.GetRequiredService<IUpdater>().BeginChecking();
                await services.GetRequiredService<IAgentHubConnection>().Connect();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in background initialization tasks.");
            }
        });
    }

    private static void RegisterServices(IServiceCollection services)
    {
        services.AddHttpClient(string.Empty, client =>
        {
            client.DefaultRequestHeaders.Add("ngrok-skip-browser-warning", "true");
        })
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
#if DEBUG
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
#endif
        });

        services.AddDbContext<AgentDbContext>(options =>
            options.UseSqlite($"Data Source={Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Zepwire", "Agent.db")}"));

        services.AddLogging(builder =>
        {
            builder.AddConsole().AddDebug();
            var version = AppVersionHelper.GetAppVersion();
            var componentName = Assembly.GetExecutingAssembly().GetName().Name;
            builder.AddProvider(new FileLoggerProvider($"{componentName}", version));
        });

        services.AddSingleton<IAgentHubConnection, AgentHubConnection>();
        services.AddSingleton<IInteractiveTerminalService, InteractiveTerminalService>();
        services.AddHostedService<TrayWatchdogService>();
        services.AddHostedService<SelfServiceIpcService>();
        services.AddSingleton<ICpuUtilizationSampler, CpuUtilizationSampler>();
        services.AddSingleton<IWakeOnLanService, WakeOnLanService>();
        services.AddHostedService(services => services.GetRequiredService<ICpuUtilizationSampler>());
        services.AddSingleton<IChatClientService, ChatClientService>();
        services.AddSingleton<IWingetService, WingetService>();
        services.AddSingleton<IWindowsUpdateService, WindowsUpdateService>();
        services.AddSingleton<IPeerToPeerCacheService, PeerToPeerCacheService>();
        services.AddHostedService(services => (PeerToPeerCacheService)services.GetRequiredService<IPeerToPeerCacheService>());
        services.AddTransient<IPsCoreShell, PsCoreShell>();
        services.AddTransient<IExternalScriptingShell, ExternalScriptingShell>();
        services.AddSingleton<IConfigService, ConfigService>();
        services.AddSingleton<IUninstaller, Uninstaller>();
        services.AddSingleton<IScriptExecutor, ScriptExecutor>();
        services.AddSingleton<IProcessInvoker, ProcessInvoker>();
        services.AddSingleton<IUpdateDownloader, UpdateDownloader>();
        services.AddSingleton<IFileLogsManager, FileLogsManager>();
        services.AddSingleton<IScriptingShellFactory, ScriptingShellFactory>();

        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IAppLauncher, AppLauncherWin>();
            services.AddSingleton<IUpdater, UpdaterWin>();
            services.AddSingleton<IDeviceInformationService, DeviceInfoGeneratorWin>();
            services.AddSingleton<IElevationDetector, ElevationDetectorWin>();
        }
        else if (OperatingSystem.IsLinux())
        {
            services.AddSingleton<IAppLauncher, AppLauncherLinux>();
            services.AddSingleton<IUpdater, UpdaterLinux>();
            services.AddSingleton<IDeviceInformationService, DeviceInfoGeneratorLinux>();
            services.AddSingleton<IElevationDetector, ElevationDetectorLinux>();
        }
        else if (OperatingSystem.IsMacOS())
        {
            services.AddSingleton<IAppLauncher, AppLauncherMac>();
            services.AddSingleton<IUpdater, UpdaterMac>();
            services.AddSingleton<IDeviceInformationService, DeviceInfoGeneratorMac>();
            services.AddSingleton<IElevationDetector, ElevationDetectorMac>();
        }
        else
        {
            throw new NotSupportedException("Operating system not supported.");
        }
    }

    [SupportedOSPlatform("windows")]
    private static void SetSas(IServiceProvider services, ILogger<IHost> logger)
    {
        try
        {
            var elevationDetector = services.GetRequiredService<IElevationDetector>();
            if (elevationDetector.IsElevated())
            {
                // Set Secure Attention Sequence policy to allow app to simulate Ctrl + Alt + Del.
                var subkey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", true);
                subkey?.SetValue("SoftwareSASGeneration", "3", RegistryValueKind.DWord);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error while setting Secure Attention Sequence in the registry.");
        }
    }

    private static void SetWorkingDirectory()
    {
        var exePath = Environment.ProcessPath ?? Environment.GetCommandLineArgs().First();
        var exeDir = Path.GetDirectoryName(exePath) ?? AppDomain.CurrentDomain.BaseDirectory;
        Directory.SetCurrentDirectory(exeDir);
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterUninstallInfo(IServiceProvider services, ILogger<IHost> logger)
    {
        try
        {
            var appVersion = AppVersionHelper.GetAppVersion();

            // 1. Proactively delete redundant 32-bit (WOW6432Node) registry key if running on 64-bit OS
            // to eliminate duplicate rows in Windows Programs and Features.
            if (Environment.Is64BitOperatingSystem)
            {
                try
                {
                    using var base32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
                    using var uninst32 = base32.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", true);
                    uninst32?.DeleteSubKeyTree("ZepwireAgent", false);
                }
                catch (Exception ex)
                {
                    logger.LogDebug(ex, "Could not clean up 32-bit WOW6432Node uninstall registry key.");
                }
            }

            // 2. Register exclusively in the native system architecture view (64-bit on x64)
            var nativeView = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, nativeView);
            using var uninstallKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", true);
            if (uninstallKey == null) return;

            foreach (var subKeyName in uninstallKey.GetSubKeyNames())
            {
                try
                {
                    using var subKey = uninstallKey.OpenSubKey(subKeyName, true);
                    if (subKey == null) continue;

                    var displayName = subKey.GetValue("DisplayName")?.ToString() ?? "";
                    if (displayName.Contains("Zepwire", StringComparison.OrdinalIgnoreCase))
                    {
                        subKey.SetValue("DisplayVersion", appVersion, RegistryValueKind.String);
                        subKey.SetValue("Publisher", "Zepwire Networks", RegistryValueKind.String);
                        subKey.SetValue("HelpLink", "https://zepwire.com", RegistryValueKind.String);
                        subKey.SetValue("URLInfoAbout", "https://zepwire.com", RegistryValueKind.String);
                        subKey.SetValue("URLUpdateInfo", "https://zepwire.com", RegistryValueKind.String);
                        subKey.SetValue("Contact", "Zepwire Networks Support", RegistryValueKind.String);
                        subKey.SetValue("Comments", "Zepwire Remote Management Agent", RegistryValueKind.String);
                        subKey.SetValue("Readme", "https://zepwire.com", RegistryValueKind.String);

                        if (subKey.GetValue("InstallDate") == null)
                        {
                            subKey.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                        }

                        var exePath = Environment.ProcessPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Zepwire_Agent.exe");
                        if (File.Exists(exePath))
                        {
                            subKey.SetValue("DisplayIcon", $"{exePath},0", RegistryValueKind.String);
                            var installDir = Path.GetDirectoryName(Path.GetDirectoryName(exePath));
                            if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
                            {
                                subKey.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                                try
                                {
                                    long totalBytes = 0;
                                    var dirInfo = new DirectoryInfo(installDir);
                                    foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.AllDirectories))
                                    {
                                        totalBytes += file.Length;
                                    }
                                    if (totalBytes > 0)
                                    {
                                        subKey.SetValue("EstimatedSize", (int)(totalBytes / 1024), RegistryValueKind.DWord);
                                    }
                                }
                                catch { }
                            }
                        }
                        if (Version.TryParse(appVersion, out var parsedVer))
                        {
                            subKey.SetValue("VersionMajor", parsedVer.Major, RegistryValueKind.DWord);
                            subKey.SetValue("VersionMinor", parsedVer.Minor, RegistryValueKind.DWord);
                        }
                        logger.LogInformation("Updated registry uninstall info for {Key} ({View})", subKeyName, nativeView);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogDebug(ex, "Could not update registry uninstall key {Key}", subKeyName);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error while updating uninstall info in registry.");
        }
    }

#if MACOS
    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool CGRequestScreenCaptureAccess();

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool CGPreflightScreenCaptureAccess();

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool AXIsProcessTrusted();

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool AXIsProcessTrustedWithOptions(IntPtr options);

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFDictionaryCreate(
        IntPtr allocator,
        IntPtr[] keys,
        IntPtr[] values,
        nint numValues,
        IntPtr keyCallBacks,
        IntPtr valueCallBacks);

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFStringCreateWithCString(IntPtr alloc, string cStr, uint encoding);

    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr cf);

    [System.Runtime.InteropServices.DllImport("libSystem.B.dylib", EntryPoint = "dlsym")]
    private static extern IntPtr dlsym(IntPtr handle, string symbol);

    private static bool RequestAccessibilityWithPrompt()
    {
        try
        {
            const uint kCFStringEncodingUTF8 = 0x08000100;
            var keyStr = CFStringCreateWithCString(IntPtr.Zero, "AXTrustedCheckOptionPrompt", kCFStringEncodingUTF8);
            var symbolPtr = dlsym(new IntPtr(-2), "kCFBooleanTrue"); // RTLD_DEFAULT = -2
            var boolTrue = symbolPtr != IntPtr.Zero ? System.Runtime.InteropServices.Marshal.ReadIntPtr(symbolPtr) : IntPtr.Zero;

            if (keyStr != IntPtr.Zero && boolTrue != IntPtr.Zero)
            {
                var keys = new[] { keyStr };
                var values = new[] { boolTrue };
                var dict = CFDictionaryCreate(IntPtr.Zero, keys, values, 1, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    return AXIsProcessTrustedWithOptions(dict);
                }
                finally
                {
                    if (dict != IntPtr.Zero) CFRelease(dict);
                    CFRelease(keyStr);
                }
            }
        }
        catch { }
        return AXIsProcessTrusted();
    }

    private static void RequestMacOSPermissions(bool wait = false, string? outFilePath = null, bool prompt = true)
    {
        Console.WriteLine("==================================================");
        Console.WriteLine("  Zepwire Agent — macOS Permission Setup");
        Console.WriteLine("==================================================");

        bool screenOk = false;
        bool axOk = false;
        bool hasPromptedScreen = false;
        bool hasPromptedAx = false;

        do
        {
            // 1. Screen & System Audio Recording
            screenOk = CGPreflightScreenCaptureAccess();
            string screenStr = $"[1] Screen Recording Permission : {(screenOk ? "GRANTED" : "NOT GRANTED")}";
            Console.WriteLine(screenStr);

            if (prompt && !screenOk && !hasPromptedScreen)
            {
                Console.WriteLine("    Requesting Screen Recording permission prompt from macOS...");
                CGRequestScreenCaptureAccess();
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("open", "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_ScreenCapture") { UseShellExecute = true });
                }
                catch
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") { UseShellExecute = true }); } catch { }
                }
                hasPromptedScreen = true;
            }

            // 2. Accessibility
            axOk = AXIsProcessTrusted();
            string axStr = $"[2] Accessibility Permission    : {(axOk ? "GRANTED" : "NOT GRANTED")}";
            Console.WriteLine(axStr);

            if (!string.IsNullOrEmpty(outFilePath))
            {
                try { System.IO.File.WriteAllText(outFilePath, $"{screenStr}\n{axStr}\n"); } catch { }
            }
            if (prompt && !axOk && !hasPromptedAx)
            {
                Console.WriteLine("    Requesting Accessibility permission prompt from macOS...");
                RequestAccessibilityWithPrompt();
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("open", "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_Accessibility") { UseShellExecute = true });
                }
                catch
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") { UseShellExecute = true }); } catch { }
                }
                hasPromptedAx = true;
            }

            if (screenOk && axOk)
            {
                Console.WriteLine("All required permissions are GRANTED. Remote control is ready.");
                break;
            }
            else
            {
                Console.WriteLine("Please toggle the switch ON for 'Zepwire Agent' in System Settings.");
            }

            if (wait)
            {
                Console.WriteLine("Waiting for permissions to be granted...");
                System.Threading.Thread.Sleep(2000);
            }
        } while (wait);
    }
#endif
}
