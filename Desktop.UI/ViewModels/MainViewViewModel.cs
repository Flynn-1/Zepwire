using Avalonia.Controls;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Shared.Models;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.Shared.Reactive;
using Microsoft.Extensions.DependencyInjection;
using Zepwire.Desktop.UI.Controls.Dialogs;

namespace Zepwire.Desktop.UI.ViewModels;

public interface IMainViewViewModel : IBrandedViewModelBase
{
    AsyncRelayCommand ChangeServerCommand { get; }
    AsyncRelayCommand CopyLinkCommand { get; }
    double CopyMessageOpacity { get; set; }
    string Host { get; set; }
    bool IsCopyMessageVisible { get; set; }
    ICommand OpenOptionsMenu { get; }
    AsyncRelayCommand RemoveViewersCommand { get; }
    IList<IViewer> SelectedViewers { get; }
    string StatusMessage { get; set; }
    ObservableCollection<IViewer> Viewers { get; }
    Task ChangeServer();
    Task CopyLink();
    Task GetSessionID();
    Task Init();
    Task PromptForHostName();
    Task RemoveViewers();
}

public class MainViewViewModel : BrandedViewModelBase, IMainViewViewModel
{
    private readonly IAppState _appState;
    private readonly IDesktopEnvironment _environment;
    private readonly IDialogProvider _dialogProvider;
    private readonly IDesktopHubConnection _hubConnection;
    private readonly IServiceProvider _serviceProvider;
    private readonly IViewModelFactory _viewModelFactory;
    private IList<IViewer> _selectedViewers = new List<IViewer>();

    public MainViewViewModel(
      IBrandingProvider brandingProvider,
      IUiDispatcher dispatcher,
      IAppState appState,
      IDesktopHubConnection hubConnection,
      IServiceProvider serviceProvider,
      IViewModelFactory viewModelFactory,
      IDesktopEnvironment environmentHelper,
      IDialogProvider dialogProvider,
      ILogger<MainViewViewModel> logger)
      : base(brandingProvider, dispatcher, logger)
    {
        _appState = appState;
        _hubConnection = hubConnection;
        _serviceProvider = serviceProvider;
        _viewModelFactory = viewModelFactory;
        _environment = environmentHelper;
        _dialogProvider = dialogProvider;

        _appState.ViewerRemoved += ViewerRemoved;
        _appState.ViewerAdded += ViewerAdded;
        _appState.ScreenCastRequested += ScreenCastRequested;

        Host = appState.Host;
        ChangeServerCommand = new AsyncRelayCommand(ChangeServer);
        CopyLinkCommand = new AsyncRelayCommand(CopyLink);
        RemoveViewersCommand = new AsyncRelayCommand(RemoveViewers, CanRemoveViewers);
    }

    public AsyncRelayCommand ChangeServerCommand { get; }

    public AsyncRelayCommand CopyLinkCommand { get; }

    public double CopyMessageOpacity
    {
        get => Get<double>();
        set => Set(value);
    }

    public string Host
    {
        get => Get<string>() ?? string.Empty;
        set => Set(value);
    }

    public bool IsCopyMessageVisible
    {
        get => Get<bool>();
        set => Set(value);
    }

    public ICommand OpenOptionsMenu { get; } = new RelayCommand<Button>(button =>
    {
        button?.ContextMenu?.Open(button);
    });

    public AsyncRelayCommand RemoveViewersCommand { get; }

    public IList<IViewer> SelectedViewers
    {
        get => _selectedViewers;
        set
        {
            _selectedViewers = value ?? new List<IViewer>();
            NotifyPropertyChanged();
            RemoveViewersCommand.NotifyCanExecuteChanged();
        }
    }

    public string StatusMessage
    {
        get => Get<string>() ?? string.Empty;
        set => Set(value);
    }

    public ObservableCollection<IViewer> Viewers { get; } = new();

    public async Task ChangeServer()
    {
        await PromptForHostName();
        await Init();
    }

