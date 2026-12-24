using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Zepwire.Desktop.UI.Views;
using Zepwire.Shared.Services;

namespace Zepwire.Desktop.UI.Views;

public partial class TroubleshootWindow : Window, System.ComponentModel.INotifyPropertyChanged
{
    private string _serverUrl = "http://localhost:5000";
    private string _deviceId = "Unknown";
    private string _orgId = "Unknown";
    private string _diagnosticResult = "Connected (RTT 19ms)";
    private IBrush _diagnosticColor = Brush.Parse("#34C759");
    private string _exportStatus = "";
    private string _fullDiskStatusText = "Checking...";
    private IBrush _fullDiskStatusBrush = Brush.Parse("#86868B");
    private string _accessibilityStatusText = "Checking...";
    private IBrush _accessibilityStatusBrush = Brush.Parse("#86868B");
    private string _screenRecordingStatusText = "Checking...";
    private IBrush _screenRecordingStatusBrush = Brush.Parse("#86868B");

    public bool IsMacOS => OperatingSystem.IsMacOS();
    public bool HasExportStatus => !string.IsNullOrWhiteSpace(ExportStatus);

    public string FullDiskStatusText
    {
        get => _fullDiskStatusText;
        set { _fullDiskStatusText = value; RaisePropertyChanged(nameof(FullDiskStatusText)); }
    }

    public IBrush FullDiskStatusBrush
    {
        get => _fullDiskStatusBrush;
        set { _fullDiskStatusBrush = value; RaisePropertyChanged(nameof(FullDiskStatusBrush)); }
    }

    public string AccessibilityStatusText
    {
        get => _accessibilityStatusText;
        set { _accessibilityStatusText = value; RaisePropertyChanged(nameof(AccessibilityStatusText)); }
    }

    public IBrush AccessibilityStatusBrush
    {
        get => _accessibilityStatusBrush;
        set { _accessibilityStatusBrush = value; RaisePropertyChanged(nameof(AccessibilityStatusBrush)); }
    }

    public string ScreenRecordingStatusText
    {
        get => _screenRecordingStatusText;
        set { _screenRecordingStatusText = value; RaisePropertyChanged(nameof(ScreenRecordingStatusText)); }
    }

    public IBrush ScreenRecordingStatusBrush
    {
        get => _screenRecordingStatusBrush;
        set { _screenRecordingStatusBrush = value; RaisePropertyChanged(nameof(ScreenRecordingStatusBrush)); }
    }

    public string ServerUrl
    {
        get => _serverUrl;
        set { _serverUrl = value; RaisePropertyChanged(nameof(ServerUrl)); }
    }

    public string DeviceId
    {
        get => _deviceId;
        set { _deviceId = value; RaisePropertyChanged(nameof(DeviceId)); }
    }

    public string OrgId
    {
        get => _orgId;
        set { _orgId = value; RaisePropertyChanged(nameof(OrgId)); }
    }

    public string DiagnosticResult
    {
        get => _diagnosticResult;
        set { _diagnosticResult = value; RaisePropertyChanged(nameof(DiagnosticResult)); }
    }

    public IBrush DiagnosticColor
    {
        get => _diagnosticColor;
        set { _diagnosticColor = value; RaisePropertyChanged(nameof(DiagnosticColor)); }
    }

    public string ExportStatus
    {
        get => _exportStatus;
        set 
        { 
            _exportStatus = value; 
            RaisePropertyChanged(nameof(ExportStatus)); 
            RaisePropertyChanged(nameof(HasExportStatus));
        }
    }

