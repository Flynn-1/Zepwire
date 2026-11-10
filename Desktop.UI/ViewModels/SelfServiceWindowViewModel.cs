using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.Shared.Reactive;
using Zepwire.Desktop.Shared.Services;

namespace Zepwire.Desktop.UI.ViewModels;

/// <summary>
/// Model representing an individual application item within the Self Service portal.
/// </summary>
public class SelfServiceAppItem : ObservableObject
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string LastUpdated { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string SoftwareName { get; set; } = string.Empty;
    public string InstallLocation { get; set; } = string.Empty;

    public string StatusText
    {
        get => Get<string>("Idle") ?? "Idle";
        set => Set(value);
    }

    public double Progress
    {
        get => Get<double>(0);
        set => Set(value);
    }

    public bool IsDownloading
    {
        get => Get<bool>(false);
        set => Set(value);
    }

    public bool IsEnabled
    {
        get => Get<bool>(true);
        set => Set(value);
    }

    public string IconBg { get; set; } = "#F3F4F6";
    public string IconData { get; set; } = "M4,6 H20 V18 H4 Z M9,10 L15,10 M9,14 L12,14";
    public string IconFill { get; set; } = "#4B5563";

    public bool IsInstalled =>
        string.Equals(StatusText, "Installed", StringComparison.OrdinalIgnoreCase);

    public bool IsUpdateAvailable =>
        string.Equals(StatusText, "Update Available", StringComparison.OrdinalIgnoreCase);
}

public interface ISelfServiceWindowViewModel : IBrandedViewModelBase
{
    ObservableCollection<SelfServiceAppItem> Apps { get; }
    ObservableCollection<SelfServiceAppItem> FilteredApps { get; }
    string SearchText { get; set; }
    string ActiveTab { get; set; }
    bool IsAllTabSelected { get; set; }
    bool IsInstalledTabSelected { get; set; }
    bool IsUpdatesTabSelected { get; set; }
    bool IsApprovedTabSelected { get; set; }
    string AllAppsText { get; }
    string InstalledAppsText { get; }
    string UpdatesAvailableText { get; }
    bool IsEmpty { get; }
    string LastUpdated { get; set; }
    bool IsLoading { get; set; }
    string StatusFilter { get; set; }
    ICommand SelectTabCommand { get; }
    AsyncRelayCommand RefreshCommand { get; }
    AsyncRelayCommand<SelfServiceAppItem> InstallAppCommand { get; }
    AsyncRelayCommand<SelfServiceAppItem> UninstallAppCommand { get; }
    void RefreshFilteredList();
}

/// <summary>
/// ME-2 · ViewModel for SelfServiceWindow.
/// Extracts state, filtering, counters, and application actions from the code-behind God-Class.
/// </summary>
public class SelfServiceWindowViewModel : BrandedViewModelBase, ISelfServiceWindowViewModel
{
    public ObservableCollection<SelfServiceAppItem> Apps { get; } = new();
    public ObservableCollection<SelfServiceAppItem> FilteredApps { get; } = new();

    public SelfServiceWindowViewModel(
        IBrandingProvider brandingProvider,
        IUiDispatcher dispatcher,
        ILogger<BrandedViewModelBase> logger)
        : base(brandingProvider, dispatcher, logger)
    {
        SelectTabCommand = new RelayCommand<string>(tab =>
        {
            if (!string.IsNullOrEmpty(tab))
            {
                ActiveTab = tab;
            }
        });

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        InstallAppCommand = new AsyncRelayCommand<SelfServiceAppItem>(InstallAppAsync);
        UninstallAppCommand = new AsyncRelayCommand<SelfServiceAppItem>(UninstallAppAsync);

        RefreshFilteredList();
    }

    public string SearchText
    {
        get => Get<string>("") ?? "";
        set
        {
            Set(value);
            RefreshFilteredList();
        }
    }

    public string ActiveTab
    {
        get => Get<string>("All") ?? "All";
        set
        {
            Set(value);
            RefreshFilteredList();
            NotifyPropertyChanged(nameof(IsAllTabSelected));
            NotifyPropertyChanged(nameof(IsInstalledTabSelected));
            NotifyPropertyChanged(nameof(IsUpdatesTabSelected));
            NotifyPropertyChanged(nameof(IsApprovedTabSelected));
        }
    }

    public bool IsAllTabSelected
    {
        get => ActiveTab == "All";
        set { if (value) ActiveTab = "All"; }
    }

    public bool IsInstalledTabSelected
    {
        get => ActiveTab == "Installed";
        set { if (value) ActiveTab = "Installed"; }
    }

    public bool IsUpdatesTabSelected
    {
        get => ActiveTab == "Updates";
        set { if (value) ActiveTab = "Updates"; }
    }

    public bool IsApprovedTabSelected
    {
        get => ActiveTab == "Approved";
        set { if (value) ActiveTab = "Approved"; }
    }

    public string AllAppsText => $"All Apps ({Apps.Count})";

    public string InstalledAppsText =>
        $"Installed ({Apps.Count(a => a.IsInstalled)})";

    public string UpdatesAvailableText =>
        $"Updates Available ({Apps.Count(a => a.IsUpdateAvailable)})";

    public bool IsEmpty => FilteredApps.Count == 0;

    public string LastUpdated
    {
        get => Get<string>("Never") ?? "Never";
        set => Set(value);
    }

    public bool IsLoading
    {
        get => Get<bool>(false);
        set => Set(value);
    }

    public string StatusFilter
    {
        get => Get<string>("All") ?? "All";
        set
        {
            Set(value);
            RefreshFilteredList();
        }
    }

    public ICommand SelectTabCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand<SelfServiceAppItem> InstallAppCommand { get; }
    public AsyncRelayCommand<SelfServiceAppItem> UninstallAppCommand { get; }

    public void RefreshFilteredList()
    {
        var query = Apps.AsEnumerable();

        // 1. Tab filter
        if (ActiveTab == "Installed")
        {
            query = query.Where(a => a.IsInstalled);
        }
        else if (ActiveTab == "Updates")
        {
            query = query.Where(a => a.IsUpdateAvailable);
        }
        else if (ActiveTab == "Approved")
        {
            query = query.Where(a => a.Category.Equals("Approved", StringComparison.OrdinalIgnoreCase));
        }

        // 2. Search text filter
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            query = query.Where(a =>
                (a.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (a.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (a.Category?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        FilteredApps.Clear();
        foreach (var item in query)
        {
            FilteredApps.Add(item);
        }

        NotifyPropertyChanged(nameof(AllAppsText));
        NotifyPropertyChanged(nameof(InstalledAppsText));
        NotifyPropertyChanged(nameof(UpdatesAvailableText));
        NotifyPropertyChanged(nameof(IsEmpty));
    }

    public virtual async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            await Task.Delay(100); // Base stub implementation for incremental refactoring
            LastUpdated = DateTime.Now.ToString("g");
            RefreshFilteredList();
        }
        finally
        {
            IsLoading = false;
        }
    }

    public virtual async Task InstallAppAsync(SelfServiceAppItem? app)
    {
        if (app == null) return;
        app.StatusText = "Installing...";
        app.IsDownloading = true;
        await Task.CompletedTask;
    }

    public virtual async Task UninstallAppAsync(SelfServiceAppItem? app)
    {
        if (app == null) return;
        app.StatusText = "Uninstalling...";
        await Task.CompletedTask;
    }
}
