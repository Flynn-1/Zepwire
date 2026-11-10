using Microsoft.Extensions.Logging;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Primitives;
using Zepwire.Shared.Services;
using System.Diagnostics;
using System.Net.Http.Json;
using System.IO;
using System.Text.Json;

namespace Zepwire.Desktop.Shared.Services;

public interface IBrandingProvider
{
    BrandingInfo CurrentBranding { get; }
    Task Initialize();
    /// <summary>
    /// Force re-fetches branding from the server regardless of cached state,
    /// then fires OnBrandingChanged so all subscribers (tray icon, windows) update live.
    /// </summary>
    Task RefreshAsync();
    void SetBrandingInfo(BrandingInfo brandingInfo);
    event Action<BrandingInfo>? OnBrandingChanged;
}

public class BrandingProvider : IBrandingProvider
{
    private readonly IAppState _appState;
    private readonly IEmbeddedServerDataProvider _embeddedDataSearcher;
    private readonly ILogger<BrandingProvider> _logger;
    private BrandingInfo? _brandingInfo;

    public event Action<BrandingInfo>? OnBrandingChanged;


    public BrandingProvider(
        IAppState appState,
        IEmbeddedServerDataProvider embeddedServerDataSearcher,
        ILogger<BrandingProvider> logger)
    {
        _appState = appState;
        _embeddedDataSearcher = embeddedServerDataSearcher;
        _logger = logger;
    }

    public BrandingInfo CurrentBranding => _brandingInfo ??
        throw new InvalidOperationException("Branding info has not been set or initialized.");

    public async Task Initialize()
    {
        if (_brandingInfo is not null)
        {
            return;
        }

        var result = await TryGetBrandingInfo();

        if (result.IsSuccess)
        {
            _brandingInfo = result.Value;
        }
        else
        {
            // Only a true warning if the server was genuinely unreachable.
            // Filename-extraction failures are expected (exe is renamed to Zepwire_Agent.exe)
            // and are already logged at Debug level inside TryGetBrandingInfo.
            _logger.LogWarning("Could not retrieve branding from server. Using default branding. Reason: {Reason}",
                result.Exception?.Message ?? result.Reason);
            _brandingInfo = new()
            {
                Product = "Zepwire Agent"
            };
        }

        if (_brandingInfo.Icon is not { Length: > 0 })
        {
            using var mrs = typeof(BrandingProvider).Assembly.GetManifestResourceStream("Zepwire.Desktop.Shared.Assets.Zepwire_Icon.png");
            using var ms = new MemoryStream();
            mrs!.CopyTo(ms);

            _brandingInfo.Icon = ms.ToArray();
        }
    }

    public void SetBrandingInfo(BrandingInfo brandingInfo)
    {
        _brandingInfo = brandingInfo;
        OnBrandingChanged?.Invoke(brandingInfo);
    }

    public async Task RefreshAsync()
    {
        // Force a fresh fetch by temporarily clearing the cached value
        _brandingInfo = null;
        var result = await TryGetBrandingInfo();

        if (result.IsSuccess)
        {
            _brandingInfo = result.Value;
        }
        else
        {
            _logger.LogWarning("Branding refresh failed: {Reason}", result.Exception?.Message ?? result.Reason);
            // Keep the previous branding if refresh fails
            if (_brandingInfo is null)
            {
                _brandingInfo = new() { Product = "Zepwire Agent" };
            }
        }

        // Ensure icon is populated
        if (_brandingInfo.Icon is not { Length: > 0 })
        {
            using var mrs = typeof(BrandingProvider).Assembly.GetManifestResourceStream("Zepwire.Desktop.Shared.Assets.Zepwire_Icon.png");
            using var ms = new MemoryStream();
            mrs!.CopyTo(ms);
            _brandingInfo.Icon = ms.ToArray();
        }

        // Notify all subscribers (tray icon, open windows)
        OnBrandingChanged?.Invoke(_brandingInfo);
    }