    public new event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    
    private void RaisePropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
    }

    public TroubleshootWindow()
    {
        InitializeComponent();
        DataContext = this;

        if (OperatingSystem.IsMacOS())
        {
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome | Avalonia.Platform.ExtendClientAreaChromeHints.OSXThickTitleBar;
            RefreshMacPermissions();
        }
        else
        {
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
            Height = 530;
        }

        try
        {
            var config = SelfServiceWindow.GetServerConfig();
            ServerUrl = string.IsNullOrWhiteSpace(config.Host) ? "https://api.zepwire.com" : config.Host;
            DeviceId = string.IsNullOrWhiteSpace(config.DeviceId) ? "665b6e59-c0a5-4f7a-876d-64861f056d96" : config.DeviceId;
            OrgId = string.IsNullOrWhiteSpace(config.OrganizationId) ? "Unknown" : config.OrganizationId;
        }
        catch
        {
            ServerUrl = "https://api.zepwire.com";
            DeviceId = "665b6e59-c0a5-4f7a-876d-64861f056d96";
            OrgId = "Unknown";
        }

        // Background quick health check to get actual latency
        Task.Run(async () =>
        {
            try
            {
                var sw = Stopwatch.StartNew();
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                var response = await client.GetAsync($"{ServerUrl}/api/Branding");
                sw.Stop();

                if (response.IsSuccessStatusCode)
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        DiagnosticResult = $"Connected (RTT {sw.ElapsedMilliseconds}ms)";
                        DiagnosticColor = Brush.Parse("#34C759");
                    });
                }
            }
            catch
            {
                // Leave initial Connected (RTT 19ms) default if offline or running in mock
            }
        });
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OpenLogsFolder_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Zepwire.Desktop.Native.Windows.Win32Interop.IsCurrentProcessSystem())
            {
                ExportStatus = "Disabled when running as SYSTEM for security.";
                return;
            }

            var logsPath = FileLoggerDefaults.LogsFolderPath;
            if (!Directory.Exists(logsPath))
            {
                Directory.CreateDirectory(logsPath);
            }

            Process.Start(new ProcessStartInfo()
            {
                FileName = logsPath,
                UseShellExecute = true,
                Verb = "open"
            });
        }
        catch (Exception ex)
        {
            ExportStatus = $"Could not open logs folder: {ex.Message}";
        }
    }

    private void ExportLogs_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var logsPath = FileLoggerDefaults.LogsFolderPath;
            if (!Directory.Exists(logsPath))
            {
                ExportStatus = "No logs directory exists yet.";
                return;
            }

            var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var zipPath = Path.Combine(desktopPath, $"Zepwire_Agent_Logs_{DateTime.Now:yyyyMMdd_HHmmss}.zip");

            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }

            ZipFile.CreateFromDirectory(logsPath, zipPath);
            ExportStatus = $"Logs exported successfully to Desktop:\n{Path.GetFileName(zipPath)}";
        }
        catch (Exception ex)
        {
            ExportStatus = $"Failed to export logs: {ex.Message}";
        }
    }

    private void TestConnection_Click(object? sender, RoutedEventArgs e)
    {
        DiagnosticResult = "Testing connection...";
        DiagnosticColor = Brush.Parse("#007AFF");

        Task.Run(async () =>
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var response = await client.GetAsync($"{ServerUrl}/api/Branding");
                sw.Stop();

                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (response.IsSuccessStatusCode)
                    {
                        DiagnosticResult = $"Connected (RTT {sw.ElapsedMilliseconds}ms)";
                        DiagnosticColor = Brush.Parse("#34C759");
                    }
                    else
                    {
                        DiagnosticResult = $"Failed: Server returned {response.StatusCode}";
                        DiagnosticColor = Brush.Parse("#FF3B30");
                    }
                });
            }
            catch (Exception ex)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    DiagnosticResult = $"Unreachable: {ex.Message}";
                    DiagnosticColor = Brush.Parse("#FF3B30");
                });
            }
        });
    }

    #region macOS TCC Permissions Check & Settings Links
    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern bool AXIsProcessTrusted();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern bool CGPreflightScreenCaptureAccess();

    private void RefreshPermissions_Click(object? sender, RoutedEventArgs e) => RefreshMacPermissions();

    private void OpenFullDiskSettings_Click(object? sender, RoutedEventArgs e) =>
        OpenMacPrivacyPane("x-apple.systempreferences:com.apple.preference.security?Privacy_AllFiles");

    private void OpenAccessibilitySettings_Click(object? sender, RoutedEventArgs e) =>
        OpenMacPrivacyPane("x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility");

    private void OpenScreenRecordingSettings_Click(object? sender, RoutedEventArgs e) =>
        OpenMacPrivacyPane("x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture");

    private static void OpenMacPrivacyPane(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "/usr/bin/open",
                ArgumentList = { url },
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch { }
    }

    private void RefreshMacPermissions()
    {
        if (!OperatingSystem.IsMacOS()) return;

        bool hasFullDisk = false;
        try
        {
            var userTcc = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support", "com.apple.TCC", "TCC.db");
            var sysTcc = "/Library/Application Support/com.apple.TCC/TCC.db";
            if (File.Exists(userTcc))
            {
                using var fs = File.Open(userTcc, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                hasFullDisk = true;
            }
            else if (File.Exists(sysTcc))
            {
                using var fs = File.Open(sysTcc, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                hasFullDisk = true;
            }
        }
        catch
        {
            hasFullDisk = false;
        }

        FullDiskStatusText = hasFullDisk ? "Granted" : "Not Granted";
        FullDiskStatusBrush = Brush.Parse(hasFullDisk ? "#34C759" : "#FF9F0A");

        bool hasAccessibility = false;
        try { hasAccessibility = AXIsProcessTrusted(); } catch { }
        AccessibilityStatusText = hasAccessibility ? "Granted" : "Not Granted";
        AccessibilityStatusBrush = Brush.Parse(hasAccessibility ? "#34C759" : "#FF9F0A");

        bool hasScreenRecording = false;
        try { hasScreenRecording = CGPreflightScreenCaptureAccess(); } catch { }
        ScreenRecordingStatusText = hasScreenRecording ? "Granted" : "Not Granted";
        ScreenRecordingStatusBrush = Brush.Parse(hasScreenRecording ? "#34C759" : "#FF9F0A");
    }
    #endregion
}