    public async Task CopyLink()
    {
        if (_dispatcher?.Clipboard is null)
        {
            return;
        }

        await _dispatcher.Clipboard.SetTextAsync($"{Host}/Viewer?sessionId={StatusMessage.Replace(" ", "")}");

        CopyMessageOpacity = 1;
        IsCopyMessageVisible = true;
        await Task.Delay(1000);
        while (CopyMessageOpacity > 0)
        {
            CopyMessageOpacity -= .05;
            await Task.Delay(25);
        }
        IsCopyMessageVisible = false;
    }

    public async Task GetSessionID()
    {
        var sessionId = await _hubConnection.GetSessionID();
        await _hubConnection.SendAttendedSessionInfo(Environment.MachineName);

        var formattedSessionID = "";
        for (var i = 0; i < sessionId.Length; i += 3)
        {
            formattedSessionID += $"{sessionId.Substring(i, 3)} ";
        }

        await _dispatcher.InvokeAsync(() =>
        {
            StatusMessage = formattedSessionID.Trim();
        });
    }

    public async Task Init()
    {
        StatusMessage = "Initializing...";

        await InstallDependencies();

        StatusMessage = "Retrieving...";

        while (string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(_appState.OrganizationId))
        {
            if (string.IsNullOrWhiteSpace(Host))
            {
                Host = "http://localhost:5000";
            }
            await PromptForHostName();
        }

        _appState.Host = Host;
        _appState.Mode = Shared.Enums.AppMode.Attended;

        try
        {
            var result = await _hubConnection.Connect(TimeSpan.FromSeconds(10), _dispatcher.ApplicationExitingToken);

            if (result && _hubConnection.Connection is not null)
            {
                _hubConnection.Connection.Closed += async (ex) =>
                {
                    await _dispatcher.InvokeAsync(() =>
                    {
                        Viewers.Clear();
                        StatusMessage = "Disconnected";
                    });
                };

                _hubConnection.Connection.Reconnecting += async (ex) =>
                {
                    await _dispatcher.InvokeAsync(() =>
                    {
                        Viewers.Clear();
                        StatusMessage = "Reconnecting";
                    });
                };

                _hubConnection.Connection.Reconnected += async (id) =>
                {
                    await GetSessionID();
                };

            }

            await GetSessionID();

            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during initialization.");
        }

        // If we got here, something went wrong.
        StatusMessage = "Failed";
        await _dialogProvider.Show("Failed to connect to server.", "Connection Failed", MessageBoxType.OK);
    }

