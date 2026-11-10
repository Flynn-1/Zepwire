using System;
using System.Diagnostics;
using System.Drawing;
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

        var selfServiceItem = new ToolStripMenuItem($"{productName} Self Service");
        selfServiceItem.Click += SelfServiceItem_Click;

        var syncItem = new ToolStripMenuItem("Force Sync Now");
        syncItem.Click += SyncItem_Click;

        var diagnosticsItem = new ToolStripMenuItem("Connection Diagnostics");
        diagnosticsItem.Click += DiagnosticsItem_Click;

        var relaunchItem = new ToolStripMenuItem("Relaunch Agent Service");
        relaunchItem.Click += RelaunchItem_Click;

        var aboutItem = new ToolStripMenuItem($"About {productName}");
        aboutItem.Click += AboutItem_Click;

        contextMenu.Items.Add(selfServiceItem);
        contextMenu.Items.Add(syncItem);
        contextMenu.Items.Add(diagnosticsItem);
        contextMenu.Items.Add(relaunchItem);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(aboutItem);

        _notifyIcon.ContextMenuStrip = contextMenu;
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

    private void RelaunchItem_Click(object? sender, EventArgs e)
    {
        var confirm = MessageBox.Show(
            "Are you sure you want to restart the Zepwire Agent background service?\n\nThis will trigger UAC elevation.",
            "Restart Agent Service",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell",
                    Arguments = "-Command \"Restart-Service -Name Zepwire_Agent, Zepwire -ErrorAction SilentlyContinue\"",
                    UseShellExecute = true,
                    Verb = "runas",
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to restart service: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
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

    private void SyncItem_Click(object? sender, EventArgs e)
    {
        if (_brandingProvider == null) return;

        // Refresh branding live — no UAC prompt, no service restart, no tray flicker.
        // The OnBrandingChanged event fires automatically and UpdateBranding() re-renders the icon.
        _ = Task.Run(async () =>
        {
            try
            {
                await _brandingProvider.RefreshAsync();

                // If the Self-Service window is open, refresh its apps list too
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    _selfServiceWindow?.RefreshAppsList();
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Sync failed: {ex.Message}");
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