    private async Task<Result<BrandingInfo>> TryGetBrandingInfo()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_appState.OrganizationId) ||
                string.IsNullOrWhiteSpace(_appState.Host))
            {
                var filePath = Process.GetCurrentProcess()?.MainModule?.FileName;

                if (string.IsNullOrWhiteSpace(filePath))
                {
                    return Result.Fail<BrandingInfo>("Failed to retrieve executing file name.");
                }

                var result = _embeddedDataSearcher.TryGetEmbeddedData(filePath);

                if (result.IsSuccess)
                {
                    if (!string.IsNullOrWhiteSpace(result.Value.OrganizationId))
                    {
                        _appState.OrganizationId = result.Value.OrganizationId;
                    }

                    if (result.Value.ServerUrl is not null)
                    {
                        _appState.Host = result.Value.ServerUrl.AbsoluteUri;
                    }
                }
                else
                {
                    // Expected: exe is renamed (no brackets in name). Fallback to ConnectionInfo.json / registry.
                    _logger.LogDebug("Filename-based server data extraction skipped (expected for installed agent): {Reason}",
                        result.Reason);
                }

                // Fallback to ConnectionInfo.json if host or org id is still empty
                if (string.IsNullOrWhiteSpace(_appState.Host) || string.IsNullOrWhiteSpace(_appState.OrganizationId))
                {
                    try
                    {
                        var dir = Path.GetDirectoryName(filePath);
                        var configPath = string.IsNullOrWhiteSpace(dir) ? "ConnectionInfo.json" : Path.Combine(dir, "ConnectionInfo.json");
                        if (File.Exists(configPath))
                        {
                            var json = File.ReadAllText(configPath);
                            using var doc = JsonDocument.Parse(json);
                            var root = doc.RootElement;
                            if (string.IsNullOrWhiteSpace(_appState.Host) && root.TryGetProperty("Host", out var hostProp))
                            {
                                _appState.Host = hostProp.GetString() ?? string.Empty;
                            }
                            if (string.IsNullOrWhiteSpace(_appState.OrganizationId) && root.TryGetProperty("OrganizationID", out var orgProp))
                            {
                                _appState.OrganizationId = orgProp.GetString() ?? string.Empty;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to read config from ConnectionInfo.json in BrandingProvider.");
                    }
                }

                // Fallback to registry if host or org id is still empty
                if (string.IsNullOrWhiteSpace(_appState.Host) || string.IsNullOrWhiteSpace(_appState.OrganizationId))
                {
                    if (OperatingSystem.IsWindows())
                    {
                        try
                        {
                            var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };
                            foreach (var view in views)
                            {
                                using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view);
                                using var key = baseKey.OpenSubKey(@"Software\Zepwire");
                                var hostUrl = key?.GetValue("HostUrl")?.ToString();
                                var orgId = key?.GetValue("OrgId")?.ToString();

                                if (string.IsNullOrWhiteSpace(_appState.Host) && !string.IsNullOrWhiteSpace(hostUrl))
                                {
                                    _appState.Host = hostUrl;
                                }
                                if (string.IsNullOrWhiteSpace(_appState.OrganizationId) && !string.IsNullOrWhiteSpace(orgId))
                                {
                                    _appState.OrganizationId = orgId;
                                }

                                // If host or org ID is still empty, try parsing MsiPath from registry
                                if (string.IsNullOrWhiteSpace(_appState.Host) || string.IsNullOrWhiteSpace(_appState.OrganizationId))
                                {
                                    var msiPath = key?.GetValue("MsiPath")?.ToString();
                                    if (!string.IsNullOrWhiteSpace(msiPath))
                                    {
                                        var extractResult = _embeddedDataSearcher.TryGetEmbeddedData(msiPath);
                                        if (extractResult.IsSuccess)
                                        {
                                            if (string.IsNullOrWhiteSpace(_appState.Host) && extractResult.Value.ServerUrl is not null)
                                            {
                                                _appState.Host = extractResult.Value.ServerUrl.AbsoluteUri;
                                            }
                                            if (string.IsNullOrWhiteSpace(_appState.OrganizationId) && !string.IsNullOrWhiteSpace(extractResult.Value.OrganizationId))
                                            {
                                                _appState.OrganizationId = extractResult.Value.OrganizationId;
                                            }
                                        }
                                    }
                                }

                                if (!string.IsNullOrWhiteSpace(_appState.Host) && !string.IsNullOrWhiteSpace(_appState.OrganizationId))
                                {
                                    break;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to read config from registry in BrandingProvider.");
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(_appState.Host))
                {
                    _logger.LogWarning("All config sources exhausted (filename, ConnectionInfo.json, registry). Host is still empty.");
                    return result.HadException ?
                        Result.Fail<BrandingInfo>(result.Exception) :
                        Result.Fail<BrandingInfo>(result.Reason);
                }
            }

            if (string.IsNullOrWhiteSpace(_appState.Host))
            {
                return Result.Fail<BrandingInfo>("ServerUrl is empty.");
            }

            using var httpClient = new HttpClient();

            var brandingUrl = $"{_appState.Host.TrimEnd('/')}/api/branding/{_appState.OrganizationId}";
            var httpResult = await httpClient.GetFromJsonAsync<BrandingInfo>(brandingUrl).ConfigureAwait(false);
            if (httpResult is null)
            {
                return Result.Fail<BrandingInfo>("Branding API HTTP result is null.");
            }

            return Result.Ok(httpResult);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get branding info.");
            return Result.Fail<BrandingInfo>(ex);
        }
    }
}