    public async Task PromptForHostName()
    {
        var viewModel = _viewModelFactory.CreateHostNamePromptViewModel();
        var prompt = new HostNamePrompt()
        {
            DataContext = viewModel
        };

        if (!string.IsNullOrWhiteSpace(Host))
        {
            viewModel.Host = Host;
        }
        if (!string.IsNullOrWhiteSpace(_appState.OrganizationId))
        {
            viewModel.OrganizationId = _appState.OrganizationId;
        }

        await _dispatcher.ShowDialog(prompt);

        var resultHost = prompt.ViewModel?.Host?.Trim()?.TrimEnd('/');
        var resultOrg = prompt.ViewModel?.OrganizationId?.Trim();

        if (string.IsNullOrWhiteSpace(resultHost) || 
            !Uri.TryCreate(resultHost, UriKind.Absolute, out var serverUri) ||
            (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
        {
            _logger.LogWarning("Server URL is not valid.");
            await _dialogProvider.Show("Server URL must be a valid Uri (e.g. https://example.com).", "Invalid Server URL", MessageBoxType.OK);
            return;
        }

#if !DEBUG
        if (serverUri.Scheme == Uri.UriSchemeHttp && !serverUri.IsLoopback)
        {
            _logger.LogWarning("Insecure http:// server URL is not allowed in Release builds for non-localhost hosts.");
            await _dialogProvider.Show("HTTPS is required for non-localhost server URLs.", "Insecure Server URL", MessageBoxType.OK);
            return;
        }
#endif

        if (string.IsNullOrWhiteSpace(resultOrg))
        {
            _logger.LogWarning("Organization ID is not valid.");
            await _dialogProvider.Show("Organization ID is required.", "Invalid Organization ID", MessageBoxType.OK);
            return;
        }

        Host = resultHost;
        _appState.Host = resultHost;
        _appState.OrganizationId = resultOrg;

        // Persist back to ConnectionInfo.json
        try
        {
            var exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var dir = Path.GetDirectoryName(exePath);
            var configPath = string.IsNullOrWhiteSpace(dir) ? "ConnectionInfo.json" : Path.Combine(dir, "ConnectionInfo.json");
            
            var deviceId = Guid.NewGuid().ToString();
            if (File.Exists(configPath))
            {
                try
                {
                    var json = File.ReadAllText(configPath);
                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("DeviceID", out var devProp))
                    {
                        var existingId = devProp.GetString();
                        if (!string.IsNullOrEmpty(existingId))
                        {
                            deviceId = existingId;
                        }
                    }
                }
                catch {}
            }

            var connJson = "{\n  \"DeviceID\": \"" + deviceId + "\",\n  \"Host\": \"" + resultHost + "\",\n  \"OrganizationID\": \"" + resultOrg + "\"\n}";
            File.WriteAllText(configPath, connJson);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write connection config to file.");
        }

        // Persist to Registry if on Windows
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };
                foreach (var view in views)
                {
                    try
                    {
                        using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view);
                        using var key = baseKey.OpenSubKey(@"Software\Zepwire", true) ?? baseKey.CreateSubKey(@"Software\Zepwire", true);
                        if (key != null)
                        {
                            key.SetValue("HostUrl", resultHost);
                            key.SetValue("OrgId", resultOrg);
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to write connection config to registry.");
            }
        }
    }

    public async Task RemoveViewers()
    {
        if (!SelectedViewers.Any())
        {
            return;
        }

        foreach (var viewer in SelectedViewers)
        {
            await _hubConnection.DisconnectViewer(viewer, true);
        }
    }

    private bool CanRemoveViewers()
    {
        return SelectedViewers.Any() == true;
    }

    private async Task InstallDependencies()
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var elevator = File.Exists("/usr/bin/pkexec") ? "/usr/bin/pkexec" : "/usr/bin/sudo";
                var psi = new ProcessStartInfo
                {
                    FileName = elevator,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("/usr/bin/apt-get");
                psi.ArgumentList.Add("-y");
                psi.ArgumentList.Add("install");
                psi.ArgumentList.Add("libx11-dev");
                psi.ArgumentList.Add("libxrandr-dev");
                psi.ArgumentList.Add("libc6-dev");
                psi.ArgumentList.Add("libxtst-dev");
                psi.ArgumentList.Add("xclip");

                await Task.Run(() => Process.Start(psi)?.WaitForExit());
            }
            catch
            {
                _logger.LogError("Failed to install dependencies.");
            }
        }


    }

    private async void ScreenCastRequested(object? sender, ScreenCastRequest screenCastRequest)
    {
        var result = await _dialogProvider.Show(
            $"You've received a connection request from {screenCastRequest.RequesterName}.  Accept?",
            "Connection Request",
            MessageBoxType.YesNo);

        if (result == MessageBoxResult.Yes)
        {
            _hubConnection.AuthorizeViewer(screenCastRequest.ViewerId);
            using var screenCaster = _serviceProvider.GetRequiredService<IScreenCaster>();
            await screenCaster.BeginScreenCasting(screenCastRequest);
        }
        else
        {
            await _hubConnection.SendConnectionRequestDenied(screenCastRequest.ViewerId);
        }
    }

    private async void ViewerAdded(object? sender, IViewer viewer)
    {
        await _dispatcher.InvokeAsync(() =>
        {
            Viewers.Add(viewer);
        });
    }

    private async void ViewerRemoved(object? sender, string viewerID)
    {
        await _dispatcher.InvokeAsync(() =>
        {
            var viewer = Viewers.FirstOrDefault(x => x.ViewerConnectionId == viewerID);
            if (viewer != null)
            {
                Viewers.Remove(viewer);
            }
        });
    }
}
