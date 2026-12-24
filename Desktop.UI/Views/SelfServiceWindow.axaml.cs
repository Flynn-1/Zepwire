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
using System.IO.Pipes;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;
using Zepwire.Desktop.Shared.Reactive;
using Zepwire.Shared;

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
            OnPropertyChanged(nameof(ShowLoadingState));
            OnPropertyChanged(nameof(ShowEmptyState));
        }
    }

    private bool _isLoading = true;
    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowLoadingState));
            OnPropertyChanged(nameof(ShowEmptyState));
        }
    }

    private bool _isSyncing = false;
    public bool IsSyncing
    {
        get => _isSyncing;
        set
        {
            if (_isSyncing == value) return;
            _isSyncing = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SyncButtonText));
        }
    }

    public string SyncButtonText => IsSyncing ? "Syncing..." : "Sync";
    public bool IsEmpty => FilteredApps == null || FilteredApps.Count == 0;
    public bool ShowLoadingState => IsLoading && IsEmpty;
    public bool ShowEmptyState => IsEmpty && !IsLoading;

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

    private string _lastUpdated = "Syncing...";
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

    private bool _isOfflineMode = false;
    public bool IsOfflineMode
    {
        get => _isOfflineMode;
        set
        {
            if (_isOfflineMode != value)
            {
                _isOfflineMode = value;
                OnPropertyChanged();
            }
        }
    }

    private static string GetCatalogCachePath()
    {
        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".zepwire", "cache");
        Directory.CreateDirectory(cacheDir);
        return Path.Combine(cacheDir, "self-service-catalog.json");
    }

    private sealed class FeaturedSlide
    {
        public AppModelItem? App { get; set; }
        public string BadgeText { get; set; } = "FEATURED APP";
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string? ButtonText { get; set; }
        public string? ActionUrl { get; set; }
    }

    private List<string> _featuredAppIds = new();
    private List<FeaturedSlide> _customBannerSlides = new();
    private int _featuredAutoRotateSeconds = 6;
    private string _featuredBadgeText = "FEATURED APP";
    private string _featuredGradientStart = "#007AFF";
    private string _featuredGradientEnd = "#0055D4";
    private Avalonia.Media.Imaging.Bitmap? _featuredBackgroundBitmap;
    private int _featuredIndex = 0;
    private bool _isFeaturedHovered = false;
    private bool _isFeaturedAnimating = false;
    private double _featuredSlideOffset = 0;
    private double _featuredBackCardOffset = 0;
    private double _featuredSlideScale = 1.0;
    private double _featuredSlideOpacity = 1.0;
    private Avalonia.Threading.DispatcherTimer? _featuredTimer;

    public double FeaturedSlideOffset
    {
        get => _featuredSlideOffset;
        set { _featuredSlideOffset = value; OnPropertyChanged(); }
    }

    public double FeaturedBackCardOffset
    {
        get => _featuredBackCardOffset;
        set { _featuredBackCardOffset = value; OnPropertyChanged(); }
    }

    public double FeaturedSlideScale
    {
        get => _featuredSlideScale;
        set { _featuredSlideScale = value; OnPropertyChanged(); }
    }

    public double FeaturedSlideOpacity
    {
        get => _featuredSlideOpacity;
        set { _featuredSlideOpacity = value; OnPropertyChanged(); }
    }

    public Avalonia.Media.Imaging.Bitmap? FeaturedBackgroundBitmap
    {
        get => _featuredBackgroundBitmap;
        set
        {
            _featuredBackgroundBitmap = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFeaturedBackgroundImage));
        }
    }

    public bool HasFeaturedBackgroundImage => _featuredBackgroundBitmap != null;

    public IBrush FeaturedBackgroundBrush
    {
        get
        {
            Color start = Color.Parse("#007AFF");
            Color end = Color.Parse("#0055D4");
            try { start = Color.Parse(_featuredGradientStart); } catch { }
            try { end = Color.Parse(_featuredGradientEnd); } catch { }
            return new LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(1, 1, Avalonia.RelativeUnit.Relative),
                GradientStops = new GradientStops
                {
                    new GradientStop(start, 0.0),
                    new GradientStop(end, 1.0)
                }
            };
        }
    }

    private List<FeaturedSlide> GetFeaturedSlides()
    {
        var slides = new List<FeaturedSlide>();
        if (_featuredAppIds.Count > 0)
        {
            foreach (var id in _featuredAppIds)
            {
                var found = Apps.FirstOrDefault(a => string.Equals(a.AppId, id, StringComparison.OrdinalIgnoreCase));
                if (found != null)
                {
                    slides.Add(new FeaturedSlide
                    {
                        App = found,
                        BadgeText = _featuredBadgeText,
                        Title = found.Name,
                        Subtitle = found.Description
                    });
                }
            }
        }
        foreach (var banner in _customBannerSlides)
        {
            slides.Add(banner);
        }
        if (slides.Count == 0)
        {
            var fallback = Apps.FirstOrDefault(a => a.IsUpdateAvailable) ?? Apps.FirstOrDefault();
            if (fallback != null)
            {
                slides.Add(new FeaturedSlide
                {
                    App = fallback,
                    BadgeText = _featuredBadgeText,
                    Title = fallback.Name,
                    Subtitle = fallback.Description
                });
            }
        }
        return slides;
    }

    private FeaturedSlide? CurrentFeaturedSlide
    {
        get
        {
            var list = GetFeaturedSlides();
            if (list.Count == 0) return null;
            var idx = ((_featuredIndex % list.Count) + list.Count) % list.Count;
            return list[idx];
        }
    }

    public AppModelItem? FeaturedApp => CurrentFeaturedSlide?.App;
    public bool IsFeaturedAppSlide => CurrentFeaturedSlide?.App != null;
    public bool HasMultipleFeatured => GetFeaturedSlides().Count > 1;
    public string FeaturedBadgeLabel => CurrentFeaturedSlide?.BadgeText ?? _featuredBadgeText;
    public string FeaturedTitleText => CurrentFeaturedSlide?.Title ?? string.Empty;
    public string FeaturedSubtitleText => CurrentFeaturedSlide?.Subtitle ?? string.Empty;
    public bool ShowFeaturedActionButton => IsFeaturedAppSlide || !string.IsNullOrWhiteSpace(CurrentFeaturedSlide?.ButtonText);

    public string FeaturedCounterText
    {
        get
        {
            var list = GetFeaturedSlides();
            if (list.Count <= 1) return "";
            var idx = ((_featuredIndex % list.Count) + list.Count) % list.Count;
            return $"{idx + 1} / {list.Count}";
        }
    }

    public bool HasFeaturedApp => !IsEmpty && CurrentFeaturedSlide != null;
    public string FeaturedAppButtonText
    {
        get
        {
            var s = CurrentFeaturedSlide;
            if (s?.App != null)
                return s.App.IsUpdateAvailable ? "UPDATE NOW" : (s.App.IsInstalled ? "OPEN" : "GET NOW");
            return s?.ButtonText ?? string.Empty;
        }
    }

    public string FeaturedAppVersionText => FeaturedApp != null ? (string.IsNullOrEmpty(FeaturedApp.Version) ? "" : $"Version {FeaturedApp.Version}") : "";
    public bool HasFeaturedVersion => !string.IsNullOrWhiteSpace(FeaturedAppVersionText);

    private void NotifyFeaturedChanged()
    {
        OnPropertyChanged(nameof(FeaturedApp));
        OnPropertyChanged(nameof(IsFeaturedAppSlide));
        OnPropertyChanged(nameof(HasFeaturedApp));
        OnPropertyChanged(nameof(HasMultipleFeatured));
        OnPropertyChanged(nameof(FeaturedBadgeLabel));
        OnPropertyChanged(nameof(FeaturedTitleText));
        OnPropertyChanged(nameof(FeaturedSubtitleText));
        OnPropertyChanged(nameof(ShowFeaturedActionButton));
        OnPropertyChanged(nameof(FeaturedCounterText));
        OnPropertyChanged(nameof(FeaturedAppButtonText));
        OnPropertyChanged(nameof(FeaturedAppVersionText));
        OnPropertyChanged(nameof(HasFeaturedVersion));
        OnPropertyChanged(nameof(FeaturedBackgroundBrush));
    }

    private void ResetFeaturedTimer()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_featuredTimer != null)
            {
                _featuredTimer.Stop();
                _featuredTimer = null;
            }
            if (_featuredAutoRotateSeconds <= 0 || GetFeaturedSlides().Count <= 1) return;

            _featuredTimer = new Avalonia.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(_featuredAutoRotateSeconds)
            };
            _featuredTimer.Tick += async (_, _) =>
            {
                if (_isFeaturedHovered) return;
                await StepFeaturedAsync(1);
            };
            _featuredTimer.Start();
        });
    }

    private async Task StepFeaturedAsync(int delta)
    {
        var list = GetFeaturedSlides();
        if (list.Count <= 1 || _isFeaturedAnimating) return;

        _isFeaturedAnimating = true;
        try
        {
            FeaturedSlideOpacity = 0.0;
            FeaturedSlideOffset = delta > 0 ? -18 : 18;
            FeaturedSlideScale = 0.96;
            FeaturedBackCardOffset = -6;
            await Task.Delay(170);

            _featuredIndex = (((_featuredIndex + delta) % list.Count) + list.Count) % list.Count;
            FeaturedSlideOffset = delta > 0 ? 18 : -18;
            FeaturedBackCardOffset = 0;
            NotifyFeaturedChanged();

            await Task.Delay(20);
            FeaturedSlideOffset = 0;
            FeaturedSlideScale = 1.0;
            FeaturedSlideOpacity = 1.0;
        }
        finally
        {
            _isFeaturedAnimating = false;
        }
    }

    private void OnFeaturedPointerEntered(object? sender, Avalonia.Input.PointerEventArgs e) => _isFeaturedHovered = true;
    private void OnFeaturedPointerExited(object? sender, Avalonia.Input.PointerEventArgs e) => _isFeaturedHovered = false;
    private async void OnFeaturedWheelChanged(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (GetFeaturedSlides().Count <= 1) return;
        if (Math.Abs(e.Delta.Y) > 0.1)
        {
            e.Handled = true;
            await StepFeaturedAsync(e.Delta.Y < 0 ? 1 : -1);
        }
    }

    private void OnFeaturedActionClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var slide = CurrentFeaturedSlide;
        if (slide?.App != null)
        {
            slide.App.InstallCommand?.Execute(null);
        }
        else if (!string.IsNullOrWhiteSpace(slide?.ActionUrl))
        {
            try
            {
                if (OperatingSystem.IsMacOS())
                {
                    var psi = new ProcessStartInfo { FileName = "/usr/bin/open", UseShellExecute = false };
                    psi.ArgumentList.Add(slide.ActionUrl);
                    Process.Start(psi);
                }
                else
                {
                    Process.Start(new ProcessStartInfo(slide.ActionUrl) { UseShellExecute = true });
                }
            }
            catch { }
        }
    }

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

    public void OnSyncNowClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (IsSyncing) return;
        _ = Task.Run(async () => await LoadAppsFromServer());
    }

    public void OnRestartNowClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (Zepwire.Desktop.Native.Windows.Win32Interop.IsCurrentProcessSystem())
            {
                return;
            }
            if (OperatingSystem.IsWindows())
            {
                var shutdownPsi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shutdown.exe"),
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                shutdownPsi.ArgumentList.Add("/r");
                shutdownPsi.ArgumentList.Add("/t");
                shutdownPsi.ArgumentList.Add("0");
                shutdownPsi.ArgumentList.Add("/f");
                Process.Start(shutdownPsi);
            }
            else if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                var shutdownPsi = new ProcessStartInfo
                {
                    FileName = "/usr/bin/sudo",
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                shutdownPsi.ArgumentList.Add("/sbin/shutdown");
                shutdownPsi.ArgumentList.Add("-r");
                shutdownPsi.ArgumentList.Add("now");
                Process.Start(shutdownPsi);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to restart device: {ex.Message}");
        }
    }

    public sealed class SelfServiceIpcResult
    {
        public bool Ok { get; set; }
        public int StatusCode { get; set; }
        public string? Body { get; set; }
        public string? Error { get; set; }
    }

    public static async Task<SelfServiceIpcResult> SendSelfServiceIpcAsync(object request)
    {
        try
        {
            var endpoint = AppConstants.ResolveSelfServiceIpcEndpoint();
            using var pipe = new NamedPipeClientStream(".", endpoint, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(3000);

            using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            var responseLine = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(responseLine))
            {
                return new SelfServiceIpcResult { Ok = false, StatusCode = 502, Error = "Empty response from agent IPC." };
            }

            return JsonSerializer.Deserialize<SelfServiceIpcResult>(
                responseLine,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? new SelfServiceIpcResult { Ok = false, StatusCode = 502, Error = "Invalid IPC response." };
        }
        catch (Exception ex)
        {
            return new SelfServiceIpcResult { Ok = false, StatusCode = 503, Error = ex.Message };
        }
    }

    // ME-2 · ViewModel reference for MVVM migration
    public ISelfServiceWindowViewModel? ViewModel { get; set; }

    public SelfServiceWindow()
    {
        InitializeComponent();
        DataContext = this;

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

        var autoRefreshTimer = new Avalonia.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        autoRefreshTimer.Tick += async (_, _) =>
        {
            if (!IsAnyInstalling)
            {
                await LoadAppsFromServer();
            }
        };
        autoRefreshTimer.Start();
        Closed += (_, _) => autoRefreshTimer.Stop();

        if (OperatingSystem.IsMacOS())
        {
            try
            {
                const string localBrandPng = "/Library/Application Support/Zepwire/Branding/brand-icon.png";
                if (File.Exists(localBrandPng))
                {
                    var brandBytes = File.ReadAllBytes(localBrandPng);
                    if (brandBytes.Length > 0)
                    {
                        using var ms = new MemoryStream(brandBytes);
                        Icon = new Avalonia.Controls.WindowIcon(ms);
                        ms.Position = 0;
                        BrandingLogo = new Avalonia.Media.Imaging.Bitmap(ms);
                    }
                }
            }
            catch { }
        }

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
                if (Uri.TryCreate(foundHost, UriKind.Absolute, out var hostUri) &&
                    hostUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
                    hostUri.Port == 5001)
                {
                    foundHost = $"https://{hostUri.Host}:5001";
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
        return string.Empty;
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
                var defaultsPsi = new ProcessStartInfo
                {
                    FileName = "/usr/bin/defaults",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                defaultsPsi.ArgumentList.Add("read");
                defaultsPsi.ArgumentList.Add(plistPath);
                defaultsPsi.ArgumentList.Add("CFBundleShortVersionString");
                using var p = Process.Start(defaultsPsi);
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
            var duPsi = new ProcessStartInfo
            {
                FileName = "/usr/bin/du",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            duPsi.ArgumentList.Add("-sk");
            duPsi.ArgumentList.Add(appBundlePath);
            using var p = Process.Start(duPsi);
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
        if (IsSyncing) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsSyncing = true;
            LastUpdated = "Syncing...";
        });
        try
        {
            var config = GetServerConfig();
            var (localOs, localArch) = GetLocalOsAndArch();

            if (Apps.Count == 0)
            {
                var cachePath = GetCatalogCachePath();
                if (File.Exists(cachePath))
                {
                    try
                    {
                        var cachedJson = await File.ReadAllTextAsync(cachePath);
                        if (!string.IsNullOrWhiteSpace(cachedJson))
                        {
                            PopulateAppsFromJson(cachedJson, config, localOs, localArch, offline: true, keepSyncingLabel: true);
                        }
                    }
                    catch { }
                }
            }

            var ipcResponse = await SendSelfServiceIpcAsync(new
            {
                Action = "list",
                Os = localOs,
                Arch = localArch
            });

            if (!ipcResponse.Ok)
            {
                await Task.Delay(400);
                ipcResponse = await SendSelfServiceIpcAsync(new
                {
                    Action = "list",
                    Os = localOs,
                    Arch = localArch
                });
            }

            if (ipcResponse.Ok && !string.IsNullOrWhiteSpace(ipcResponse.Body))
            {
                try
                {
                    await File.WriteAllTextAsync(GetCatalogCachePath(), ipcResponse.Body);
                }
                catch { }
                try
                {
                    var featRes = await SendSelfServiceIpcAsync(new { Action = "featured" });
                    if (featRes.Ok && !string.IsNullOrWhiteSpace(featRes.Body))
                    {
                        using var fDoc = System.Text.Json.JsonDocument.Parse(featRes.Body);
                        var fRoot = fDoc.RootElement;
                        var ids = new List<string>();
                        if ((fRoot.TryGetProperty("featuredAppIds", out var arr) || fRoot.TryGetProperty("FeaturedAppIds", out arr)) &&
                            arr.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var el in arr.EnumerateArray())
                            {
                                var s = el.GetString();
                                if (!string.IsNullOrWhiteSpace(s)) ids.Add(s);
                            }
                        }
                        var secs = 6;
                        if (fRoot.TryGetProperty("autoRotateSeconds", out var secEl) || fRoot.TryGetProperty("AutoRotateSeconds", out secEl))
                        {
                            secs = secEl.GetInt32();
                        }
                        _featuredAppIds = ids;
                        _featuredAutoRotateSeconds = secs;
                        if (fRoot.TryGetProperty("badgeText", out var bEl) || fRoot.TryGetProperty("BadgeText", out bEl))
                            _featuredBadgeText = string.IsNullOrWhiteSpace(bEl.GetString()) ? "FEATURED APP" : bEl.GetString()!;
                        if (fRoot.TryGetProperty("gradientStart", out var gsEl) || fRoot.TryGetProperty("GradientStart", out gsEl))
                            _featuredGradientStart = string.IsNullOrWhiteSpace(gsEl.GetString()) ? "#007AFF" : gsEl.GetString()!;
                        if (fRoot.TryGetProperty("gradientEnd", out var geEl) || fRoot.TryGetProperty("GradientEnd", out geEl))
                            _featuredGradientEnd = string.IsNullOrWhiteSpace(geEl.GetString()) ? "#0055D4" : geEl.GetString()!;

                        var banners = new List<FeaturedSlide>();
                        if ((fRoot.TryGetProperty("customBanners", out var cbArr) || fRoot.TryGetProperty("CustomBanners", out cbArr)) &&
                            cbArr.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var bItem in cbArr.EnumerateArray())
                            {
                                var title = bItem.TryGetProperty("title", out var tEl) || bItem.TryGetProperty("Title", out tEl) ? tEl.GetString() ?? "" : "";
                                if (string.IsNullOrWhiteSpace(title)) continue;
                                banners.Add(new FeaturedSlide
                                {
                                    BadgeText = bItem.TryGetProperty("badgeText", out var bbEl) || bItem.TryGetProperty("BadgeText", out bbEl) ? (bbEl.GetString() ?? "ANNOUNCEMENT") : "ANNOUNCEMENT",
                                    Title = title,
                                    Subtitle = bItem.TryGetProperty("subtitle", out var bsEl) || bItem.TryGetProperty("Subtitle", out bsEl) ? (bsEl.GetString() ?? "") : "",
                                    ButtonText = bItem.TryGetProperty("buttonText", out var bbtEl) || bItem.TryGetProperty("ButtonText", out bbtEl) ? bbtEl.GetString() : null,
                                    ActionUrl = bItem.TryGetProperty("actionUrl", out var bauEl) || bItem.TryGetProperty("ActionUrl", out bauEl) ? bauEl.GetString() : null
                                });
                            }
                        }
                        _customBannerSlides = banners;

                        string? bgUrl = fRoot.TryGetProperty("backgroundImageUrl", out var bgEl) || fRoot.TryGetProperty("BackgroundImageUrl", out bgEl)
                            ? bgEl.GetString()
                            : null;
                        if (!string.IsNullOrWhiteSpace(bgUrl))
                        {
                            try
                            {
                                var fullBg = bgUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                                    ? bgUrl
                                    : $"{config.Host.TrimEnd('/')}{bgUrl}";
                                using var hc = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                                var imgBytes = await hc.GetByteArrayAsync(fullBg);
                                using var ms = new MemoryStream(imgBytes);
                                var bmp = new Avalonia.Media.Imaging.Bitmap(ms);
                                Avalonia.Threading.Dispatcher.UIThread.Post(() => FeaturedBackgroundBitmap = bmp);
                            }
                            catch
                            {
                                Avalonia.Threading.Dispatcher.UIThread.Post(() => FeaturedBackgroundBitmap = null);
                            }
                        }
                        else
                        {
                            Avalonia.Threading.Dispatcher.UIThread.Post(() => FeaturedBackgroundBitmap = null);
                        }
                    }
                }
                catch { }
                PopulateAppsFromJson(ipcResponse.Body, config, localOs, localArch, offline: false);
                ResetFeaturedTimer();
            }
            else if (Apps.Count == 0)
            {
                var cachePath = GetCatalogCachePath();
                if (File.Exists(cachePath))
                {
                    var cached = await File.ReadAllTextAsync(cachePath);
                    if (!string.IsNullOrWhiteSpace(cached))
                    {
                        PopulateAppsFromJson(cached, config, localOs, localArch, offline: true);
                        return;
                    }
                }
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    IsOfflineMode = true;
                    LastUpdated = $"{DateTime.Now:MM/dd/yyyy hh:mm:ss tt} (Offline)";
                });
            }
            else
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    IsOfflineMode = true;
                    LastUpdated = $"{DateTime.Now:MM/dd/yyyy hh:mm:ss tt} (Offline Cache)";
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to load apps dynamically: {ex.Message}");
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                IsOfflineMode = true;
                LastUpdated = $"{DateTime.Now:MM/dd/yyyy hh:mm:ss tt} (Offline Cache)";
            });
        }
        finally
        {
            var elapsed = sw.ElapsedMilliseconds;
            if (elapsed < 600)
            {
                await Task.Delay((int)(600 - elapsed));
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                IsLoading = false;
                IsSyncing = false;
            });
        }
    }

    private void PopulateAppsFromJson(
        string content,
        (string Host, string DeviceId, string OrganizationId) config,
        string localOs,
        string localArch,
        bool offline,
        bool keepSyncingLabel = false)
    {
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
                string version = !string.IsNullOrEmpty(installInfo.Version) && installInfo.Version != "Unknown"
                    ? installInfo.Version
                    : serverVersion;
                if (string.IsNullOrEmpty(version))
                {
                    version = installInfo.IsInstalled ? "1.0.0" : "";
                }

                string initialStatus = installInfo.IsInstalled ? "Installed" : "Idle";
                if (!offline && installInfo.IsInstalled && !string.IsNullOrEmpty(serverVersion) && !string.IsNullOrEmpty(installInfo.Version))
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
                string lastUpdated = offline ? "Cached" : "Recent";

                var appId = element.TryGetProperty("id", out var idProp) || element.TryGetProperty("ID", out idProp) ? idProp.GetString() ?? "" : "";
                var iconUrl = element.TryGetProperty("iconUrl", out var iuProp) || element.TryGetProperty("IconUrl", out iuProp) ? iuProp.GetString() ?? "" : "";

                var appItem = new AppModelItem(name, description, downloadUrl, uninstallPath, uninstallArguments, sha256Hash, config.Host, config.DeviceId, rawCategory, version, size, lastUpdated, initialStatus, iconUrl, appId, installInfo.InstallLocation);
                loadedApps.Add(appItem);
            }
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsOfflineMode = offline;
            Apps.Clear();
            foreach (var app in loadedApps)
            {
                AddAppItem(app);
            }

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
            LastUpdated = keepSyncingLabel
                ? "Syncing..."
                : (offline
                    ? $"{DateTime.Now:MM/dd/yyyy hh:mm:ss tt} (Offline Cache)"
                    : DateTime.Now.ToString("MM/dd/yyyy hh:mm:ss tt"));
            UpdateTabCounts();
            RefreshFilteredList();
        });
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
        NotifyFeaturedChanged();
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
    public string AppId => _appId;
    public string Version => _version;
    public bool HasVersion => !string.IsNullOrWhiteSpace(_version);
    public string Size => _size;
    public bool HasSize => !string.IsNullOrWhiteSpace(_size);
    public bool ShowMetaSeparator => HasVersion && HasSize;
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

                // If server doesn't already have this icon, submit it to the global spoof-safe App Icon Library
                if (string.IsNullOrEmpty(_iconUrl) && !string.IsNullOrEmpty(_host))
                {
                    var capturedAppPath = foundAppPath;
                    Task.Run(async () =>
                    {
                        try
                        {
                            const int maxUploadBytes = 128 * 1024;
                            var bytes = await File.ReadAllBytesAsync(localCachePng);

                            // Progressive resize fallback if a 128px PNG is still > 128 KB
                            foreach (var fallbackPx in new[] { 96, 64 })
                            {
                                if (bytes.Length <= maxUploadBytes) break;
                                var resizePsi = new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = "/usr/bin/sips",
                                    ArgumentList = { "-s", "format", "png", icnsPath, "--resampleWidth", fallbackPx.ToString(), "--out", localCachePng },
                                    RedirectStandardOutput = true,
                                    RedirectStandardError = true,
                                    UseShellExecute = false,
                                    CreateNoWindow = true
                                };
                                using var resizeProc = System.Diagnostics.Process.Start(resizePsi);
                                resizeProc?.WaitForExit(3000);
                                if (File.Exists(localCachePng))
                                {
                                    bytes = await File.ReadAllBytesAsync(localCachePng);
                                }
                            }

                            if (bytes.Length == 0 || bytes.Length > maxUploadBytes)
                            {
                                Debug.WriteLine($"Skipping global icon upload for '{_name}': resized PNG is {bytes.Length} bytes.");
                                return;
                            }

                            string? bundleId = null;
                            try
                            {
                                var plistPath = Path.Combine(capturedAppPath, "Contents", "Info.plist");
                                if (File.Exists(plistPath))
                                {
                                    var plPsi = new System.Diagnostics.ProcessStartInfo
                                    {
                                        FileName = "/usr/bin/defaults",
                                        ArgumentList = { "read", plistPath, "CFBundleIdentifier" },
                                        RedirectStandardOutput = true,
                                        RedirectStandardError = true,
                                        UseShellExecute = false,
                                        CreateNoWindow = true
                                    };
                                    using var plProc = System.Diagnostics.Process.Start(plPsi);
                                    if (plProc != null)
                                    {
                                        var outText = await plProc.StandardOutput.ReadToEndAsync();
                                        plProc.WaitForExit(2000);
                                        if (plProc.ExitCode == 0 && !string.IsNullOrWhiteSpace(outText))
                                        {
                                            bundleId = outText.Trim();
                                        }
                                    }
                                }
                            }
                            catch { }

                            var base64 = Convert.ToBase64String(bytes);
                            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
                            var payload = new
                            {
                                AppName = _name,
                                BundleId = bundleId,
                                SourceOS = "macOS",
                                IconBase64 = base64
                            };
                            var json = System.Text.Json.JsonSerializer.Serialize(payload);
                            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                            var resp = await client.PostAsync($"{_host.TrimEnd('/')}/api/AppIcons/submit", content);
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
            OnPropertyChanged(nameof(IsFailed));
            OnPropertyChanged(nameof(ShowAvailableBadge));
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
        get => _isDownloading ||
               StatusText.Contains("Deploying", StringComparison.OrdinalIgnoreCase) ||
               StatusText.Contains("Downloading", StringComparison.OrdinalIgnoreCase) ||
               StatusText.Contains("Verifying", StringComparison.OrdinalIgnoreCase) ||
               StatusText.Contains("Queued", StringComparison.OrdinalIgnoreCase) ||
               StatusText.Contains("Installing", StringComparison.OrdinalIgnoreCase) ||
               StatusText.Contains("Uninstalling", StringComparison.OrdinalIgnoreCase) ||
               StatusText.Contains("Connecting", StringComparison.OrdinalIgnoreCase);
        set 
        { 
            _isDownloading = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(ButtonText)); 
            OnPropertyChanged(nameof(IsInstalling));
            OnPropertyChanged(nameof(IsInstalled));
            OnPropertyChanged(nameof(IsFailed));
            OnPropertyChanged(nameof(ShowAvailableBadge));
            OnPropertyChanged(nameof(ShowInstallButton));
            OnPropertyChanged(nameof(ShowOpenButton));
        }
    }

    public bool IsInstalling => IsDownloading;
    public bool IsFailed => StatusText.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && !IsInstalling;
    public int InstallProgress => (int)Progress;
    public string InstallProgressText => $"{InstallProgress}%";
    public bool IsInstalled => (StatusText.Equals("Installed", StringComparison.OrdinalIgnoreCase) || StatusText.Equals("Active", StringComparison.OrdinalIgnoreCase)) && !IsInstalling;
    public bool ShowInstallButton => !IsInstalled && !IsInstalling && !IsUpdateAvailable;
    public bool ShowAvailableBadge => ShowInstallButton && !IsFailed;
    public bool ShowOpenButton => IsInstalled && !IsInstalling;
    public string ActionText => StatusText.Equals("Update Available", StringComparison.OrdinalIgnoreCase) ? "Update" : "Install";

    public bool CanInstall => StatusText.Equals("Idle", StringComparison.OrdinalIgnoreCase) || StatusText.StartsWith("Failed", StringComparison.OrdinalIgnoreCase);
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
                        var openPsi = new ProcessStartInfo
                        {
                            FileName = "/usr/bin/open",
                            UseShellExecute = false
                        };
                        openPsi.ArgumentList.Add(InstallLocation);
                        Process.Start(openPsi);
                        return;
                    }
                    try
                    {
                        var openAppPsi = new ProcessStartInfo
                        {
                            FileName = "/usr/bin/open",
                            UseShellExecute = false
                        };
                        openAppPsi.ArgumentList.Add("-a");
                        openAppPsi.ArgumentList.Add(_name);
                        Process.Start(openAppPsi);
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

                if (Zepwire.Desktop.Native.Windows.Win32Interop.IsCurrentProcessSystem())
                {
                    return;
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

            // Real elevated installation via authenticated local Agent IPC -> server delegation
            var ipcInstallRes = await SelfServiceWindow.SendSelfServiceIpcAsync(new
            {
                Action = "install",
                AppId = _appId,
                AppName = _name
            });

            if (ipcInstallRes.Ok)
            {
                StatusText = "Queued...";
                int noProgressUpdates = 0;
                bool completed = false;
                while (noProgressUpdates < 180)
                {
                    await Task.Delay(1000);
                    try
                    {
                        var progressIpc = await SelfServiceWindow.SendSelfServiceIpcAsync(new
                        {
                            Action = "progress",
                            AppName = _name
                        });
                        if (progressIpc.Ok && !string.IsNullOrWhiteSpace(progressIpc.Body))
                        {
                            using var doc = System.Text.Json.JsonDocument.Parse(progressIpc.Body);
                            var root = doc.RootElement;
                            var state = root.TryGetProperty("state", out var stEl) || root.TryGetProperty("State", out stEl)
                                ? (stEl.GetString() ?? string.Empty).ToLowerInvariant()
                                : string.Empty;
                            var p = root.TryGetProperty("progress", out var pEl) || root.TryGetProperty("Progress", out pEl)
                                ? pEl.GetInt32()
                                : (int)Progress;
                            var err = root.TryGetProperty("error", out var errEl) || root.TryGetProperty("Error", out errEl)
                                ? errEl.GetString()
                                : null;

                            Progress = p;
                            noProgressUpdates = 0;

                            if (state == "queued")
                            {
                                StatusText = "Queued...";
                            }
                            else if (state == "downloading")
                            {
                                StatusText = p > 0 ? $"Downloading... {p}%" : "Downloading...";
                            }
                            else if (state == "verifying")
                            {
                                StatusText = "Verifying...";
                            }
                            else if (state == "installing")
                            {
                                StatusText = "Installing...";
                            }
                            else if (state == "installed")
                            {
                                StatusText = "Installed";
                                IsEnabled = false;
                                completed = true;
                                Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Installation Complete", $"{_name} has been successfully installed.");
                                break;
                            }
                            else if (state == "failed")
                            {
                                var reason = string.IsNullOrWhiteSpace(err) ? "Installation failed." : err;
                                StatusText = $"Failed: {reason}";
                                IsEnabled = true;
                                completed = true;
                                Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Installation Failed", $"{_name}: {reason}");
                                break;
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

                if (!completed)
                {
                    StatusText = "Failed: Timed out waiting for agent status.";
                    IsEnabled = true;
                    Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Installation Failed", $"{_name}: Timed out waiting for agent.");
                }
            }
            else
            {
                var errMsg = string.IsNullOrWhiteSpace(ipcInstallRes.Error) ? $"{ipcInstallRes.StatusCode}" : ipcInstallRes.Error;
                StatusText = $"Failed: {errMsg}";
                IsEnabled = true;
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

            if (!OperatingSystem.IsMacOS() && string.IsNullOrWhiteSpace(_uninstallPath))
            {
                StatusText = "Failed: Uninstall path not found";
                IsEnabled = true;
                IsDownloading = false;
                return;
            }

            var ipcUninstallRes = await SelfServiceWindow.SendSelfServiceIpcAsync(new
            {
                Action = "uninstall",
                AppId = _appId,
                AppName = _name
            });

            if (ipcUninstallRes.Ok)
            {
                int noProgressUpdates = 0;
                bool completed = false;
                while (noProgressUpdates < 120)
                {
                    await Task.Delay(1000);
                    try
                    {
                        var progressIpc = await SelfServiceWindow.SendSelfServiceIpcAsync(new
                        {
                            Action = "progress",
                            AppName = _name
                        });
                        if (progressIpc.Ok && !string.IsNullOrWhiteSpace(progressIpc.Body))
                        {
                            using var doc = System.Text.Json.JsonDocument.Parse(progressIpc.Body);
                            var root = doc.RootElement;
                            var state = root.TryGetProperty("state", out var stEl) || root.TryGetProperty("State", out stEl)
                                ? (stEl.GetString() ?? string.Empty).ToLowerInvariant()
                                : string.Empty;
                            var err = root.TryGetProperty("error", out var errEl) || root.TryGetProperty("Error", out errEl)
                                ? errEl.GetString()
                                : null;

                            noProgressUpdates = 0;
                            if (state == "uninstalling")
                            {
                                StatusText = "Uninstalling...";
                            }
                            else if (state == "uninstalled")
                            {
                                StatusText = "Idle";
                                Progress = 0;
                                IsEnabled = true;
                                completed = true;
                                Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Uninstall Complete", $"{_name} has been removed.");
                                break;
                            }
                            else if (state == "failed")
                            {
                                var reason = string.IsNullOrWhiteSpace(err) ? "Uninstall failed." : err;
                                StatusText = $"Failed: {reason}";
                                IsEnabled = true;
                                completed = true;
                                Zepwire.Desktop.UI.App.ShowNotificationAction?.Invoke("Uninstall Failed", $"{_name}: {reason}");
                                break;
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

                if (!completed)
                {
                    StatusText = "Failed: Timed out waiting for uninstall.";
                    IsEnabled = true;
                }
            }
            else
            {
                var errMsg = string.IsNullOrWhiteSpace(ipcUninstallRes.Error) ? $"{ipcUninstallRes.StatusCode}" : ipcUninstallRes.Error;
                StatusText = $"Failed: {errMsg}";
                IsEnabled = true;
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
