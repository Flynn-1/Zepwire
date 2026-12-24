using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Zepwire.Desktop.UI.Views;

public partial class AboutWindow : Window, INotifyPropertyChanged
{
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
    public bool ShowDefaultIcon => BrandingLogo == null;

    private string _productName = "Zepwire Agent";
    public string ProductName
    {
        get => _productName;
        set { _productName = value; OnPropertyChanged(); }
    }

    private string _deviceId = "";
    public string DeviceId
    {
        get => _deviceId;
        set { _deviceId = value; OnPropertyChanged(); }
    }

    public AboutWindow()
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
        
        var version = typeof(AboutWindow).Assembly.GetName().Version;
        VersionText.Text = $"Version {version?.ToString() ?? "7.8.0"}";

        try
        {
            var config = SelfServiceWindow.GetServerConfig();
            if (!string.IsNullOrEmpty(config.DeviceId))
            {
                DeviceId = config.DeviceId;
            }
        }
        catch { }

        try
        {
            var uri = new System.Uri("avares://Desktop.UI/Assets/ZepwireIcon.png");
            if (Avalonia.Platform.AssetLoader.Exists(uri))
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(uri);
                BrandingLogo = new Avalonia.Media.Imaging.Bitmap(stream);
            }
        }
        catch { }

        try
        {
            var brandingProvider = Zepwire.Desktop.Shared.StaticServiceProvider.Instance?.GetService(typeof(Zepwire.Desktop.Shared.Services.IBrandingProvider)) as Zepwire.Desktop.Shared.Services.IBrandingProvider;
            if (brandingProvider != null)
            {
                var branding = brandingProvider.CurrentBranding;
                if (!string.IsNullOrWhiteSpace(branding?.Product))
                {
                    ProductName = branding.Product;
                    Title = $"About {branding.Product}";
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
            }
        }
        catch { }

        if (OperatingSystem.IsMacOS())
        {
            try
            {
                const string localSquirclePng = "/Library/Application Support/Zepwire/Branding/brand-icon-squircle.png";
                const string localBrandPng = "/Library/Application Support/Zepwire/Branding/brand-icon.png";
                var iconPath = System.IO.File.Exists(localSquirclePng) ? localSquirclePng : localBrandPng;
                if (System.IO.File.Exists(iconPath))
                {
                    var brandBytes = System.IO.File.ReadAllBytes(iconPath);
                    if (brandBytes.Length > 0)
                    {
                        using var ms = new System.IO.MemoryStream(brandBytes);
                        Icon = new Avalonia.Controls.WindowIcon(ms);
                        ms.Position = 0;
                        BrandingLogo = new Avalonia.Media.Imaging.Bitmap(ms);
                    }
                }
                const string localBrandJson = "/Library/Application Support/Zepwire/Branding/brand.json";
                if (System.IO.File.Exists(localBrandJson))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(localBrandJson));
                    if (doc.RootElement.TryGetProperty("product", out var prod) && !string.IsNullOrWhiteSpace(prod.GetString()))
                    {
                        ProductName = prod.GetString()!;
                        Title = $"About {ProductName}";
                    }
                }
            }
            catch { }
        }
    }

    private void OpenPortal_Click(object? sender, RoutedEventArgs e)
    {
        // Try opening the portal or company website
        try
        {
            if (Zepwire.Desktop.Native.Windows.Win32Interop.IsCurrentProcessSystem())
            {
                return;
            }

            var hostUrl = "https://zepwire.com"; // Default fallback
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"Software\Zepwire");
                if (key?.GetValue("HostUrl") is string url && !string.IsNullOrWhiteSpace(url))
                {
                    hostUrl = url;
                }
            }

            if (!Uri.TryCreate(hostUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = uri.ToString(),
                UseShellExecute = true
            });
        }
        catch 
        { 
            // Ignore if browser fails to open
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    public new event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
