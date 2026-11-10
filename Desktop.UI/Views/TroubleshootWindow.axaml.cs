using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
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
    private string _diagnosticResult = "Ready";
    private IBrush _diagnosticColor = Brush.Parse("#64748B");
    private string _exportStatus = "";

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
        set { _exportStatus = value; RaisePropertyChanged(nameof(ExportStatus)); }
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

        try
        {
            var config = SelfServiceWindow.GetServerConfig();
            ServerUrl = config.Host;
            DeviceId = string.IsNullOrEmpty(config.DeviceId) ? "Local Agent Mode" : config.DeviceId;
        }
        catch
        {
            ServerUrl = "http://localhost:5000";
            DeviceId = "Local Agent Mode";
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OpenLogsFolder_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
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
        DiagnosticColor = Brush.Parse("#3B82F6");

        Task.Run(async () =>
        {
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var response = await client.GetAsync($"{ServerUrl}/api/Branding");

                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (response.IsSuccessStatusCode)
                    {
                        DiagnosticResult = "Success: Connected to server!";
                        DiagnosticColor = Brush.Parse("#10B981");
                    }
                    else
                    {
                        DiagnosticResult = $"Failed: Server returned {response.StatusCode}";
                        DiagnosticColor = Brush.Parse("#EF4444");
                    }
                });
            }
            catch (Exception ex)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    DiagnosticResult = $"Unreachable: {ex.Message}";
                    DiagnosticColor = Brush.Parse("#EF4444");
                });
            }
        });
    }
}
