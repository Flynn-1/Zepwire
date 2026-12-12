using System;
using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Zepwire.Desktop.Shared.Enums;
using Zepwire.Desktop.UI.Views;
using Application = Avalonia.Application;

namespace Zepwire.Desktop.Win.Services;

public class TrayIconManagerWin : IDisposable
{
    private NotifyIcon? _notifyIcon;
    private SelfServiceWindow? _selfServiceWindow;
    private AboutWindow? _aboutWindow;
    private TroubleshootWindow? _troubleshootWindow;
    private Zepwire.Desktop.Shared.Services.IBrandingProvider? _brandingProvider;

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    extern static bool DestroyIcon(IntPtr handle);

    public static TrayIconManagerWin? Instance { get; private set; }

    public void Initialize(Zepwire.Desktop.Shared.Services.IBrandingProvider brandingProvider)
    {
        Instance = this;
        Zepwire.Desktop.UI.App.ShowNotificationAction = ShowNotification;
        _brandingProvider = brandingProvider;
        var productName = brandingProvider.CurrentBranding?.Product;
        if (string.IsNullOrWhiteSpace(productName)) productName = "Zepwire Remote Agent";

        _notifyIcon = new NotifyIcon
        {
            Text = productName,
            Visible = true
        };

        try
        {
            UpdateBranding(brandingProvider.CurrentBranding);
            brandingProvider.OnBrandingChanged += UpdateBranding;
        }
        catch
        {
            SetDefaultZepwireIcon();
        }

        var contextMenu = new ContextMenuStrip();

        var selfServiceItem = new ToolStripMenuItem("Self Service Portal");
        selfServiceItem.Click += SelfServiceItem_Click;

        var scanItem = new ToolStripMenuItem("Scan");
        scanItem.Click += ScanItem_Click;

        var applyItem = new ToolStripMenuItem("Apply Configurations");
        applyItem.Click += ApplyConfigurationsItem_Click;

        var agentDetailsItem = new ToolStripMenuItem("Agent Details");
        agentDetailsItem.Click += AboutItem_Click;

        var troubleshootItem = new ToolStripMenuItem("Troubleshoot");
        troubleshootItem.Click += DiagnosticsItem_Click;

        contextMenu.Items.Add(selfServiceItem);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(scanItem);
        contextMenu.Items.Add(applyItem);
        contextMenu.Items.Add(agentDetailsItem);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(troubleshootItem);

        _notifyIcon.ContextMenuStrip = contextMenu;
        _notifyIcon.MouseClick += NotifyIcon_MouseClick;
    }

    public static void ShowNotification(string title, string message)
    {
        try
        {
            Instance?._notifyIcon?.ShowBalloonTip(3000, title, message, ToolTipIcon.Info);
        }
        catch { }
    }

    private void DiagnosticsItem_Click(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_troubleshootWindow == null)
            {
                _troubleshootWindow = new TroubleshootWindow();
                _troubleshootWindow.Closed += (s, args) => _troubleshootWindow = null;
                _troubleshootWindow.Show();
            }
            else
            {
                _troubleshootWindow.Activate();
            }
        });
    }

    private void NotifyIcon_MouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            SelfServiceItem_Click(sender, e);
        }
    }

    private void ScanItem_Click(object? sender, EventArgs e)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var ipcResult = await SelfServiceWindow.SendSelfServiceIpcAsync(new { Action = "scan" });
                if (ipcResult.Ok)
                {
                    Debug.WriteLine("Scan command triggered successfully.");
                }
                else
                {
                    Debug.WriteLine($"Scan trigger failed: {ipcResult.StatusCode} {ipcResult.Error}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to trigger scan: {ex.Message}");
            }
        });
    }

    private void ApplyConfigurationsItem_Click(object? sender, EventArgs e)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var config = SelfServiceWindow.GetServerConfig();

                if (!string.IsNullOrEmpty(config.Host) && !string.IsNullOrEmpty(config.DeviceId))
                {
                    using var client = new HttpClient();
                    var content = new StringContent("", Encoding.UTF8, "application/json");
                    await client.PostAsync($"{config.Host}/api/Devices/{config.DeviceId}/scan", content);
                }

                if (_brandingProvider != null)
                {
                    await _brandingProvider.RefreshAsync();
                }

                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    _selfServiceWindow?.RefreshAppsList();
                });

                ShowNotification("Zepwire Agent", "Configurations Applied");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to apply configurations: {ex.Message}");
                ShowNotification("Zepwire Agent", "Configuration Sync");
            }
        });
    }

    private void UpdateBranding(Zepwire.Shared.Entities.BrandingInfo? branding)
    {
        if (_notifyIcon == null) return;

        if (branding?.Icon?.Length > 0)
        {
            try
            {
                using var ms = new System.IO.MemoryStream(branding.Icon);
                using var bitmap = new Bitmap(ms);
                var hIcon = bitmap.GetHicon();
                _notifyIcon.Icon = Icon.FromHandle(hIcon);
            }
            catch
            {
                SetDefaultZepwireIcon();
            }
        }
        else
        {
            SetDefaultZepwireIcon();
        }
        
        var productName = branding?.Product;
        if (string.IsNullOrWhiteSpace(productName)) productName = "Zepwire Remote Agent";
        _notifyIcon.Text = productName.Length > 63 ? productName.Substring(0, 63) : productName;
    }

    private void SetDefaultZepwireIcon()
    {
        if (_notifyIcon == null) return;
        try
        {
            var assembly = typeof(TrayIconManagerWin).Assembly;
            using var stream = assembly.GetManifestResourceStream("Zepwire.Desktop.Win.Assets.Zepwire_Icon.png");
            if (stream != null)
            {
                using var bitmap = new Bitmap(stream);
                var hIcon = bitmap.GetHicon();
                _notifyIcon.Icon = Icon.FromHandle(hIcon);
                return;
            }
        }
        catch { }

        try
        {
            using var process = Process.GetCurrentProcess();
            var exePath = process.MainModule?.FileName;
            if (!string.IsNullOrEmpty(exePath))
            {
                _notifyIcon.Icon = Icon.ExtractAssociatedIcon(exePath) ?? SystemIcons.Application;
            }
            else
            {
                _notifyIcon.Icon = SystemIcons.Application;
            }
        }
        catch
        {
            _notifyIcon.Icon = SystemIcons.Application;
        }
    }

    private void AboutItem_Click(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_aboutWindow == null)
            {
                _aboutWindow = new AboutWindow();
                _aboutWindow.Closed += (s, args) => _aboutWindow = null;
                _aboutWindow.Show();
            }
            else
            {
                _aboutWindow.Activate();
            }
        });
    }

    private void SelfServiceItem_Click(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_selfServiceWindow == null)
            {
                _selfServiceWindow = new SelfServiceWindow();
                _selfServiceWindow.Closed += (s, args) => _selfServiceWindow = null;
                _selfServiceWindow.Show();
            }
            else
            {
                _selfServiceWindow.Activate();
                _selfServiceWindow.RefreshAppsList();
            }
        });
    }

    public void Dispose()
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
    }
}
