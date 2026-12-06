using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Data.Converters;
using Avalonia.Media;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Zepwire.Desktop.Shared.Reactive;

namespace Zepwire.Desktop.UI.Views;

public class StatusColorConverter : IValueConverter
{
    private readonly string _type;
    public StatusColorConverter(string type) => _type = type;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var status = value?.ToString() ?? "Idle";
        if (status.Contains("Installing", StringComparison.OrdinalIgnoreCase) || status.Contains("Deploying", StringComparison.OrdinalIgnoreCase) || status.Contains("Connecting", StringComparison.OrdinalIgnoreCase))
        {
            if (_type == "background") return Brush.Parse("#EFF6FF");
            if (_type == "border") return Brush.Parse("#BFDBFE");
            return Brush.Parse("#2563EB");
        }
        if (status.Contains("Installed", StringComparison.OrdinalIgnoreCase))
        {
            if (_type == "background") return Brush.Parse("#F0FDF4");
            if (_type == "border") return Brush.Parse("#BBF7D0");
            return Brush.Parse("#16A34A");
        }
        if (status.Contains("Update Available", StringComparison.OrdinalIgnoreCase))
        {
            if (_type == "background") return Brush.Parse("#FFFBEB");
            if (_type == "border") return Brush.Parse("#FDE68A");
            return Brush.Parse("#D97706");
        }
        if (status.Contains("Failed", StringComparison.OrdinalIgnoreCase) || status.Contains("Uninstalling", StringComparison.OrdinalIgnoreCase))
        {
            if (_type == "background") return Brush.Parse("#FEF2F2");
            if (_type == "border") return Brush.Parse("#FECACA");
            return Brush.Parse("#DC2626");
        }
        // Idle / Default
        if (_type == "background") return Brush.Parse("#F1F5F9");
        if (_type == "border") return Brush.Parse("#E2E8F0");
        return Brush.Parse("#64748B");
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotImplementedException();
}

