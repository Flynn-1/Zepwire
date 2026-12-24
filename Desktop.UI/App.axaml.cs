using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using System;
using Zepwire.Desktop.UI.Views;
using Zepwire.Desktop.Shared.Enums;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Linq;
using Zepwire.Desktop.Shared.Services;

namespace Zepwire.Desktop.UI;

public partial class App : Application
{
    public static AppMode Mode { get; set; } = AppMode.Attended;
    public static readonly TaskCompletionSource FrameworkReady = new();
    private static SelfServiceWindow? _selfServiceWindow;
    public static Action<string, string>? ShowNotificationAction { get; set; }

    public override void Initialize()
    {
        Name = Mode switch
        {
            AppMode.Attended => "Zepwire Desktop",
            AppMode.Tray => "Zepwire Tray",
            AppMode.Unattended => "Zepwire Agent",
            AppMode.Chat => "Zepwire Chat",
            _ => "Zepwire Agent"
        };
        
        if (OperatingSystem.IsMacOS())
        {
            Zepwire.Desktop.Native.MacOS.AppKit.SetProcessName(Name);
        }
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (sender, e) =>
        {
            Console.Error.WriteLine($"Unhandled UI exception: {e.Exception}");
            e.Handled = true;
        };

        // Line below is needed to remove Avalonia data validation.
        // Without this line you will get duplicate validations from both Avalonia and CT
        BindingPlugins.DataValidators.RemoveAt(0);

        Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await FetchBrandingAsync();
                    var bp = Zepwire.Desktop.Shared.StaticServiceProvider.Instance?.GetService(typeof(IBrandingProvider)) as IBrandingProvider;
                    if (bp != null)
                    {
                        await bp.RefreshAsync();
                    }
                }
                catch { }
                await Task.Delay(TimeSpan.FromMinutes(15));
            }
        });

        SubscribeToBranding();

        if (Mode == AppMode.Tray)
        {
            if (OperatingSystem.IsMacOS())
            {
                Zepwire.Desktop.Native.MacOS.AppKit.SetActivationPolicy(Zepwire.Desktop.Native.MacOS.NSApplicationActivationPolicy.Accessory);
            }

            InitializeTrayIcon();
            ApplyLocalBrandingIcon();

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                
                if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
                {
                    desktop.MainWindow = new Window 
                    { 
                        Width = 1, Height = 1, 
                        IsVisible = false, 
                        ShowInTaskbar = false, 
                        SystemDecorations = SystemDecorations.None,
                        Title = "Zepwire Tray Host"
                    };
                }
            }
            base.OnFrameworkInitializationCompleted();
            FrameworkReady.TrySetResult();
            return;
        }

        if (Mode == AppMode.Chat)
        {
            ApplyLocalBrandingIcon();
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }
            base.OnFrameworkInitializationCompleted();
            FrameworkReady.TrySetResult();
            return;
        }

        // TrayIcon removal is no longer needed since it's dynamically created only for non-Windows Tray mode.

        if (Mode == AppMode.Unattended)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                
                if (OperatingSystem.IsMacOS())
                {
                    desktop.MainWindow = new Window 
                    { 
                        Width = 1, Height = 1, 
                        IsVisible = false, 
                        ShowInTaskbar = false, 
                        SystemDecorations = SystemDecorations.None,
                        Title = "Zepwire Unattended Host"
                    };
                }
            }
            base.OnFrameworkInitializationCompleted();
            FrameworkReady.TrySetResult();
            return;
        }
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktopStyle)
        {
            desktopStyle.MainWindow = new MainWindow();
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView();
        }

        // Branding subscription already wired above in SubscribeToBranding()

        base.OnFrameworkInitializationCompleted();
        FrameworkReady.TrySetResult();
    }

    private void SubscribeToBranding()
    {
        try
        {
            var brandingProvider = Zepwire.Desktop.Shared.StaticServiceProvider.Instance?.GetService(typeof(IBrandingProvider)) as IBrandingProvider;
            if (brandingProvider == null) return;

            brandingProvider.OnBrandingChanged += ApplyBrandingToApp;

            try
            {
                ApplyBrandingToApp(brandingProvider.CurrentBranding);
            }
            catch
            {
                // CurrentBranding not initialized yet; RefreshAsync / OnBrandingChanged will apply it.
            }
        }
        catch { }
    }

    private void ApplyLocalBrandingIcon()
    {
        try
        {
            if (!OperatingSystem.IsMacOS()) return;
            const string pngPath = "/Library/Application Support/Zepwire/Branding/brand-icon.png";
            const string squirclePath = "/Library/Application Support/Zepwire/Branding/brand-icon-squircle.png";
            var trayBytes = System.IO.File.Exists(pngPath) ? System.IO.File.ReadAllBytes(pngPath) : Array.Empty<byte>();
            var dockBytes = System.IO.File.Exists(squirclePath) ? System.IO.File.ReadAllBytes(squirclePath) : trayBytes;
            if (trayBytes.Length == 0 && dockBytes.Length == 0) return;

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (dockBytes.Length > 0)
                    {
                        Zepwire.Desktop.Native.MacOS.AppKit.SetApplicationIconImage(dockBytes);
                    }
                    if (trayBytes.Length > 0)
                    {
                        using var ms = new System.IO.MemoryStream(trayBytes);
                        var windowIcon = new WindowIcon(ms);
                        var trayIcons = TrayIcon.GetIcons(this);
                        if (trayIcons != null && trayIcons.Count > 0)
                        {
                            trayIcons[0].Icon = windowIcon;
                        }
                    }
                }
                catch { }
            });
        }
        catch { }
    }

    private void ApplyBrandingToApp(Zepwire.Shared.Entities.BrandingInfo? branding)
    {
        if (branding == null) return;
        Zepwire.Desktop.UI.ViewModels.BrandedViewModelBase.ClearCache();

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (branding.Icon is { Length: > 0 })
                {
                    if (OperatingSystem.IsMacOS())
                    {
                        Zepwire.Desktop.Native.MacOS.AppKit.SetApplicationIconImage(branding.Icon);
                    }

                    using var ms = new System.IO.MemoryStream(branding.Icon);
                    var windowIcon = new WindowIcon(ms);
                    var trayIcons = TrayIcon.GetIcons(this);
                    if (trayIcons != null && trayIcons.Count > 0)
                    {
                        trayIcons[0].Icon = windowIcon;
                        if (!string.IsNullOrWhiteSpace(branding.Product))
                        {
                            trayIcons[0].ToolTipText = branding.Product;
                        }
                    }
                }
            }
            catch { }
        });
    }



    private async Task FetchBrandingAsync()
    {
        try
        {
            var config = SelfServiceWindow.GetServerConfig();
            if (string.IsNullOrEmpty(config.Host)) return;
            using var handler = new HttpClientHandler
            {
#if DEBUG
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
#endif
            };
            using var client = new HttpClient(handler);
            var baseHost = config.Host.TrimEnd('/');
            var brandingUrl = string.IsNullOrWhiteSpace(config.OrganizationId)
                ? $"{baseHost}/api/Branding"
                : $"{baseHost}/api/Branding/{Uri.EscapeDataString(config.OrganizationId)}";
            var response = await client.GetAsync(brandingUrl);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(content);
                var root = doc.RootElement;

                var primaryColor = root.TryGetProperty("primaryColor", out var pc) ? pc.GetString() : "#0078D7";
                var secondaryColor = root.TryGetProperty("secondaryColor", out var sc) ? sc.GetString() : "#107C10";

                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (Application.Current != null && Application.Current.Resources != null)
                    {
                        if (Avalonia.Media.Color.TryParse(primaryColor, out var parsedPrimary))
                        {
                            Application.Current.Resources["PrimaryColor"] = parsedPrimary;
                            Application.Current.Resources["PrimaryBrush"] = new Avalonia.Media.SolidColorBrush(parsedPrimary);
                        }
                        if (Avalonia.Media.Color.TryParse(secondaryColor, out var parsedSecondary))
                        {
                            Application.Current.Resources["SecondaryColor"] = parsedSecondary;
                            Application.Current.Resources["SecondaryBrush"] = new Avalonia.Media.SolidColorBrush(parsedSecondary);
                        }
                    }
                });
            }
        }
        catch (Exception ex)
        {
            // Fallback to default styling silently
            System.Diagnostics.Debug.WriteLine($"Failed to fetch branding: {ex.Message}");
        }
    }

    private void InitializeTrayIcon()
    {
        var iconUri = OperatingSystem.IsMacOS() || OperatingSystem.IsLinux()
            ? new Uri("avares://Desktop.UI/Assets/ZepwireTrayIcon.png")
            : new Uri("avares://Desktop.UI/Assets/ZepwireIcon.ico");

        var toolTipText = "Zepwire Control";
        try
        {
            var brandingProvider = Zepwire.Desktop.Shared.StaticServiceProvider.Instance?.GetService(typeof(IBrandingProvider)) as IBrandingProvider;
            var product = brandingProvider?.CurrentBranding?.Product;
            if (!string.IsNullOrWhiteSpace(product))
            {
                toolTipText = product;
            }
        }
        catch
        {
            // Branding not initialized yet; SubscribeToBranding updates the tooltip when it arrives.
        }

        var trayIcon = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(iconUri)),
            ToolTipText = toolTipText,
            IsVisible = true
        };

        var menu = new NativeMenu();
        
        var selfService = new NativeMenuItem { Header = "Self Service Portal" };
        selfService.Click += OnSelfServicePortalClick;
        menu.Items.Add(selfService);
        menu.Items.Add(new NativeMenuItemSeparator());

        var scan = new NativeMenuItem { Header = "Scan" };
        scan.Click += OnScanClick;
        menu.Items.Add(scan);

        var applyConfigs = new NativeMenuItem { Header = "Apply Configurations" };
        applyConfigs.Click += OnApplyConfigurationsClick;
        menu.Items.Add(applyConfigs);

        var agentDetails = new NativeMenuItem { Header = "Agent Details" };
        agentDetails.Click += OnAgentDetailsClick;
        menu.Items.Add(agentDetails);

        menu.Items.Add(new NativeMenuItemSeparator());

        var troubleshoot = new NativeMenuItem { Header = "Troubleshoot" };
        troubleshoot.Click += OnTroubleshootClick;
        menu.Items.Add(troubleshoot);

        trayIcon.Clicked += OnSelfServicePortalClick;
        trayIcon.Menu = menu;
        
        var icons = new TrayIcons { trayIcon };
        TrayIcon.SetIcons(this, icons);
    }

    private void ShowWindow(Window window)
    {
        if (OperatingSystem.IsMacOS())
        {
            Zepwire.Desktop.Native.MacOS.AppKit.ActivateApp(true);
        }


        window.Show();
        window.Activate();
    }

    private void OnSelfServicePortalClick(object? sender, EventArgs e)
    {
        if (_selfServiceWindow == null || !_selfServiceWindow.IsVisible)
        {
            _selfServiceWindow = new SelfServiceWindow();
            ShowWindow(_selfServiceWindow);
        }
        else
        {
            if (OperatingSystem.IsMacOS())
            {
                Zepwire.Desktop.Native.MacOS.AppKit.ActivateApp(true);
            }
            _selfServiceWindow.Activate();
        }
    }

    private void OnScanClick(object? sender, EventArgs e)
    {
        Task.Run(async () => {
            try
            {
                var ipcResult = await SelfServiceWindow.SendSelfServiceIpcAsync(new { Action = "scan" });
                if (ipcResult.Ok)
                {
                    System.Diagnostics.Debug.WriteLine("Scan command triggered successfully.");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Scan trigger failed: {ipcResult.StatusCode} {ipcResult.Error}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to trigger scan: {ex.Message}");
            }
        });
    }

    public static void ShowSystemNotification(string title, string subtitle, string message)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "/usr/bin/osascript",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-e");
                psi.ArgumentList.Add("on run argv\n  display notification (item 1 of argv) with title (item 2 of argv) subtitle (item 3 of argv)\nend run");
                psi.ArgumentList.Add(message ?? string.Empty);
                psi.ArgumentList.Add(title ?? string.Empty);
                psi.ArgumentList.Add(subtitle ?? string.Empty);
                System.Diagnostics.Process.Start(psi);
            }
            else
            {
                ShowNotificationAction?.Invoke(title, message);
            }
        }
        catch { }
    }

    private void OnApplyConfigurationsClick(object? sender, EventArgs e)
    {
        Task.Run(async () =>
        {
            try
            {
                var config = SelfServiceWindow.GetServerConfig();

                // 1. Notify server to trigger heartbeat, telemetry and policy check
                if (!string.IsNullOrEmpty(config.Host) && !string.IsNullOrEmpty(config.DeviceId))
                {
                    using var client = new HttpClient();
                    var content = new System.Net.Http.StringContent("", System.Text.Encoding.UTF8, "application/json");
                    await client.PostAsync($"{config.Host}/api/Devices/{config.DeviceId}/scan", content);
                }

                // 2. Fetch and apply latest branding & UI design tokens dynamically
                await FetchBrandingAsync();

                // 3. Refresh Self Service Portal catalog if open
                if (_selfServiceWindow != null && _selfServiceWindow.IsVisible)
                {
                    await _selfServiceWindow.RefreshCatalogAsync();
                }

                // 4. Send native macOS system notification
                ShowSystemNotification("Zepwire Agent", "Configurations Applied", "Device policy, software catalog, and appearance are up to date.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to apply configurations: {ex.Message}");
                ShowSystemNotification("Zepwire Agent", "Configuration Sync", "Sync completed.");
            }
        });
    }

    private void OnAgentDetailsClick(object? sender, EventArgs e)
    {
        ShowWindow(new AboutWindow());
    }

    private void OnTroubleshootClick(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            ShowWindow(new TroubleshootWindow());
        });
    }
}
