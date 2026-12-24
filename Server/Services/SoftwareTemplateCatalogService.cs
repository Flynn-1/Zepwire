using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zepwire.Server.Services;

public sealed class SoftwareTemplateItem
{
    public string Id { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Token { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Platform { get; set; } = "MacOS";
    public string Architecture { get; set; } = "All";
    public string Category { get; set; } = "Utilities";
    public string DownloadUrl { get; set; } = string.Empty;
    public string? Sha256Hash { get; set; }
    public string? Homepage { get; set; }
    public string? IconUrl { get; set; }
    public string? UninstallPath { get; set; }
}

public sealed class SoftwareTemplateCatalogStatus
{
    public int TotalCount { get; set; }
    public int MacCount { get; set; }
    public int WindowsCount { get; set; }
    public int LinuxCount { get; set; }
    public bool IsSyncing { get; set; }
    public DateTimeOffset? LastSyncedAtUtc { get; set; }
    public string? LastError { get; set; }
}

public sealed class SoftwareTemplatePage
{
    public List<SoftwareTemplateItem> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public SoftwareTemplateCatalogStatus Status { get; set; } = new();
}

public interface ISoftwareTemplateCatalogService
{
    SoftwareTemplateCatalogStatus GetStatus();
    SoftwareTemplatePage Search(string? query, string? platform, int page, int pageSize);
    SoftwareTemplateItem? GetById(string id);
    Task<SoftwareTemplateCatalogStatus> SyncNowAsync(CancellationToken cancellationToken = default);
}

public sealed class SoftwareTemplateCatalogService : BackgroundService, ISoftwareTemplateCatalogService
{
    private const string HomebrewCaskUrl = "https://formulae.brew.sh/api/cask.json";
    private const string FlathubPopularUrl = "https://flathub.org/api/v2/collection/popular?page=1&per_page=100";
    private const string WingetApiUrl = "https://api.winget.run/v2/packages?take=100";
    private static readonly TimeSpan SyncInterval = TimeSpan.FromHours(24);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SoftwareTemplateCatalogService> _logger;
    private readonly string _cachePath;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private volatile List<SoftwareTemplateItem> _items = new();
    private volatile Dictionary<string, SoftwareTemplateItem> _byId = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _isSyncing;
    private DateTimeOffset? _lastSyncedAtUtc;
    private string? _lastError;

    private sealed class PersistedCatalog
    {
        public DateTimeOffset SyncedAtUtc { get; set; }
        public List<SoftwareTemplateItem> Items { get; set; } = new();
    }

    public SoftwareTemplateCatalogService(
        IHttpClientFactory httpClientFactory,
        IHostEnvironment hostEnvironment,
        ILogger<SoftwareTemplateCatalogService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        var dataDir = Path.Combine(hostEnvironment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _cachePath = Path.Combine(dataDir, "software-templates.json");
        LoadFromDisk();
    }

    public SoftwareTemplateCatalogStatus GetStatus()
    {
        var snapshot = _items;
        return new SoftwareTemplateCatalogStatus
        {
            TotalCount = snapshot.Count,
            MacCount = snapshot.Count(x => string.Equals(x.Platform, "MacOS", StringComparison.OrdinalIgnoreCase)),
            WindowsCount = snapshot.Count(x => string.Equals(x.Platform, "Windows", StringComparison.OrdinalIgnoreCase)),
            LinuxCount = snapshot.Count(x => string.Equals(x.Platform, "Linux", StringComparison.OrdinalIgnoreCase)),
            IsSyncing = _isSyncing,
            LastSyncedAtUtc = _lastSyncedAtUtc,
            LastError = _lastError
        };
    }

    public SoftwareTemplateItem? GetById(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return _byId.TryGetValue(id.Trim(), out var item) ? item : null;
    }

    public SoftwareTemplatePage Search(string? query, string? platform, int page, int pageSize)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 60);
        IEnumerable<SoftwareTemplateItem> filtered = _items;

        if (!string.IsNullOrWhiteSpace(platform) && !platform.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => string.Equals(x.Platform, platform.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var terms = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var term in terms)
            {
                filtered = filtered.Where(x =>
                    x.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (x.Token?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    x.Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Category.Contains(term, StringComparison.OrdinalIgnoreCase));
            }
        }

        var list = filtered.ToList();
        var pageItems = list
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToList();

        return new SoftwareTemplatePage
        {
            Items = pageItems,
            Total = list.Count,
            Page = safePage,
            PageSize = safePageSize,
            Status = GetStatus()
        };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8), stoppingToken);
            if (_items.Count == 0 || !_lastSyncedAtUtc.HasValue || DateTimeOffset.UtcNow - _lastSyncedAtUtc.Value > SyncInterval)
            {
                await SyncNowAsync(stoppingToken);
            }

            using var timer = new PeriodicTimer(SyncInterval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await SyncNowAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task<SoftwareTemplateCatalogStatus> SyncNowAsync(CancellationToken cancellationToken = default)
    {
        if (!await _syncLock.WaitAsync(0, cancellationToken))
        {
            return GetStatus();
        }

        _isSyncing = true;
        _lastError = null;
        try
        {
            var collected = new List<SoftwareTemplateItem>(8000);
            var errors = new List<string>();

            try
            {
                var brewItems = await FetchHomebrewCasksAsync(cancellationToken);
                collected.AddRange(brewItems);
                _logger.LogInformation("Synced {Count} macOS Homebrew Cask software templates.", brewItems.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to sync Homebrew Cask catalog.");
                errors.Add($"macOS/Homebrew: {ex.Message}");
            }

            try
            {
                var flatpakItems = await FetchFlathubPopularAsync(cancellationToken);
                collected.AddRange(flatpakItems);
                _logger.LogInformation("Synced {Count} Linux Flathub software templates.", flatpakItems.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to sync Flathub catalog.");
                errors.Add($"Linux/Flathub: {ex.Message}");
            }

            try
            {
                var wingetItems = await FetchWingetPackagesAsync(cancellationToken);
                collected.AddRange(wingetItems);
                _logger.LogInformation("Synced {Count} Windows Winget software templates.", wingetItems.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to sync Winget catalog.");
                errors.Add($"Windows/Winget: {ex.Message}");
            }

            if (collected.Count > 0)
            {
                var ordered = collected
                    .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                _items = ordered;
                _byId = ordered.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
                _lastSyncedAtUtc = DateTimeOffset.UtcNow;
                SaveToDisk(ordered, _lastSyncedAtUtc.Value);
            }

            if (errors.Count > 0)
            {
                _lastError = string.Join(" | ", errors);
            }
        }
        finally
        {
            _isSyncing = false;
            _syncLock.Release();
        }

        return GetStatus();
    }

    private async Task<List<SoftwareTemplateItem>> FetchHomebrewCasksAsync(CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(45);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Zepwire-RMM/7.8.0");

        await using var stream = await client.GetStreamAsync(HomebrewCaskUrl, cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        var results = new List<SoftwareTemplateItem>(8000);
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var token = el.TryGetProperty("token", out var tokProp) ? tokProp.GetString() : null;
            var url = el.TryGetProperty("url", out var urlProp) ? urlProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(url)) continue;
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;

            // Skip deprecated or disabled casks
            if (el.TryGetProperty("disabled", out var disProp) && disProp.ValueKind == JsonValueKind.True) continue;
            if (el.TryGetProperty("deprecated", out var depProp) && depProp.ValueKind == JsonValueKind.True) continue;

            var name = token;
            if (el.TryGetProperty("name", out var namesProp) && namesProp.ValueKind == JsonValueKind.Array && namesProp.GetArrayLength() > 0)
            {
                var first = namesProp[0].GetString();
                if (!string.IsNullOrWhiteSpace(first)) name = first.Trim();
            }

            var desc = el.TryGetProperty("desc", out var descProp) && descProp.ValueKind == JsonValueKind.String
                ? (descProp.GetString() ?? string.Empty).Trim()
                : string.Empty;

            var version = el.TryGetProperty("version", out var verProp) && verProp.ValueKind == JsonValueKind.String
                ? (verProp.GetString() ?? string.Empty).Trim()
                : string.Empty;
            if (version.Contains(','))
            {
                version = version.Split(',')[0].Trim();
            }

            string? sha256 = null;
            if (el.TryGetProperty("sha256", out var shaProp) && shaProp.ValueKind == JsonValueKind.String)
            {
                var rawSha = shaProp.GetString();
                if (!string.IsNullOrWhiteSpace(rawSha) &&
                    rawSha.Length == 64 &&
                    !string.Equals(rawSha, "no_check", StringComparison.OrdinalIgnoreCase))
                {
                    sha256 = rawSha.ToLowerInvariant();
                }
            }

            var homepage = el.TryGetProperty("homepage", out var hpProp) && hpProp.ValueKind == JsonValueKind.String
                ? hpProp.GetString()
                : null;

            string? uninstallPath = null;
            if (el.TryGetProperty("artifacts", out var artProp) && artProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var art in artProp.EnumerateArray())
                {
                    if (art.ValueKind == JsonValueKind.Object &&
                        art.TryGetProperty("app", out var appArr) &&
                        appArr.ValueKind == JsonValueKind.Array &&
                        appArr.GetArrayLength() > 0)
                    {
                        var appBundle = appArr[0].GetString();
                        if (!string.IsNullOrWhiteSpace(appBundle) && appBundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                        {
                            uninstallPath = $"/Applications/{Path.GetFileName(appBundle)}";
                            break;
                        }
                    }
                }
            }

            var arch = InferArchitecture(url);

            results.Add(new SoftwareTemplateItem
            {
                Id = $"brew:{token}",
                Source = "Homebrew Cask",
                Name = name,
                Token = token,
                Description = desc,
                Version = version,
                Platform = "MacOS",
                Architecture = arch,
                Category = InferCategory(name, desc),
                DownloadUrl = url,
                Sha256Hash = sha256,
                Homepage = homepage,
                UninstallPath = uninstallPath
            });
        }

        return results;
    }

    private async Task<List<SoftwareTemplateItem>> FetchFlathubPopularAsync(CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Zepwire-RMM/7.8.0");

        await using var stream = await client.GetStreamAsync(FlathubPopularUrl, cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        var results = new List<SoftwareTemplateItem>();
        if (!doc.RootElement.TryGetProperty("hits", out var hits) || hits.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var el in hits.EnumerateArray())
        {
            var appId = el.TryGetProperty("app_id", out var idProp) ? idProp.GetString() : null;
            var name = el.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name)) continue;

            var summary = el.TryGetProperty("summary", out var sumProp) && sumProp.ValueKind == JsonValueKind.String
                ? (sumProp.GetString() ?? string.Empty).Trim()
                : string.Empty;
            var icon = el.TryGetProperty("icon", out var iconProp) && iconProp.ValueKind == JsonValueKind.String
                ? iconProp.GetString()
                : null;

            results.Add(new SoftwareTemplateItem
            {
                Id = $"flathub:{appId}",
                Source = "Flathub",
                Name = name.Trim(),
                Token = appId,
                Description = summary,
                Version = "latest",
                Platform = "Linux",
                Architecture = "All",
                Category = InferCategory(name, summary),
                DownloadUrl = $"https://flathub.org/apps/{appId}",
                Homepage = $"https://flathub.org/apps/{appId}",
                IconUrl = icon
            });
        }

        return results;
    }

    private async Task<List<SoftwareTemplateItem>> FetchWingetPackagesAsync(CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Zepwire-RMM/7.8.0");

        await using var stream = await client.GetStreamAsync(WingetApiUrl, cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        var results = new List<SoftwareTemplateItem>();
        if (!doc.RootElement.TryGetProperty("Packages", out var packages) || packages.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var el in packages.EnumerateArray())
        {
            var id = el.TryGetProperty("Id", out var idProp) ? idProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(id)) continue;

            var name = id;
            var desc = string.Empty;
            string? homepage = null;
            if (el.TryGetProperty("Latest", out var latest) && latest.ValueKind == JsonValueKind.Object)
            {
                if (latest.TryGetProperty("Name", out var nProp) && nProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(nProp.GetString()))
                    name = nProp.GetString()!.Trim();
                if (latest.TryGetProperty("Description", out var dProp) && dProp.ValueKind == JsonValueKind.String)
                    desc = (dProp.GetString() ?? string.Empty).Trim();
                if (latest.TryGetProperty("Homepage", out var hProp) && hProp.ValueKind == JsonValueKind.String)
                    homepage = hProp.GetString();
            }

            var version = string.Empty;
            if (el.TryGetProperty("Versions", out var versions) && versions.ValueKind == JsonValueKind.Array && versions.GetArrayLength() > 0)
            {
                version = versions[0].GetString() ?? string.Empty;
            }

            results.Add(new SoftwareTemplateItem
            {
                Id = $"winget:{id}",
                Source = "Winget",
                Name = name,
                Token = id,
                Description = desc,
                Version = version,
                Platform = "Windows",
                Architecture = InferArchitecture(id),
                Category = InferCategory(name, desc),
                DownloadUrl = $"https://winget.run/pkg/{id}",
                Homepage = homepage ?? $"https://winget.run/pkg/{id}"
            });
        }

        return results;
    }

    private static string InferArchitecture(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "All";
        var lower = value.ToLowerInvariant();
        if (lower.Contains("universal")) return "All";
        if (lower.Contains("arm64") || lower.Contains("aarch64") || lower.Contains("apple-silicon") || lower.Contains("applesilicon"))
            return "arm64";
        if (lower.Contains("x86_64") || lower.Contains("amd64") || lower.Contains("x64") || lower.Contains("intel"))
            return "x64";
        if (lower.Contains("i386") || lower.Contains("win32") || lower.Contains("x86"))
            return "x86";
        return "All";
    }

    private static string InferCategory(string name, string desc)
    {
        var text = $"{name} {desc}".ToLowerInvariant();
        if (text.Contains("browser") || text.Contains("chrome") || text.Contains("firefox") || text.Contains("safari") || text.Contains("brave")) return "Browsers";
        if (text.Contains("code") || text.Contains("ide") || text.Contains("git") || text.Contains("docker") || text.Contains("developer") || text.Contains("terminal") || text.Contains("compiler") || text.Contains("sdk") || text.Contains("postgres") || text.Contains("python")) return "Developer Tools";
        if (text.Contains("slack") || text.Contains("zoom") || text.Contains("teams") || text.Contains("chat") || text.Contains("mail") || text.Contains("discord") || text.Contains("telegram") || text.Contains("meeting")) return "Communication";
        if (text.Contains("vpn") || text.Contains("security") || text.Contains("password") || text.Contains("antivirus") || text.Contains("firewall") || text.Contains("1password") || text.Contains("bitwarden")) return "Security";
        if (text.Contains("video") || text.Contains("audio") || text.Contains("music") || text.Contains("player") || text.Contains("photo") || text.Contains("design") || text.Contains("figma") || text.Contains("image") || text.Contains("editor")) return "Creative & Media";
        if (text.Contains("office") || text.Contains("pdf") || text.Contains("notes") || text.Contains("calendar") || text.Contains("markdown") || text.Contains("notion") || text.Contains("spreadsheet") || text.Contains("document")) return "Productivity";
        return "Utilities";
    }

    private void LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var json = File.ReadAllText(_cachePath);
            var persisted = JsonSerializer.Deserialize<PersistedCatalog>(json);
            if (persisted?.Items != null && persisted.Items.Count > 0)
            {
                _items = persisted.Items;
                _byId = persisted.Items.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
                _lastSyncedAtUtc = persisted.SyncedAtUtc;
                _logger.LogInformation("Loaded {Count} cached software templates from disk.", persisted.Items.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load cached software templates from {Path}.", _cachePath);
        }
    }

    private void SaveToDisk(List<SoftwareTemplateItem> items, DateTimeOffset syncedAtUtc)
    {
        try
        {
            var tempPath = _cachePath + ".tmp";
            var payload = new PersistedCatalog { SyncedAtUtc = syncedAtUtc, Items = items };
            var json = JsonSerializer.Serialize(payload);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _cachePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not persist software template catalog to {Path}.", _cachePath);
        }
    }
}