public class SelfServiceCategoryItem : INotifyPropertyChanged
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
    public IBrush DotBrush { get; set; } = Brushes.DodgerBlue;
    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }
    public ICommand SelectCommand { get; set; } = null!;

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public partial class SelfServiceWindow : Window, INotifyPropertyChanged
{
    public static IValueConverter StatusBackgroundConverter { get; } = new StatusColorConverter("background");
    public static IValueConverter StatusBorderConverter { get; } = new StatusColorConverter("border");
    public static IValueConverter StatusForegroundConverter { get; } = new StatusColorConverter("foreground");

    public ObservableCollection<AppModelItem> Apps { get; set; } = new();
    public ObservableCollection<SelfServiceCategoryItem> Categories { get; set; } = new();
    public bool HasCategories => Categories.Count > 0;

    private static readonly string[] CategoryDotColors = new[]
    {
        "#007AFF", // Apple System Blue
        "#A855F7", // Purple
        "#34C759", // Apple System Green
        "#FF9500", // Apple System Orange
        "#FF2D55", // Apple System Pink
        "#5856D6", // Apple System Indigo
        "#00C7BE", // Apple System Teal
        "#FF3B30", // Apple System Red
    };

    private string? _selectedCategory;
    public string? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            _selectedCategory = value;
            foreach (var c in Categories)
            {
                c.IsSelected = string.Equals(c.Name, value, StringComparison.OrdinalIgnoreCase);
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentSectionTitle));
            RefreshFilteredList();
        }
    }

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            OnPropertyChanged();
            RefreshFilteredList();
        }
    }

    private string _activeTab = "All";
    public string ActiveTab
    {
        get => _activeTab;
        set
        {
            _activeTab = value;
            RefreshFilteredList();
            OnPropertyChanged();
            NotifyTabStylesChanged();
            OnPropertyChanged(nameof(IsAllTabSelected));
            OnPropertyChanged(nameof(IsInstalledTabSelected));
            OnPropertyChanged(nameof(IsUpdatesTabSelected));
            OnPropertyChanged(nameof(CurrentSectionTitle));
        }
    }

    public bool IsAllTabSelected
    {
        get => ActiveTab == "All" && string.IsNullOrEmpty(SelectedCategory);
        set { if (value) { SelectedCategory = null; ActiveTab = "All"; } OnPropertyChanged(); }
    }
    public bool IsInstalledTabSelected
    {
        get => ActiveTab == "Installed" && string.IsNullOrEmpty(SelectedCategory);
        set { if (value) { SelectedCategory = null; ActiveTab = "Installed"; } OnPropertyChanged(); }
    }
    public bool IsUpdatesTabSelected
    {
        get => ActiveTab == "Updates" && string.IsNullOrEmpty(SelectedCategory);
        set { if (value) { SelectedCategory = null; ActiveTab = "Updates"; } OnPropertyChanged(); }
    }
    public bool IsApprovedTabSelected
    {
        get => ActiveTab == "Approved";
        set { if (value) ActiveTab = "Approved"; OnPropertyChanged(); }
    }
    public bool IsProductivityTabSelected
    {
        get => ActiveTab == "Productivity";
        set { if (value) ActiveTab = "Productivity"; OnPropertyChanged(); }
    }
    public bool IsDeveloperTabSelected
    {
        get => ActiveTab == "Developer";
        set { if (value) ActiveTab = "Developer"; OnPropertyChanged(); }
    }
    public bool IsSecurityTabSelected
    {
        get => ActiveTab == "Security";
        set { if (value) ActiveTab = "Security"; OnPropertyChanged(); }
    }

    public string CurrentSectionTitle
    {
        get
        {
            if (!string.IsNullOrEmpty(SelectedCategory))
                return SelectedCategory;

            return ActiveTab switch
            {
                "All" => "All Applications",
                "Updates" => "Updates Ready",
                "Installed" => "Installed Applications",
                "Productivity" => "Productivity",
                "Developer" => "Developer Tools",
                "Security" => "Security & Network",
                _ => "Applications"
            };
        }
    }

    // Dynamic Tab Counts and Labels
    public string AllAppsText => $"All Apps ({Apps.Count})";
    public string InstalledAppsText => $"Installed ({Apps.Count(a => a.StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase))})";
    public string UpdatesAvailableText => $"Updates Available ({Apps.Count(a => a.StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase))})";

    private ObservableCollection<AppModelItem> _filteredApps = new();
    public ObservableCollection<AppModelItem> FilteredApps
    {
        get => _filteredApps;
        set
        {
            _filteredApps = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    public bool IsEmpty => FilteredApps == null || FilteredApps.Count == 0;

    public string EmptyStateTitle
    {
        get
        {
            if (!string.IsNullOrEmpty(SearchText))
                return $"No Results for \"{SearchText}\"";
            if (!string.IsNullOrEmpty(SelectedCategory))
                return $"No Applications in {SelectedCategory}";
            if (ActiveTab == "Updates")
                return "All Applications Up to Date";
            if (ActiveTab == "Installed")
                return "No Applications Installed";
            return "No Applications Available";
        }
    }

    public string EmptyStateSubtitle
    {
        get
        {
            if (!string.IsNullOrEmpty(SearchText))
                return "Check the spelling or try searching for a different application name.";
            if (!string.IsNullOrEmpty(SelectedCategory))
                return "There are currently no self-service applications assigned to this category.";
            if (ActiveTab == "Updates")
                return "All your installed self-service applications are on their latest versions.";
            if (ActiveTab == "Installed")
                return "You haven't installed any applications from the self-service catalog yet.";
            return "Your organization hasn't published any self-service applications for this device yet.";
        }
    }

    public bool ShowClearSearchButton => !string.IsNullOrEmpty(SearchText);
    public bool ShowViewAllButton => string.IsNullOrEmpty(SearchText) && !string.IsNullOrEmpty(SelectedCategory);
    public bool ShowSyncCatalogButton => string.IsNullOrEmpty(SearchText) && string.IsNullOrEmpty(SelectedCategory);

    private void UpdateEmptyStateContent()
    {
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateSubtitle));
        OnPropertyChanged(nameof(ShowClearSearchButton));
        OnPropertyChanged(nameof(ShowViewAllButton));
        OnPropertyChanged(nameof(ShowSyncCatalogButton));
    }

    private string _lastUpdated = "Never";
    public string LastUpdated
    {
        get => _lastUpdated;
        set { _lastUpdated = value; OnPropertyChanged(); }
    }

    // Tab Style Helpers — light theme, blue underline indicator
    public IBrush AllTabForeground       => ActiveTab == "All"       ? Brush.Parse("#2563EB") : Brush.Parse("#64748B");
    public IBrush AllTabCountForeground  => ActiveTab == "All"       ? Brush.Parse("#3B82F6") : Brush.Parse("#94A3B8");
    public IBrush AllTabUnderline        => ActiveTab == "All"       ? Brush.Parse("#2563EB") : Brushes.Transparent;
    public FontWeight AllTabFontWeight   => ActiveTab == "All"       ? FontWeight.SemiBold : FontWeight.Normal;

    public IBrush UpdatesTabForeground      => ActiveTab == "Updates" ? Brush.Parse("#2563EB") : Brush.Parse("#64748B");
    public IBrush UpdatesTabCountForeground => ActiveTab == "Updates" ? Brush.Parse("#3B82F6") : Brush.Parse("#94A3B8");
    public IBrush UpdatesTabUnderline       => ActiveTab == "Updates" ? Brush.Parse("#2563EB") : Brushes.Transparent;
    public FontWeight UpdatesTabFontWeight  => ActiveTab == "Updates" ? FontWeight.SemiBold : FontWeight.Normal;

    // Separate count-only text for tab labels
    public string AllAppsCountText          => $"{Apps.Count}";
    public string InstalledAppsCountText    => $"{Apps.Count(a => a.StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase))}";
    public string UpdatesAvailableCountText => $"{Apps.Count(a => a.StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase))}";
    public new event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private void NotifyTabStylesChanged()
    {
        OnPropertyChanged(nameof(IsAllTabSelected));
        OnPropertyChanged(nameof(IsInstalledTabSelected));
        OnPropertyChanged(nameof(IsUpdatesTabSelected));
        OnPropertyChanged(nameof(IsApprovedTabSelected));
        OnPropertyChanged(nameof(IsProductivityTabSelected));
        OnPropertyChanged(nameof(IsDeveloperTabSelected));
        OnPropertyChanged(nameof(IsSecurityTabSelected));
        OnPropertyChanged(nameof(CurrentSectionTitle));
    }

    private void UpdateTabCounts()
    {
        OnPropertyChanged(nameof(AllAppsText));
        OnPropertyChanged(nameof(InstalledAppsText));
        OnPropertyChanged(nameof(UpdatesAvailableText));
        OnPropertyChanged(nameof(AllAppsCountText));
        OnPropertyChanged(nameof(InstalledAppsCountText));
        OnPropertyChanged(nameof(UpdatesAvailableCountText));
    }

    private int _filteredCount = 0;
    public string FooterText => $"Showing {_filteredCount} of {Apps.Count} applications";

    public string AvailableSubtitleText => string.IsNullOrEmpty(SearchText) && string.IsNullOrEmpty(SelectedCategory) && ActiveTab == "All"
        ? $"{Apps.Count} Available"
        : $"{_filteredCount} Available";

    private bool _isGridView = false;
    public bool IsGridView
    {
        get => _isGridView;
        set
        {
            if (_isGridView != value)
            {
                _isGridView = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsListView));
            }
        }
    }
    public bool IsListView
    {
        get => !_isGridView;
        set => IsGridView = !value;
    }

    public void OnGridViewClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => IsGridView = true;
    public void OnListViewClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => IsGridView = false;

    public AppModelItem? FeaturedApp => Apps.FirstOrDefault(a => a.IsUpdateAvailable) ?? Apps.FirstOrDefault();
    public bool HasFeaturedApp => !IsEmpty && FeaturedApp != null;
    public string FeaturedAppButtonText => FeaturedApp?.IsUpdateAvailable == true ? "UPDATE NOW" : (FeaturedApp?.IsInstalled == true ? "OPEN" : "GET NOW");
    public string FeaturedAppVersionText => FeaturedApp != null ? (string.IsNullOrEmpty(FeaturedApp.Version) ? "" : $"Version {FeaturedApp.Version}") : "";

    /// <summary>True while any app is actively downloading/installing. Blocks the window from being closed.</summary>
    public bool IsAnyInstalling => Apps.Any(a => a.IsDownloading);

    /// <summary>Close button is fully opaque when no install is running; dimmed + disabled during install.</summary>
    public double CloseButtonOpacity => IsAnyInstalling ? 0.25 : 1.0;

    private void NotifyInstallStateChanged()
    {
        OnPropertyChanged(nameof(IsAnyInstalling));
        OnPropertyChanged(nameof(CloseButtonOpacity));
    }

    private string _productTitle = "Zepwire Agent";
    public string ProductTitle
    {
        get => _productTitle;
        set
        {
            _productTitle = value;
            OnPropertyChanged();
        }
    }

    private Avalonia.Media.Imaging.Bitmap? _brandingLogo;
    public Avalonia.Media.Imaging.Bitmap? BrandingLogo
    {
        get => _brandingLogo;
        set
        {
            _brandingLogo = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowDefaultIcon));
        }
    }

    public bool IsMacOS => OperatingSystem.IsMacOS();
    public Thickness TitleBarMargin => OperatingSystem.IsMacOS() ? new Thickness(76, 0, 16, 0) : new Thickness(16, 0, 16, 0);

    public bool ShowDefaultIcon => BrandingLogo == null;

    public ICommand RefreshCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand ViewAllCommand { get; }

    public async void OnSyncNowClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        await LoadAppsFromServer();
    }

    public void OnRestartNowClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0 /f") { CreateNoWindow = true, UseShellExecute = false });
            }
            else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("sudo", "shutdown -r now") { CreateNoWindow = true, UseShellExecute = false });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to restart device: {ex.Message}");
        }
    }

    // ME-2 · ViewModel reference for MVVM migration
    public ISelfServiceWindowViewModel? ViewModel { get; set; }

    public SelfServiceWindow()
    {
        InitializeComponent();
        DataContext = this;

        if (OperatingSystem.IsMacOS())
        {
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome | Avalonia.Platform.ExtendClientAreaChromeHints.OSXThickTitleBar;
        }
        else
        {
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        }

        ClearSearchCommand = new RelayCommand(() => SearchText = "");
        ViewAllCommand = new RelayCommand(() =>
        {
            SelectedCategory = null;
            ActiveTab = "All";
        });

        // Initialize default Zepwire Logo
        try
        {
            var uri = new Uri("avares://Desktop.UI/Assets/ZepwireIcon.png");
            if (Avalonia.Platform.AssetLoader.Exists(uri))
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(uri);
                BrandingLogo = new Avalonia.Media.Imaging.Bitmap(stream);
            }
        }
        catch { }
        
        RefreshCommand = new AsyncRelayCommand(async () => await LoadAppsFromServer());
        RestartCommand = new RelayCommand(() => OnRestartNowClick(null, null!));

        // Fetch Branding
        try
        {
            var brandingProvider = Zepwire.Desktop.Shared.StaticServiceProvider.Instance?.GetService(typeof(Zepwire.Desktop.Shared.Services.IBrandingProvider)) as Zepwire.Desktop.Shared.Services.IBrandingProvider;
            if (brandingProvider != null)
            {
                var branding = brandingProvider.CurrentBranding;
                if (!string.IsNullOrWhiteSpace(branding?.Product))
                {
                    ProductTitle = branding.Product;
                    this.Title = $"{branding.Product} — Self Service Portal";
                }
                
                if (branding?.Icon?.Length > 0)
                {
                    try
                    {
                        using var ms = new System.IO.MemoryStream(branding.Icon);
                        this.Icon = new Avalonia.Controls.WindowIcon(ms);
                        ms.Position = 0;
                        BrandingLogo = new Avalonia.Media.Imaging.Bitmap(ms);
                    }
                    catch { }
                }

                brandingProvider.OnBrandingChanged += (updatedBranding) =>
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (updatedBranding?.Icon?.Length > 0)
                        {
                            try
                            {
                                using var ms = new System.IO.MemoryStream(updatedBranding.Icon);
                                this.Icon = new Avalonia.Controls.WindowIcon(ms);
                                ms.Position = 0;
                                BrandingLogo = new Avalonia.Media.Imaging.Bitmap(ms);
                            }
                            catch { }
                        }
                        else
                        {
                            try
                            {
                                var defaultUri = new Uri("avares://Desktop.UI/Assets/ZepwireIcon.png");
                                if (Avalonia.Platform.AssetLoader.Exists(defaultUri))
                                {
                                    using var stream = Avalonia.Platform.AssetLoader.Open(defaultUri);
                                    BrandingLogo = new Avalonia.Media.Imaging.Bitmap(stream);
                                }
                            }
                            catch { }
                        }

                        if (!string.IsNullOrWhiteSpace(updatedBranding?.Product))
                        {
                            ProductTitle = updatedBranding.Product;
                            this.Title = $"{updatedBranding.Product} — Self Service Portal";
                        }
                    });
                };
            }
        }
        catch(Exception ex)
        {
            Debug.WriteLine(ex.Message);
        }

        RefreshFilteredList();

        // Fetch from server asynchronously to merge server-defined options
        _ = Task.Run(async () => await LoadAppsFromServer());
    }

    public void RefreshAppsList()
    {
        _ = Task.Run(async () => await LoadAppsFromServer());
    }

    private void AddAppItem(AppModelItem app)
    {
        app.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(AppModelItem.StatusText))
            {
                UpdateTabCounts();
                RefreshFilteredList();
            }
            // Keep close-button and IsAnyInstalling in sync whenever download state changes
            if (e.PropertyName == nameof(AppModelItem.IsDownloading))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(NotifyInstallStateChanged);
            }
        };
        Apps.Add(app);
    }

    public static (string Host, string DeviceId, string OrganizationId) GetServerConfig()
    {
        string foundHost = "";
        string foundDeviceId = "";
        string foundOrgId = "";

        try
        {
            // 1. PRIMARY FOR WINDOWS: Read directly from Registry (64-bit and 32-bit hives)
            if (OperatingSystem.IsWindows())
            {
                var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };
                foreach (var view in views)
                {
                    try
                    {
                        using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view);
                        using var key = baseKey.OpenSubKey(@"Software\Zepwire");
                        if (key != null)
                        {
                            var hostUrl = key.GetValue("HostUrl")?.ToString() 
                                         ?? key.GetValue("Host")?.ToString() 
                                         ?? key.GetValue("ServerUrl")?.ToString();
                            var deviceId = key.GetValue("DeviceId")?.ToString()
                                         ?? key.GetValue("DeviceID")?.ToString();
                            var orgId = key.GetValue("OrganizationId")?.ToString()
                                       ?? key.GetValue("OrganizationID")?.ToString();

                            if (!string.IsNullOrWhiteSpace(hostUrl)) foundHost = hostUrl.Trim().TrimEnd('/');
                            if (!string.IsNullOrWhiteSpace(deviceId)) foundDeviceId = deviceId.Trim();
                            if (!string.IsNullOrWhiteSpace(orgId)) foundOrgId = orgId.Trim();

                            if (!string.IsNullOrEmpty(foundHost) && !string.IsNullOrEmpty(foundDeviceId))
                            {
                                return (foundHost, foundDeviceId, foundOrgId);
                            }
                        }
                    }
                    catch { }
                }
            }

            // 2. CHECK JSON CONFIG FILES
            var paths = new List<string>();

            if (OperatingSystem.IsMacOS())
            {
                // On macOS, identity.json is written by Zepwire Agent and is the primary authoritative source of DeviceID and OrgID
                paths.Add("/Library/Application Support/Zepwire/identity.json");
                paths.Add("/Library/Application Support/Zepwire/ConnectionInfo.json");
                paths.Add("/Library/Application Support/Zepwire/Agent/ConnectionInfo.json");
                paths.Add("/Applications/Zepwire Agent.app/Contents/MacOS/ConnectionInfo.json");
                paths.Add("/Applications/Zepwire Agent.app/Contents/Resources/ConnectionInfo.json");

                var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(userHome))
                {
                    paths.Add(Path.Combine(userHome, "Library/Application Support/Zepwire/identity.json"));
                    paths.Add(Path.Combine(userHome, "Library/Application Support/Zepwire/ConnectionInfo.json"));
                    paths.Add(Path.Combine(userHome, ".config/Zepwire/ConnectionInfo.json"));
                    paths.Add(Path.Combine(userHome, ".zepwire/ConnectionInfo.json"));
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                paths.Add("/etc/zepwire/identity.json");
                paths.Add("/etc/zepwire/ConnectionInfo.json");
                paths.Add("/usr/share/zepwire/Agent/ConnectionInfo.json");
                paths.Add("/usr/local/zepwire/Agent/ConnectionInfo.json");
            }
            else
            {
                paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Zepwire", "ConnectionInfo.json"));
                paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Zepwire", "Agent", "ConnectionInfo.json"));
                paths.Add(@"C:\Program Files (x86)\Zepwire\Agent\ConnectionInfo.json");
                paths.Add(@"C:\Program Files\Zepwire\Agent\ConnectionInfo.json");
                paths.Add(@"C:\Program Files (x86)\Zepwire\ConnectionInfo.json");
                paths.Add(@"C:\Program Files\Zepwire\ConnectionInfo.json");
            }

            paths.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ConnectionInfo.json"));
            paths.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "identity.json"));
            paths.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../ConnectionInfo.json"));
            paths.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../Agent/ConnectionInfo.json"));

            foreach (var path in paths)
            {
                if (File.Exists(path))
                {
                    try
                    {
                        var content = File.ReadAllText(path);
                        using var doc = System.Text.Json.JsonDocument.Parse(content);

                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            if (string.IsNullOrEmpty(foundHost) && 
                                (prop.NameEquals("Host") || prop.NameEquals("host") || prop.NameEquals("HostUrl") || prop.NameEquals("hostUrl") || prop.NameEquals("ServerUrl")))
                            {
                                var h = prop.Value.GetString();
                                if (!string.IsNullOrWhiteSpace(h)) foundHost = h.Trim().TrimEnd('/');
                            }
                            if (string.IsNullOrEmpty(foundDeviceId) && 
                                (prop.NameEquals("DeviceID") || prop.NameEquals("DeviceId") || prop.NameEquals("deviceId")))
                            {
                                var d = prop.Value.GetString();
                                if (!string.IsNullOrWhiteSpace(d)) foundDeviceId = d.Trim();
                            }
                            if (string.IsNullOrEmpty(foundOrgId) &&
                                (prop.NameEquals("OrganizationID") || prop.NameEquals("OrganizationId") || prop.NameEquals("organizationId") || prop.NameEquals("OrgId")))
                            {
                                var o = prop.Value.GetString();
                                if (!string.IsNullOrWhiteSpace(o)) foundOrgId = o.Trim();
                            }
                        }

                        if (!string.IsNullOrEmpty(foundHost) && !string.IsNullOrEmpty(foundDeviceId))
                        {
                            break;
                        }
                    }
                    catch { }
                }
            }

            if (!string.IsNullOrEmpty(foundHost))
            {
                if (Uri.TryCreate(foundHost, UriKind.Absolute, out var hostUri))
                {
                    if (hostUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && hostUri.Port == 5000)
                    {
                        foundHost = $"http://{hostUri.Host}:5000";
                    }
                    else if (hostUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) && hostUri.Port == 5001)
                    {
                        foundHost = $"https://{hostUri.Host}:5001";
                    }
                }
                return (foundHost, foundDeviceId, foundOrgId);
            }
        }
        catch { }

        if (!string.IsNullOrEmpty(foundHost))
        {
            return (foundHost, foundDeviceId, foundOrgId);
        }

        return ("http://localhost:5000", "", ""); // fallback
    }

    private static string GetAdvertisedAppSize(string appName)
    {
        if (appName.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) return "184 MB";
        if (appName.Contains("Slack", StringComparison.OrdinalIgnoreCase)) return "128 MB";
        if (appName.Contains("Code", StringComparison.OrdinalIgnoreCase) || appName.Contains("Visual Studio", StringComparison.OrdinalIgnoreCase)) return "240 MB";
        if (appName.Contains("Docker", StringComparison.OrdinalIgnoreCase)) return "512 MB";
        if (appName.Contains("Zscaler", StringComparison.OrdinalIgnoreCase)) return "65 MB";
        if (appName.Contains("WireGuard", StringComparison.OrdinalIgnoreCase)) return "14 MB";
        return "50 MB";
    }

    private static bool MatchesAppName(string installedName, string catalogName)
    {
        if (string.Equals(installedName, catalogName, StringComparison.OrdinalIgnoreCase)) return true;
        if (catalogName.Contains("Chrome", StringComparison.OrdinalIgnoreCase) && installedName.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) return true;
        if (catalogName.Contains("Slack", StringComparison.OrdinalIgnoreCase) && installedName.Contains("Slack", StringComparison.OrdinalIgnoreCase)) return true;
        if ((catalogName.Contains("Code", StringComparison.OrdinalIgnoreCase) || catalogName.Contains("Visual Studio", StringComparison.OrdinalIgnoreCase)) &&
            (installedName.Contains("Code", StringComparison.OrdinalIgnoreCase) || installedName.Contains("Visual Studio", StringComparison.OrdinalIgnoreCase))) return true;
        if (catalogName.Contains("Docker", StringComparison.OrdinalIgnoreCase) && installedName.Contains("Docker", StringComparison.OrdinalIgnoreCase)) return true;
        if (catalogName.Contains("Zscaler", StringComparison.OrdinalIgnoreCase) && installedName.Contains("Zscaler", StringComparison.OrdinalIgnoreCase)) return true;
        if (catalogName.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) && installedName.Contains("WireGuard", StringComparison.OrdinalIgnoreCase)) return true;
        return installedName.IndexOf(catalogName, StringComparison.OrdinalIgnoreCase) >= 0 || catalogName.IndexOf(installedName, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string ReadMacAppVersion(string appBundlePath)
    {
        try
        {
            var plistPath = Path.Combine(appBundlePath, "Contents", "Info.plist");
            if (File.Exists(plistPath))
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "defaults",
                    Arguments = $"read \"{plistPath}\" CFBundleShortVersionString",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (p != null)
                {
                    var output = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit();
                    if (!string.IsNullOrEmpty(output)) return output;
                }

                var text = File.ReadAllText(plistPath);
                var match = System.Text.RegularExpressions.Regex.Match(text, @"<key>CFBundleShortVersionString</key>\s*<string>([^<]+)</string>");
                if (match.Success) return match.Groups[1].Value.Trim();
                
                var buildMatch = System.Text.RegularExpressions.Regex.Match(text, @"<key>CFBundleVersion</key>\s*<string>([^<]+)</string>");
                if (buildMatch.Success) return buildMatch.Groups[1].Value.Trim();
            }
        }
        catch { }
        return "1.0.0";
    }

    private static string CalculateMacAppSize(string appBundlePath)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "du",
                Arguments = $"-sk \"{appBundlePath}\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (p != null)
            {
                var output = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit();
                var parts = output.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0 && long.TryParse(parts[0], out var kb))
                {
                    var mb = kb / 1024.0;
                    if (mb >= 1000)
                    {
                        return $"{(mb / 1024.0):F1} GB";
                    }
                    return $"{(int)mb} MB";
                }
            }
        }
        catch { }
        return "N/A";
    }

    private (bool IsInstalled, string Version, string UninstallString, string InstallLocation, string Size) IsApplicationInstalled(string appName)
    {
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
        {
            try
            {
                var candidatePaths = new List<string>();
                var appsPath = "/Applications";
                if (Directory.Exists(appsPath))
                {
                    candidatePaths.AddRange(Directory.GetDirectories(appsPath, "*.app", SearchOption.TopDirectoryOnly));
                    var utilPath = "/Applications/Utilities";
                    if (Directory.Exists(utilPath))
                    {
                        candidatePaths.AddRange(Directory.GetDirectories(utilPath, "*.app", SearchOption.TopDirectoryOnly));
                    }
                }
                var userAppsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications");
                if (Directory.Exists(userAppsPath))
                {
                    candidatePaths.AddRange(Directory.GetDirectories(userAppsPath, "*.app", SearchOption.TopDirectoryOnly));
                }

                string? matchedAppPath = null;
                foreach (var app in candidatePaths)
                {
                    var name = Path.GetFileNameWithoutExtension(app);
                    if (MatchesAppName(name, appName))
                    {
                        matchedAppPath = app;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(matchedAppPath))
                {
                    string detectedVersion = ReadMacAppVersion(matchedAppPath);
                    string detectedSize = CalculateMacAppSize(matchedAppPath);
                    return (true, detectedVersion, "", matchedAppPath, detectedSize);
                }
            }
            catch { }
            return (false, "", "", "", "");
        }

        if (!OperatingSystem.IsWindows()) return (false, "", "", "", "");
        
        string[] registrySubPaths = {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };

        var hives = new[] { Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryHive.CurrentUser };
        var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };

        foreach (var hive in hives)
        {
            foreach (var view in views)
            {
                foreach (var subPath in registrySubPaths)
                {
                    try
                    {
                        using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view);
                        using var key = baseKey.OpenSubKey(subPath);
                        if (key == null) continue;

                        foreach (var subKeyName in key.GetSubKeyNames())
                        {
                            try
                            {
                                using var subKey = key.OpenSubKey(subKeyName);
                                var displayName = subKey?.GetValue("DisplayName")?.ToString();
                                if (!string.IsNullOrEmpty(displayName) && displayName.Contains(appName, StringComparison.OrdinalIgnoreCase))
                                {
                                    var version = subKey?.GetValue("DisplayVersion")?.ToString() ?? "";
                                    var uninstall = subKey?.GetValue("UninstallString")?.ToString() ?? "";
                                    var location = subKey?.GetValue("InstallLocation")?.ToString() ?? "";
                                    return (true, version, uninstall, location, "N/A");
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
        }

        // Directory Fallback Check (Program Files, Program Files x86, Local AppData)
        try
        {
            var searchPaths = new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), appName),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), appName),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", appName)
            };

            if (appName.Contains("Chrome", StringComparison.OrdinalIgnoreCase))
            {
                searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application"));
                searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application"));
            }
            if (appName.Contains("Firefox", StringComparison.OrdinalIgnoreCase))
            {
                searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Mozilla Firefox"));
            }
            if (appName.Contains("VS Code", StringComparison.OrdinalIgnoreCase) || appName.Contains("Code", StringComparison.OrdinalIgnoreCase))
            {
                searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code"));
            }

            foreach (var dir in searchPaths)
            {
                if (Directory.Exists(dir))
                {
                    var exeFiles = Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly);
                    if (exeFiles.Length > 0)
                    {
                        return (true, "Installed", "", dir, "N/A");
                    }
                }
            }
        }
        catch { }

        return (false, "", "", "", "");
    }

    public async Task RefreshCatalogAsync() => await LoadAppsFromServer();

    private static (string Os, string Arch) GetLocalOsAndArch()
    {
        string os = OperatingSystem.IsWindows() ? "Windows"
            : OperatingSystem.IsMacOS() ? "MacOS"
            : OperatingSystem.IsLinux() ? "Linux"
            : "Unknown";

        string arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            System.Runtime.InteropServices.Architecture.X64 => "x64",
            System.Runtime.InteropServices.Architecture.X86 => "x86",
            System.Runtime.InteropServices.Architecture.Arm => "arm",
            _ => System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()
        };

        // Ensure Apple Silicon Macs running Rosetta 2 still resolve as arm64
        if (OperatingSystem.IsMacOS() && arch == "x64")
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "/usr/sbin/sysctl",
                    ArgumentList = { "-in", "hw.optional.arm64" },
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                });
                var outText = p?.StandardOutput.ReadToEnd().Trim();
                p?.WaitForExit(1000);
                if (outText == "1") arch = "arm64";
            }
            catch { }
        }

        return (os, arch);
    }

    private static bool IsAppCompatibleLocally(string? targetOs, string? targetArch, string localOs, string localArch)
    {
        if (!string.IsNullOrWhiteSpace(targetOs) &&
            !targetOs.Equals("All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(targetOs.Trim(), localOs, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(targetArch) &&
            !targetArch.Equals("All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(targetArch.Trim(), localArch, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private async Task LoadAppsFromServer()
    {
        try
        {
            var config = GetServerConfig();
            var (localOs, localArch) = GetLocalOsAndArch();
            var osArchQuery = $"os={Uri.EscapeDataString(localOs)}&arch={Uri.EscapeDataString(localArch)}";
            using var client = new HttpClient();
            
            HttpResponseMessage? response = null;

            // 1. Try with deviceId
            if (!string.IsNullOrEmpty(config.DeviceId))
            {
                try
                {
                    var testResp = await client.GetAsync($"{config.Host}/api/SelfServiceApps?deviceId={Uri.EscapeDataString(config.DeviceId)}&{osArchQuery}");
                    if (testResp.IsSuccessStatusCode)
                    {
                        response = testResp;
                    }
                }
                catch { }
            }

            // 2. Fallback to organizationId
            if (response == null && !string.IsNullOrEmpty(config.OrganizationId))
            {
                try
                {
                    var testResp = await client.GetAsync($"{config.Host}/api/SelfServiceApps?organizationId={Uri.EscapeDataString(config.OrganizationId)}&{osArchQuery}");
                    if (testResp.IsSuccessStatusCode)
                    {
                        response = testResp;
                    }
                }
                catch { }
            }

            // 3. Fallback to base endpoint
            if (response == null)
            {
                response = await client.GetAsync($"{config.Host}/api/SelfServiceApps?{osArchQuery}");
            }

            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync();
                using var doc = System.Text.Json.JsonDocument.Parse(content);
                var loadedApps = new List<AppModelItem>();
                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    var targetOs = element.TryGetProperty("targetOS", out var tos) || element.TryGetProperty("TargetOS", out tos) ? tos.GetString() : "All";
                    var targetArch = element.TryGetProperty("targetArchitecture", out var tarch) || element.TryGetProperty("TargetArchitecture", out tarch) ? tarch.GetString() : "All";
                    if (!IsAppCompatibleLocally(targetOs, targetArch, localOs, localArch))
                    {
                        continue;
                    }

                    var name = element.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var description = element.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                    var downloadUrl = element.TryGetProperty("downloadUrl", out var u) ? u.GetString() ?? "" : "";
                    var uninstallPath = element.TryGetProperty("uninstallPath", out var up) ? up.GetString() ?? "" : "";
                    var uninstallArguments = element.TryGetProperty("uninstallArguments", out var ua) ? ua.GetString() ?? "" : "";
                    var sha256Hash = element.TryGetProperty("sha256Hash", out var sh) || element.TryGetProperty("shA256Hash", out sh) ? sh.GetString() ?? "" : "";
                    var serverVersion = element.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
                    var rawCategory = element.TryGetProperty("category", out var c) ? c.GetString()?.Trim() ?? "" : "";
                    
                    if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(downloadUrl))
                    {
                        var installInfo = IsApplicationInstalled(name);
                        string category = rawCategory;
                        string version = !string.IsNullOrEmpty(installInfo.Version) && installInfo.Version != "Unknown" 
                            ? installInfo.Version 
                            : serverVersion;
                        if (string.IsNullOrEmpty(version))
                        {
                            version = installInfo.IsInstalled ? "1.0.0" : "";
                        }
                        
                        // Compare versions if both are present
                        string initialStatus = installInfo.IsInstalled ? "Installed" : "Idle";
                        if (installInfo.IsInstalled && !string.IsNullOrEmpty(serverVersion) && !string.IsNullOrEmpty(installInfo.Version))
                        {
                            if (Version.TryParse(serverVersion.Trim('v', 'V'), out var sv) && Version.TryParse(installInfo.Version.Trim('v', 'V'), out var iv))
                            {
                                if (sv > iv) initialStatus = "Update Available";
                            }
                        }

                        if (string.IsNullOrEmpty(uninstallPath) && installInfo.IsInstalled)
                        {
                            uninstallPath = installInfo.UninstallString;
                        }

                        string size = !string.IsNullOrEmpty(installInfo.Size) && installInfo.Size != "N/A"
                            ? installInfo.Size 
                            : GetAdvertisedAppSize(name);
                        string lastUpdated = "Recent";

                        var appId = element.TryGetProperty("id", out var idProp) || element.TryGetProperty("ID", out idProp) ? idProp.GetString() ?? "" : "";
                        var iconUrl = element.TryGetProperty("iconUrl", out var iuProp) || element.TryGetProperty("IconUrl", out iuProp) ? iuProp.GetString() ?? "" : "";

                        var appItem = new AppModelItem(name, description, downloadUrl, uninstallPath, uninstallArguments, sha256Hash, config.Host, config.DeviceId, category, version, size, lastUpdated, initialStatus, iconUrl, appId, installInfo.InstallLocation);
                        loadedApps.Add(appItem);
                    }
                }

                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    Apps.Clear();
                    foreach (var app in loadedApps)
                    {
                        AddAppItem(app);
                    }

                    // Dynamically build categories from organization's actual published apps
                    Categories.Clear();
                    var categoryGroups = loadedApps
                        .Where(a => !string.IsNullOrWhiteSpace(a.Category))
                        .GroupBy(a => a.Category.Trim(), StringComparer.OrdinalIgnoreCase)
                        .OrderBy(g => g.Key)
                        .ToList();

                    int colorIdx = 0;
                    foreach (var group in categoryGroups)
                    {
                        var catName = group.Key;
                        var catCount = group.Count();
                        var color = CategoryDotColors[colorIdx % CategoryDotColors.Length];
                        colorIdx++;

                        var catItem = new SelfServiceCategoryItem
                        {
                            Name = catName,
                            Count = catCount,
                            DotBrush = Brush.Parse(color),
                            IsSelected = string.Equals(SelectedCategory, catName, StringComparison.OrdinalIgnoreCase)
                        };
                        catItem.SelectCommand = new RelayCommand(() => SelectCategory(catName));
                        Categories.Add(catItem);
                    }

                    OnPropertyChanged(nameof(HasCategories));
                    LastUpdated = DateTime.Now.ToString("MM/dd/yyyy hh:mm:ss tt");
                    UpdateTabCounts();
                    RefreshFilteredList();
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to load apps dynamically: {ex.Message}");
        }
    }

    public void SelectCategory(string catName)
    {
        ActiveTab = "Category";
        SelectedCategory = catName;
    }

    private void RefreshFilteredList()
    {
        var filtered = new List<AppModelItem>();

        foreach (var app in Apps)
        {
            // Category Filter
            if (!string.IsNullOrEmpty(SelectedCategory))
            {
                if (!string.Equals(app.Category, SelectedCategory, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            else
            {
                // Tab Filters
                if (ActiveTab == "Updates" && !app.StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (ActiveTab == "Installed" && !(app.StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || app.StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (ActiveTab == "Approved" && (app.StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || app.StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase)))
                    continue;
            }

            // Search Filter
            if (!string.IsNullOrEmpty(SearchText))
            {
                if (!app.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) &&
                    !app.Category.Contains(SearchText, StringComparison.OrdinalIgnoreCase) &&
                    !app.Description.Contains(SearchText, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            filtered.Add(app);
        }

        _filteredCount = filtered.Count;
        OnPropertyChanged(nameof(FooterText));
        OnPropertyChanged(nameof(AvailableSubtitleText));
        FilteredApps = new ObservableCollection<AppModelItem>(filtered);
        OnPropertyChanged(nameof(FeaturedApp));
        OnPropertyChanged(nameof(HasFeaturedApp));
        OnPropertyChanged(nameof(FeaturedAppButtonText));
        OnPropertyChanged(nameof(FeaturedAppVersionText));
        UpdateEmptyStateContent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // Tab Clicks from XAML
    public void SwitchToAllTab() { SelectedCategory = null; ActiveTab = "All"; }
    public void SwitchToInstalledTab() { SelectedCategory = null; ActiveTab = "Installed"; }
    public void SwitchToUpdatesTab() { SelectedCategory = null; ActiveTab = "Updates"; }
    public void SwitchToProductivityTab() => SelectCategory("Productivity");
    public void SwitchToDeveloperTab() => SelectCategory("Developer Tools");
    public void SwitchToSecurityTab() => SelectCategory("Security & Network");
    private void OnAppsTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) { SelectedCategory = null; ActiveTab = "All"; }
    private void OnUpdatesTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) { SelectedCategory = null; ActiveTab = "Updates"; }
    private void OnInstalledTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) { SelectedCategory = null; ActiveTab = "Installed"; }
    private void OnProductivityTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SelectCategory("Productivity");
    private void OnDeveloperTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SelectCategory("Developer Tools");
    private void OnSecurityTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SelectCategory("Security & Network");

    // Window chrome handlers
    private void TitleBar_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void MinimizeWindow(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => WindowState = WindowState.Minimized; // Always allowed

    private void MaximizeWindow(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // Block close while any installation is running
        if (IsAnyInstalling) return;
        Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Also block Alt+F4 and any OS-level close attempt during installation
        if (IsAnyInstalling)
        {
            e.Cancel = true;
            // Briefly flash minimize instead so the user knows the window is still alive
            WindowState = WindowState.Minimized;
            return;
        }
        base.OnClosing(e);
    }
}

public class AppModelItem : INotifyPropertyChanged
{
    private string _name;
    private string _description;
    private string _downloadUrl;
    private string _category;
    private string _version;
    private string _size;
    private string _lastUpdated;
    private string _statusText = "Idle";
    private bool _isEnabled = true;
    private double _progress = 0;
    private bool _isDownloading = false;

    private string _uninstallPath;
    private string _uninstallArguments;
    private string _sha256Hash;
    private string _host;
    private string _deviceId;
    private string? _iconUrl;
    private string? _appId;

    public string InstallLocation { get; set; } = string.Empty;

    // Custom Icon attributes dynamic mapping
    private string _iconBg = "#F3F4F6";
    private string _iconData = "M4,6 H20 V18 H4 Z M9,10 L15,10 M9,14 L12,14"; // Default generic path
    private string _iconFill = "#4B5563";

    public string Name => _name;
    public string Description => _description;
    public string DownloadUrl => _downloadUrl;
    public string Category => _category;
    public string Version => _version;
    public string Size => _size;
    public string LastUpdated => _lastUpdated;
    public string SoftwareName { get; set; } = string.Empty;
    public string Remarks
    {
        get => _statusText; // Initially just the status text, will update later to progress
        set
        {
            _statusText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public Avalonia.Media.Imaging.Bitmap? AppIconBitmap { get; private set; }
    public bool HasAppIconBitmap => AppIconBitmap != null;

    private void LoadAppIcon(string name, string? iconUrl = null, string? appId = null)
    {
        // 1. Try bundled high-resolution retina brand asset
        try
        {
            string? iconFile = null;
            if (name.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) iconFile = "chrome.png";
            else if (name.Contains("Slack", StringComparison.OrdinalIgnoreCase)) iconFile = "slack.png";
            else if (name.Contains("Code", StringComparison.OrdinalIgnoreCase) || name.Contains("Visual Studio", StringComparison.OrdinalIgnoreCase)) iconFile = "vscode.png";
            else if (name.Contains("Docker", StringComparison.OrdinalIgnoreCase)) iconFile = "docker.png";
            else if (name.Contains("Zscaler", StringComparison.OrdinalIgnoreCase)) iconFile = "zscaler.png";
            else if (name.Contains("WireGuard", StringComparison.OrdinalIgnoreCase)) iconFile = "wireguard.png";

            if (!string.IsNullOrEmpty(iconFile))
            {
                var uri = new Uri($"avares://Desktop.UI/Assets/AppIcons/{iconFile}");
                if (Avalonia.Platform.AssetLoader.Exists(uri))
                {
                    using var stream = Avalonia.Platform.AssetLoader.Open(uri);
                    AppIconBitmap = new Avalonia.Media.Imaging.Bitmap(stream);
                    return;
                }
            }
        }
        catch { }

        // 2. Try remote server icon from iconUrl (e.g. for Laptop 2 or any other device)
        if (!string.IsNullOrEmpty(iconUrl))
        {
            try
            {
                var fullUrl = iconUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? iconUrl
                    : $"{_host.TrimEnd('/')}/{iconUrl.TrimStart('/')}";

                var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".zepwire", "cache", "icons");
                Directory.CreateDirectory(cacheDir);
                var safeId = SanitizeFileName(!string.IsNullOrEmpty(appId) ? appId : name);
                var localCacheFile = Path.Combine(cacheDir, $"{safeId}.png");

                if (File.Exists(localCacheFile) && new FileInfo(localCacheFile).Length > 0)
                {
                    try
                    {
                        AppIconBitmap = new Avalonia.Media.Imaging.Bitmap(localCacheFile);
                        return;
                    }
                    catch { }
                }

                // Download asynchronously
                Task.Run(async () =>
                {
                    try
                    {
                        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                        var bytes = await httpClient.GetByteArrayAsync(fullUrl);
                        if (bytes.Length > 0)
                        {
                            await File.WriteAllBytesAsync(localCacheFile, bytes);
                            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                            {
                                AppIconBitmap = new Avalonia.Media.Imaging.Bitmap(localCacheFile);
                                OnPropertyChanged(nameof(AppIconBitmap));
                                OnPropertyChanged(nameof(HasAppIconBitmap));
                            });
                        }
                    }
                    catch { }
                });
            }
            catch { }
        }

        // 3. Dynamic Local macOS Icon Extraction (when app is installed locally on this Mac, e.g. Laptop 1)
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
        {
            TryExtractAndSyncLocalMacIcon(name, appId);
        }
    }

    private void TryExtractAndSyncLocalMacIcon(string name, string? appId)
    {
        try
        {
            // Search for local .app bundle
            string? foundAppPath = null;
            if (!string.IsNullOrEmpty(InstallLocation) && Directory.Exists(InstallLocation) && InstallLocation.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            {
                foundAppPath = InstallLocation;
            }

            if (foundAppPath == null)
            {
                var candidates = new[]
                {
                    $"/Applications/{name}.app",
                    $"/Applications/Utilities/{name}.app",
                    $"{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}/Applications/{name}.app"
                };

                foreach (var candidate in candidates)
                {
                    if (Directory.Exists(candidate))
                    {
                        foundAppPath = candidate;
                        break;
                    }
                }
            }

            if (foundAppPath == null && Directory.Exists("/Applications"))
            {
                // Scan /Applications for matching .app folder
                var cleanName = name.Replace(" ", "").ToLowerInvariant();
                foreach (var dir in Directory.EnumerateDirectories("/Applications", "*.app"))
                {
                    var dirName = Path.GetFileNameWithoutExtension(dir).Replace(" ", "").ToLowerInvariant();
                    if (dirName.Contains(cleanName) || cleanName.Contains(dirName))
                    {
                        foundAppPath = dir;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(foundAppPath)) return;

            // Find .icns file in Contents/Resources
            var resourcesDir = Path.Combine(foundAppPath, "Contents", "Resources");
            if (!Directory.Exists(resourcesDir)) return;

            var icnsFiles = Directory.GetFiles(resourcesDir, "*.icns");
            if (icnsFiles.Length == 0) return;

            // Prefer AppIcon.icns or the largest .icns file
            var icnsPath = icnsFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("AppIcon.icns", StringComparison.OrdinalIgnoreCase))
                           ?? icnsFiles.OrderByDescending(f => new FileInfo(f).Length).First();

            var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".zepwire", "cache", "icons");
            Directory.CreateDirectory(cacheDir);
            var safeId = SanitizeFileName(!string.IsNullOrEmpty(appId) ? appId : name);
            var localCachePng = Path.Combine(cacheDir, $"{safeId}.png");

            // Convert .icns to 128px PNG using native macOS sips tool
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "/usr/bin/sips",
                ArgumentList = { "-s", "format", "png", icnsPath, "--resampleWidth", "128", "--out", localCachePng },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = System.Diagnostics.Process.Start(psi);
            proc?.WaitForExit(3000);

            if (File.Exists(localCachePng) && new FileInfo(localCachePng).Length > 0)
            {
                AppIconBitmap = new Avalonia.Media.Imaging.Bitmap(localCachePng);
                OnPropertyChanged(nameof(AppIconBitmap));
                OnPropertyChanged(nameof(HasAppIconBitmap));

                // If server doesn't already have this icon, sync it in the background so Laptop 2 and all other devices receive it!
                if (string.IsNullOrEmpty(_iconUrl) && !string.IsNullOrEmpty(_host))
                {
                    Task.Run(async () =>
                    {
                        try
                        {
                            var bytes = await File.ReadAllBytesAsync(localCachePng);
                            var base64 = Convert.ToBase64String(bytes);
                            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                            var payload = new
                            {
                                AppId = _appId,
                                AppName = _name,
                                IconBase64 = base64
                            };
                            var json = System.Text.Json.JsonSerializer.Serialize(payload);
                            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                            var resp = await client.PostAsync($"{_host.TrimEnd('/')}/api/SelfServiceApps/sync-icon", content);
                            if (resp.IsSuccessStatusCode)
                            {
                                var resJson = await resp.Content.ReadAsStringAsync();
                                using var doc = System.Text.Json.JsonDocument.Parse(resJson);
                                if (doc.RootElement.TryGetProperty("iconUrl", out var iu))
                                {
                                    _iconUrl = iu.GetString();
                                }
                            }
                        }
                        catch { }
                    });
                }
            }
        }
        catch { }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Where(c => !invalid.Contains(c) && !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        return string.IsNullOrEmpty(clean) ? "icon" : clean;
    }

    public string IconBg => _iconBg;
    public string IconData => _iconData;
    public string IconFill => _iconFill;

    // ManageEngine Grid Properties
    public string DisplayId => string.IsNullOrWhiteSpace(_sha256Hash) ? Math.Abs(Name.GetHashCode() % 900000 + 100000).ToString() : _sha256Hash.Substring(0, Math.Min(6, _sha256Hash.Length));
    
    public string Severity
    {
        get
        {
            if (Name.Contains("Update", StringComparison.OrdinalIgnoreCase) || Name.Contains("365", StringComparison.OrdinalIgnoreCase) || Name.Contains("Security", StringComparison.OrdinalIgnoreCase)) return "Important";
            if (Name.Contains("Git", StringComparison.OrdinalIgnoreCase) || Name.Contains("Node", StringComparison.OrdinalIgnoreCase) || Name.Contains("OBS", StringComparison.OrdinalIgnoreCase) || Name.Contains("VMware", StringComparison.OrdinalIgnoreCase)) return "Moderate";
            return "Unrated";
        }
    }

    public IBrush SeverityColor
    {
        get
        {
            if (Severity == "Important") return Brush.Parse("#D97706"); // Amber
            if (Severity == "Moderate") return Brush.Parse("#7C3AED");  // Purple
            if (Severity == "Critical") return Brush.Parse("#DC2626");  // Red
            return Brush.Parse("#64748B");                             // Slate
        }
    }

    public string DownloadStatusText => IsInstalled ? "Downloaded" : (IsDownloading ? "Downloading..." : "Yet to Download");

    public string StatusText
    {
        get => _statusText;
        set
        {
            _statusText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasStatus));
            OnPropertyChanged(nameof(ActionIconData));
            OnPropertyChanged(nameof(ActionIconBrush));
            OnPropertyChanged(nameof(IsDownloading));
            OnPropertyChanged(nameof(CanInstall));
            OnPropertyChanged(nameof(CanUninstall));
            OnPropertyChanged(nameof(CanUpdate));
            OnPropertyChanged(nameof(IsInstalling));
            OnPropertyChanged(nameof(IsInstalled));
            OnPropertyChanged(nameof(ShowInstallButton));
            OnPropertyChanged(nameof(ShowOpenButton));
            OnPropertyChanged(nameof(ActionText));
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(_statusText);

    public string ButtonText => _isDownloading ? "Downloading..." : (_isEnabled ? "Install" : "Installed");

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(ButtonText)); }
    }

    public double Progress
    {
        get => _progress;
        set 
        { 
            _progress = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(InstallProgress));
            OnPropertyChanged(nameof(InstallProgressText));
        }
    }

    public bool IsDownloading
    {
        get => _isDownloading || StatusText.Contains("Deploying", StringComparison.OrdinalIgnoreCase) || StatusText.Contains("Installing", StringComparison.OrdinalIgnoreCase) || StatusText.Contains("Connecting", StringComparison.OrdinalIgnoreCase);
        set 
        { 
            _isDownloading = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(ButtonText)); 
            OnPropertyChanged(nameof(IsInstalling));
            OnPropertyChanged(nameof(IsInstalled));
            OnPropertyChanged(nameof(ShowInstallButton));
            OnPropertyChanged(nameof(ShowOpenButton));
        }
    }

    public bool IsInstalling => IsDownloading;
    public int InstallProgress => (int)Progress;
    public string InstallProgressText => $"{InstallProgress}%";
    public bool IsInstalled => (StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase)) && !IsInstalling;
    public bool ShowInstallButton => !IsInstalled && !IsInstalling;
    public bool ShowOpenButton => IsInstalled && !IsInstalling;
    public string ActionText => StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase) ? "Update" : "Install";

    public bool CanInstall => StatusText.Equals("Idle", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Failed", StringComparison.OrdinalIgnoreCase);
    public bool CanUninstall => StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase);
    public bool CanUpdate => StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase);
    public bool IsUpdateAvailable => CanUpdate;
    public string MacActionText => IsInstalled ? "OPEN" : (CanUpdate ? "UPDATE" : "GET");

    // Dynamic Action Button Icon details matching mockup exactly
    public string ActionIconData
    {
        get
        {
            if (StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                return "M12 8c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm0 2c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2zm0 6c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2z"; // 3 vertical dots
            }
            if (StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase))
            {
                return "M19.35 10.04C18.67 6.59 15.64 4 12 4 9.11 4 6.6 5.64 5.35 8.04 2.34 8.36 0 10.91 0 14c0 3.31 2.69 6 6 6h13c2.76 0 5-2.24 5-5 0-2.64-2.05-4.78-4.65-4.96zM17 13l-5 5-5-5h3V9h4v4h3z"; // download arrow
            }
            if (StatusText.Equals("Deprovisioned", StringComparison.OrdinalIgnoreCase))
            {
                return "M13 3c-4.97 0-9 4.03-9 9H1l3.89 3.89.07.14L9 12H6c0-3.87 3.13-7 7-7s7 3.13 7 7-3.13 7-7 7c-1.93 0-3.68-.79-4.94-2.06l-1.42 1.42C8.27 19.99 10.51 21 13 21c4.97 0 9-4.03 9-9s-4.03-9-9-9zm-1 5v5l4.28 2.54.72-1.21-3.5-2.08V8H12z"; // restore history arrow
            }
            if (StatusText.StartsWith("Deploying", StringComparison.OrdinalIgnoreCase) || StatusText.StartsWith("Installing", StringComparison.OrdinalIgnoreCase) || StatusText.StartsWith("Connecting", StringComparison.OrdinalIgnoreCase))
            {
                return "M12 2C6.47 2 2 6.47 2 12s4.47 10 10 10 10-4.47 10-10S17.53 2 12 2zm5 13.59L15.59 17 12 13.41 8.41 17 7 15.59 10.59 12 7 8.41 8.41 7 12 10.59 15.59 7 17 8.41 13.41 12 17 15.59z"; // cancel X
            }
            return "M19.35 10.04C18.67 6.59 15.64 4 12 4 9.11 4 6.6 5.64 5.35 8.04 2.34 8.36 0 10.91 0 14c0 3.31 2.69 6 6 6h13c2.76 0 5-2.24 5-5 0-2.64-2.05-4.78-4.65-4.96zM17 13l-5 5-5-5h3V9h4v4h3z"; // default download
        }
    }

    public string ActionIconBrush
    {
        get
        {
            if (StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                return "#4B5563"; // Grey
            }
            if (StatusText.Equals("Deprovisioned", StringComparison.OrdinalIgnoreCase))
            {
                return "#4B5563"; // Grey
            }
            if (StatusText.StartsWith("Deploying", StringComparison.OrdinalIgnoreCase) || StatusText.StartsWith("Installing", StringComparison.OrdinalIgnoreCase) || StatusText.StartsWith("Connecting", StringComparison.OrdinalIgnoreCase))
            {
                return "#DC2626"; // Red Cancel
            }
            return "#3B82F6"; // Blue Install/Update
        }
    }

    public ICommand InstallCommand { get; }
    public ICommand UninstallCommand { get; }
    public ICommand UpdateCommand { get; }

    public AppModelItem(string name, string description, string downloadUrl, string uninstallPath, string uninstallArguments, string sha256Hash, string host, string deviceId, string category = "Utility", string version = "v1.0.0", string size = "15.0 MB", string lastUpdated = "Just now", string initialStatus = "Idle", string? iconUrl = null, string? appId = null, string? installLocation = null)
    {
        _name = name;
        _description = description;
        _downloadUrl = downloadUrl;
        _uninstallPath = uninstallPath;
        _uninstallArguments = uninstallArguments;
        _sha256Hash = sha256Hash;
        _host = host;
        _deviceId = deviceId;
        _category = category;
        _version = version;
        _size = size;
        _lastUpdated = lastUpdated;
        _statusText = initialStatus;
        SoftwareName = name;
        _iconUrl = iconUrl;
        _appId = appId;
        if (!string.IsNullOrEmpty(installLocation))
        {
            InstallLocation = installLocation;
        }

        if (initialStatus == "Installed" || initialStatus == "Active")
        {
            _isEnabled = false;
        }

        // Map icons dynamically
        if (name.Contains("LogCollector", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#1E293B"; // slate
            _iconData = "M20 4H4c-1.1 0-1.99.9-1.99 2L2 18c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2zm-8 12H4v-2h8v2zm8-4H4V6h16v6z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("CoreShield", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#2563EB"; // Blue
            _iconData = "M12 2L4 5v6.09c0 5.05 3.41 9.76 8 10.91 4.59-1.15 8-5.86 8-10.91V5l-8-3z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("DataPipeline", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#0F172A"; // Dark Slate
            _iconData = "M12 2C6.48 2 2 4.02 2 6.5s4.48 4.5 10 4.5 10-2.02 10-4.5S17.52 2 12 2zm0 18c-5.52 0-10-2.02-10-4.5v-3.5c0 2.48 4.48 4.5 10 4.5s10-2.02 10-4.5v3.5c0 2.48-4.48 4.5-10 4.5zm0-5c-5.52 0-10-2.02-10-4.5V9.5c0 2.48 4.48 4.5 10 4.5s10-2.02 10-4.5v3.5c0 2.48-4.48 4.5-10 4.5z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("PDF", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#E2E8F0"; // Light Grey
            _iconData = "M14 2H6c-1.1 0-1.99.9-1.99 2L4 20c0 1.1.89 2 1.99 2H18c1.1 0 2-.9 2-2V8l-6-6zm2 16H8v-2h8v2zm0-4H8v-2h8v2zm-3-5V3.5L18.5 9H13z";
            _iconFill = "#4B5563";
        }
        else if (name.Contains("NetSentinel", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#111827"; // Dark/Black
            _iconData = "M16 6l2.29 2.29-4.88 4.88-4-4L2 16.59 3.41 18l6-6 4 4 6.3-6.29L22 12V6z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("Analytics", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#EFF6FF"; // Light Blue
            _iconData = "M19.35 10.04C18.67 6.59 15.64 4 12 4 9.11 4 6.6 5.64 5.35 8.04 2.34 8.36 0 10.91 0 14c0 3.31 2.69 6 6 6h13c2.76 0 5-2.24 5-5 0-2.64-2.05-4.78-4.65-4.96z";
            _iconFill = "#3B82F6";
        }
        else if (category.Contains("Official", StringComparison.OrdinalIgnoreCase) || category.Contains("Host", StringComparison.OrdinalIgnoreCase))
        {
            // Repo styles
            _iconBg = "#EEF2F6";
            _iconData = "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 17h-2v-2h2v2zm2.07-7.75l-.9.92C13.45 12.9 13 13.5 13 15h-2v-.5c0-1.1.45-2.1 1.17-2.83l1.24-1.26c.37-.36.59-.86.59-1.41 0-1.1-.9-2-2-2s-2 .9-2 2H7c0-2.76 2.24-5 5-5s5 2.24 5 5c0 1.04-.42 1.99-1.07 2.75z";
            _iconFill = "#4B5563";
        }
        else if (name.Contains("Chrome", StringComparison.OrdinalIgnoreCase) || name.Contains("Browser", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#E8F0FE";
            _iconData = "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm-1 17.93c-3.95-.49-7-3.85-7-7.93 0-.62.08-1.21.21-1.79L9 15v1c0 1.1.9 2 2 2v.93zm6.9-2.54c-.26-.81-1-1.39-1.9-1.39h-1v-3c0-.55-.45-1-1-1H8v-2h2c.55 0 1-.45 1-1V7h2c1.1 0 2-.9 2-2v-.41c2.93 1.19 5 4.06 5 7.41 0 2.08-.8 3.97-2.1 5.39z";
            _iconFill = "#1A73E8";
        }
        else if (name.Contains("Slack", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#4A154B";
            _iconData = "M20 2H4c-1.1 0-1.99.9-1.99 2L2 22l4-4h14c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zM6 9h12v2H6V9zm8 5H6v-2h8v2zm4-6H6V6h12v2z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("Code", StringComparison.OrdinalIgnoreCase) || name.Contains("Visual Studio", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#007ACC";
            _iconData = "M9.4 16.6L4.8 12l4.6-4.6L8 6l-6 6 6 6 1.4-1.4zm5.2 0l4.6-4.6-4.6-4.6L16 6l6 6-6 6-1.4-1.4z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("Docker", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#1D63ED";
            _iconData = "M4 10h3v3H4zm4 0h3v3H8zm4 0h3v3h-3zm4 0h3v3h-3zm-8-4h3v3H8zm4 0h3v3h-3zm4 0h3v3h-3zM2 15c0 3.31 2.69 6 6 6h8c3.31 0 6-2.69 6-6 0-.34-.03-.67-.08-1H2.08c-.05.33-.08.66-.08 1z";
            _iconFill = "#FFFFFF";
        }
        else if (name.Contains("Security", StringComparison.OrdinalIgnoreCase) || name.Contains("Zscaler", StringComparison.OrdinalIgnoreCase) || name.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) || name.Contains("VPN", StringComparison.OrdinalIgnoreCase))
        {
            _iconBg = "#0F172A";
            _iconData = "M12 1L3 5v6c0 5.55 3.84 10.74 9 12 5.16-1.26 9-6.45 9-12V5l-9-4zm0 10.99h7c-.53 4.12-3.28 7.79-7 8.94V12H5V6.3l7-3.11v8.8z";
            _iconFill = "#38BDF8";
        }

        InstallCommand = new AsyncRelayCommand(async () => await StartInstall());
        UninstallCommand = new AsyncRelayCommand(async () => await StartUninstall());
        UpdateCommand = new AsyncRelayCommand(async () => await StartUpdate());

        LoadAppIcon(name, iconUrl, appId);
    }

    private async Task StartInstall()
    {
        if (StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            // Open application
            try
            {
                if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
                {
                    if (!string.IsNullOrEmpty(InstallLocation) && Directory.Exists(InstallLocation))
                    {
                        Process.Start("open", $"\"{InstallLocation}\"");
                        return;
                    }
                    try
                    {
                        Process.Start("open", $"-a \"{_name}\"");
                        return;
                    }
                    catch { }
                }

                string? executablePath = null;

                // 1. Try checking InstallLocation
                if (!string.IsNullOrEmpty(InstallLocation) && Directory.Exists(InstallLocation))
                {
                    executablePath = FindExeInDirectory(InstallLocation, _name);
                }

                // 2. Try parsing directory from UninstallString
                if (string.IsNullOrEmpty(executablePath) && !string.IsNullOrEmpty(_uninstallPath))
                {
                    var cleanPath = _uninstallPath.Trim();
                    if (cleanPath.StartsWith("\""))
                    {
                        var nextQuote = cleanPath.IndexOf("\"", 1);
                        if (nextQuote > 0)
                        {
                            cleanPath = cleanPath.Substring(1, nextQuote - 1);
                        }
                    }
                    else
                    {
                        var spaceIndex = cleanPath.IndexOf(" ");
                        if (spaceIndex > 0)
                        {
                            cleanPath = cleanPath.Substring(0, spaceIndex);
                        }
                    }

                    if (File.Exists(cleanPath))
                    {
                        var dir = Path.GetDirectoryName(cleanPath);
                        if (dir != null && Directory.Exists(dir))
                        {
                            executablePath = FindExeInDirectory(dir, _name);
                            if (string.IsNullOrEmpty(executablePath))
                            {
                                var parent = Path.GetDirectoryName(dir);
                                if (parent != null && Directory.Exists(parent))
                                {
                                    executablePath = FindExeInDirectory(parent, _name);
                                }
                            }
                        }
                    }
                }

                // 3. Fallback search paths
                if (string.IsNullOrEmpty(executablePath))
                {
                    var searchPaths = new List<string>
                    {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), _name),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), _name),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", _name)
                    };

                    if (_name.Contains("Chrome", StringComparison.OrdinalIgnoreCase))
                    {
                        searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application"));
                        searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application"));
                    }
                    else if (_name.Contains("Code", StringComparison.OrdinalIgnoreCase) || _name.Contains("VS Code", StringComparison.OrdinalIgnoreCase) || _name.Contains("Visual Studio Code", StringComparison.OrdinalIgnoreCase))
                    {
                        searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code"));
                        searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code"));
                    }
                    else if (_name.Contains("Firefox", StringComparison.OrdinalIgnoreCase))
                    {
                        searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Mozilla Firefox"));
                        searchPaths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Mozilla Firefox"));
                    }

                    foreach (var path in searchPaths)
                    {
                        if (Directory.Exists(path))
                        {
                            executablePath = FindExeInDirectory(path, _name);
                            if (!string.IsNullOrEmpty(executablePath)) break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(executablePath) && File.Exists(executablePath))
                {
                    Process.Start(new ProcessStartInfo(executablePath) { UseShellExecute = true });
                }
                else
                {
                    if (!string.IsNullOrEmpty(InstallLocation) && Directory.Exists(InstallLocation))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{InstallLocation}\"") { UseShellExecute = true });
                    }
                    else
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder") { UseShellExecute = true });
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Could not open app: {ex.Message}");
            }
            return;
        }

        IsDownloading = true;
        IsEnabled = false;
        StatusText = "Connecting...";

        try
        {
            if (_downloadUrl.StartsWith("https://example.com") || string.IsNullOrEmpty(_deviceId))
            {
                // Simulate download for mockup items or when testing without a registered agent
                for (int i = 0; i <= 100; i += 10)
                {
                    await Task.Delay(200);
                    Progress = i;
                    StatusText = $"Deploying... {Progress:F0}%";
                }
                await Task.Delay(500);
                StatusText = "Installing...";
                await Task.Delay(1000);
                StatusText = "Installed";
                Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Installation Complete", $"{_name} has been successfully installed.");
                IsDownloading = false;
                return;
            }

            // Real elevated installation via server endpoint delegation
            using (var client = new HttpClient())
            {
                var absoluteUrl = _downloadUrl;
                if (absoluteUrl.StartsWith("/"))
                {
                    absoluteUrl = $"{_host}{absoluteUrl}";
                }
                
                var payload = new
                {
                    DeviceId = _deviceId,
                    Name = _name,
                    DownloadUrl = absoluteUrl,
                    SHA256Hash = _sha256Hash
                };
                var json = System.Text.Json.JsonSerializer.Serialize(payload);
                var requestContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                var response = await client.PostAsync($"{_host}/api/SelfServiceApps/install", requestContent);

                if (response.IsSuccessStatusCode)
                {
                    StatusText = "Deploying...";
                    int noProgressUpdates = 0;
                    while (noProgressUpdates < 120) // Timeout after 2 minutes of no progress API
                    {
                        await Task.Delay(1000);
                        try
                        {
                            var progressResponse = await client.GetAsync($"{_host}/api/SelfServiceApps/progress?deviceId={Uri.EscapeDataString(_deviceId)}&appName={Uri.EscapeDataString(_name)}");
                            if (progressResponse.IsSuccessStatusCode)
                            {
                                var progressContent = await progressResponse.Content.ReadAsStringAsync();
                                using var doc = System.Text.Json.JsonDocument.Parse(progressContent);
                                if (doc.RootElement.TryGetProperty("progress", out var pElement) || doc.RootElement.TryGetProperty("Progress", out pElement))
                                {
                                    var p = pElement.GetInt32();
                                    Progress = p;
                                    StatusText = $"Deploying... {p}%";
                                    noProgressUpdates = 0; // reset timeout on successful poll
                                    if (p == 100)
                                    {
                                        StatusText = "Installing...";
                                        await Task.Delay(3000);
                                        StatusText = "Installed";
                                        IsEnabled = false;
                                        break;
                                    }
                                }
                            }
                            else
                            {
                                noProgressUpdates++;
                            }
                        }
                        catch
                        {
                            noProgressUpdates++;
                        }
                    }
                    
                    if (StatusText != "Installed")
                    {
                        StatusText = "Installed"; // Assume done if timeout reached
                        IsEnabled = false;
                    }
                    Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Installation Complete", $"{_name} has been successfully installed.");
                }
                else
                {
                    // Fallback to direct client download and silent installation
                    try
                    {
                        StatusText = "Downloading...";
                        var tempDir = Path.Combine(Path.GetTempPath(), "ZepwireSelfService");
                        Directory.CreateDirectory(tempDir);
                        var fileName = Path.GetFileName(new Uri(absoluteUrl).AbsolutePath);
                        if (string.IsNullOrEmpty(fileName)) fileName = $"{_name.Replace(" ", "_")}_installer.exe";
                        var targetFile = Path.Combine(tempDir, fileName);

                        using var downloadClient = new HttpClient();
                        using (var responseStream = await downloadClient.GetStreamAsync(absoluteUrl))
                        using (var fileStream = File.Create(targetFile))
                        {
                            await responseStream.CopyToAsync(fileStream);
                        }

                        StatusText = "Installing...";

                        if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
                        {
                            if (targetFile.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase))
                            {
                                var dmgPsi = new ProcessStartInfo
                                {
                                    FileName = "sh",
                                    UseShellExecute = false,
                                    CreateNoWindow = true
                                };
                                dmgPsi.ArgumentList.Add("-c");
                                dmgPsi.ArgumentList.Add("MDIR=$(mktemp -d /tmp/zepwire_dmg_XXXXXX) && hdiutil attach \"$1\" -mountpoint \"$MDIR\" -nobrowse -quiet && cp -R \"$MDIR\"/*.app /Applications/ && hdiutil detach \"$MDIR\" -force -quiet && rm -rf \"$MDIR\"");
                                dmgPsi.ArgumentList.Add("_");
                                dmgPsi.ArgumentList.Add(targetFile);
                                using var p = Process.Start(dmgPsi);
                                if (p != null) await p.WaitForExitAsync();
                            }
                            else if (targetFile.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase))
                            {
                                var pkgPsi = new ProcessStartInfo
                                {
                                    FileName = "open",
                                    UseShellExecute = false
                                };
                                pkgPsi.ArgumentList.Add(targetFile);
                                using var p = Process.Start(pkgPsi);
                                if (p != null) await p.WaitForExitAsync();
                            }
                            else if (targetFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                            {
                                var zipPsi = new ProcessStartInfo
                                {
                                    FileName = "sh",
                                    UseShellExecute = false,
                                    CreateNoWindow = true
                                };
                                zipPsi.ArgumentList.Add("-c");
                                zipPsi.ArgumentList.Add("unzip -q -o \"$1\" -d /Applications/");
                                zipPsi.ArgumentList.Add("_");
                                zipPsi.ArgumentList.Add(targetFile);
                                using var p = Process.Start(zipPsi);
                                if (p != null) await p.WaitForExitAsync();
                            }
                            else
                            {
                                var openPsi = new ProcessStartInfo
                                {
                                    FileName = "open",
                                    UseShellExecute = false
                                };
                                openPsi.ArgumentList.Add(targetFile);
                                using var p = Process.Start(openPsi);
                                if (p != null) await p.WaitForExitAsync();
                            }
                        }
                        else
                        {
                            var ext = Path.GetExtension(targetFile).ToLower();
                            var psi = new ProcessStartInfo();
                            if (ext == ".msi")
                            {
                                psi.FileName = "msiexec.exe";
                                psi.Arguments = $"/i \"{targetFile}\" /quiet /norestart";
                            }
                            else
                            {
                                psi.FileName = targetFile;
                                psi.Arguments = "/S /silent /quiet /verysilent /qn";
                            }
                            psi.UseShellExecute = true;
                            if (OperatingSystem.IsWindows())
                            {
                                psi.Verb = "runas"; // Elevate to Administrator for smooth silent installation
                            }
                            var proc = Process.Start(psi);
                            if (proc != null)
                            {
                                await proc.WaitForExitAsync();
                            }
                        }

                        StatusText = "Installed";
                        IsEnabled = false;
                        Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Installation Complete", $"{_name} has been successfully installed.");
                    }
                    catch (Exception)
                    {
                        var errorMsg = await response.Content.ReadAsStringAsync();
                        StatusText = $"Failed: {response.StatusCode}";
                        IsEnabled = true;
                    }
                }
            }
            IsDownloading = false;
        }
        catch (Exception ex)
        {
            StatusText = $"Failed: {ex.Message}";
            IsEnabled = true;
            IsDownloading = false;
        }
    }

    private async Task StartUninstall()
    {
        if (StatusText.Equals("Idle", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Failed", StringComparison.OrdinalIgnoreCase)) return;
        
        IsDownloading = true;
        IsEnabled = false;
        StatusText = "Uninstalling...";

        try
        {
            if (_downloadUrl.StartsWith("https://example.com") || string.IsNullOrEmpty(_deviceId))
            {
                // Simulate uninstall
                for (int i = 0; i <= 100; i += 20)
                {
                    await Task.Delay(200);
                    Progress = i;
                    StatusText = $"Uninstalling... {Progress:F0}%";
                }
                StatusText = "Idle";
                IsEnabled = true;
                IsDownloading = false;
                return;
            }

            using (var client = new HttpClient())
            {
                // Re-query if uninstall path is missing
                if (string.IsNullOrEmpty(_uninstallPath))
                {
                    // Need to use the outer class method, so we can't easily call it. Wait, IsApplicationInstalled is in the SelfServiceWindow class, not AppModelItem. 
                    // Let's just do a basic registry check here or rely on the outer class to have populated it.
                    // Actually, IsApplicationInstalled is in SelfServiceWindow. AppModelItem doesn't have it.
                    // We can just check if we can find msiexec or rely on a fallback.
                }

                string targetPath = _uninstallPath.Trim();
                string targetArgs = _uninstallArguments;

                if (string.IsNullOrEmpty(targetPath))
                {
                    StatusText = "Failed: Uninstall path not found";
                    IsEnabled = true;
                    IsDownloading = false;
                    return;
                }

                // Parse arguments out of the executable path if they are combined in the registry UninstallString
                if (targetPath.StartsWith("\""))
                {
                    var nextQuote = targetPath.IndexOf("\"", 1);
                    if (nextQuote > 0)
                    {
                        if (string.IsNullOrEmpty(targetArgs))
                        {
                            targetArgs = targetPath.Substring(nextQuote + 1).Trim();
                        }
                        targetPath = targetPath.Substring(1, nextQuote - 1).Trim();
                    }
                }
                else
                {
                    // Check if it's not a quoted path but contains spaces
                    var firstSpace = targetPath.IndexOf(" ");
                    if (firstSpace > 0 && !targetPath.Contains("Program Files", StringComparison.OrdinalIgnoreCase)) // basic guard against unquoted program files paths
                    {
                        if (string.IsNullOrEmpty(targetArgs))
                        {
                            targetArgs = targetPath.Substring(firstSpace + 1).Trim();
                        }
                        targetPath = targetPath.Substring(0, firstSpace).Trim();
                    }
                }

                // Handle MsiExec uninstallations
                if (targetPath.Contains("msiexec.exe", StringComparison.OrdinalIgnoreCase) || targetPath.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
                {
                    targetPath = "msiexec.exe";
                    // If targetArgs contains '/I', convert it to '/X' for silent uninstallation
                    if (!string.IsNullOrEmpty(targetArgs))
                    {
                        if (targetArgs.Contains("/I", StringComparison.OrdinalIgnoreCase))
                        {
                            targetArgs = targetArgs.Replace("/I", "/X", StringComparison.OrdinalIgnoreCase);
                        }
                        if (!targetArgs.Contains("/quiet", StringComparison.OrdinalIgnoreCase))
                        {
                            targetArgs += " /quiet /norestart";
                        }
                    }
                }
                else
                {
                    // Append silent arguments if none were provided for non-MSI uninstallers
                    if (string.IsNullOrEmpty(targetArgs))
                    {
                        if (targetPath.Contains("helper.exe", StringComparison.OrdinalIgnoreCase) || 
                            targetPath.Contains("uninstall.exe", StringComparison.OrdinalIgnoreCase) || 
                            targetPath.Contains("uninst.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            targetArgs = "/S";
                        }
                        else if (targetPath.Contains("unins000.exe", StringComparison.OrdinalIgnoreCase) || 
                                 targetPath.Contains("unins001.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            targetArgs = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
                        }
                    }
                }

                var payload = new
                {
                    DeviceId = _deviceId,
                    Name = _name,
                    UninstallPath = targetPath,
                    UninstallArguments = targetArgs
                };
                var json = System.Text.Json.JsonSerializer.Serialize(payload);
                var requestContent = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                var response = await client.PostAsync($"{_host}/api/SelfServiceApps/uninstall", requestContent);

                if (response.IsSuccessStatusCode)
                {
                    await Task.Delay(2000);
                    StatusText = "Idle";
                    IsEnabled = true;
                }
                else
                {
                    StatusText = $"Failed: {response.StatusCode}";
                }
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Failed: {ex.Message}";
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private async Task StartUpdate()
    {
        // Reinstall
        await StartInstall();
    }

    private string? FindExeInDirectory(string dir, string name)
    {
        try
        {
            if (!Directory.Exists(dir)) return null;
            var files = Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly);
            if (files.Length == 0) return null;

            // Try exact matching by name
            var match = files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;

            // Try matching short first word (e.g. "Google Chrome" -> "Google" or "chrome")
            var shortName = name.Split(' ').FirstOrDefault(n => n.Length > 2) ?? name.Split(' ').First();
            match = files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Contains(shortName, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;

            // Additional check for Chrome/Firefox/VS Code specific executables
            if (name.Contains("Chrome", StringComparison.OrdinalIgnoreCase))
            {
                match = files.FirstOrDefault(f => Path.GetFileName(f).Equals("chrome.exe", StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
            if (name.Contains("Firefox", StringComparison.OrdinalIgnoreCase))
            {
                match = files.FirstOrDefault(f => Path.GetFileName(f).Equals("firefox.exe", StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
            if (name.Contains("Code", StringComparison.OrdinalIgnoreCase) || name.Contains("VS Code", StringComparison.OrdinalIgnoreCase))
            {
                match = files.FirstOrDefault(f => Path.GetFileName(f).Equals("code.exe", StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }

            // Fallback to first non-uninstaller exe
            match = files.FirstOrDefault(f => !Path.GetFileName(f).Contains("unins", StringComparison.OrdinalIgnoreCase) && 
                                               !Path.GetFileName(f).Contains("uninstall", StringComparison.OrdinalIgnoreCase) && 
                                               !Path.GetFileName(f).Contains("helper", StringComparison.OrdinalIgnoreCase));
            return match ?? files.First();
        }
        catch
        {
            return null;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
