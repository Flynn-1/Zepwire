using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Zepwire.Server.Services;

public sealed class SelfServiceDeploymentEvent
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganizationID { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string AppName { get; set; } = string.Empty;
    public string Action { get; set; } = "install";
    public string State { get; set; } = "queued";
    public string? Error { get; set; }
    public string RequestedBy { get; set; } = "End User";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SelfServiceApprovalRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganizationID { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string AppId { get; set; } = string.Empty;
    public string AppName { get; set; } = string.Empty;
    public string RequestedBy { get; set; } = "End User";
    public string Status { get; set; } = "pending";
    public string? AdminNote { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public string? ResolvedBy { get; set; }
}

public sealed class SelfServiceCustomBanner
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string BadgeText { get; set; } = "ANNOUNCEMENT";
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string? ButtonText { get; set; }
    public string? ActionUrl { get; set; }
    public string? GradientStart { get; set; }
    public string? GradientEnd { get; set; }
    public string? BackgroundImageUrl { get; set; }
}

public sealed class SelfServiceFeaturedConfig
{
    public List<string> FeaturedAppIds { get; set; } = new();
    public int AutoRotateSeconds { get; set; } = 6;
    public string BadgeText { get; set; } = "FEATURED APP";
    public string GradientStart { get; set; } = "#007AFF";
    public string GradientEnd { get; set; } = "#0055D4";
    public string? BackgroundImageUrl { get; set; }
    public List<SelfServiceCustomBanner> CustomBanners { get; set; } = new();
}

public interface ISelfServiceWorkflowService
{
    void RecordDeploymentStart(string orgId, string deviceId, string deviceName, string appName, string action, string requestedBy);
    void RecordDeploymentStatus(string orgId, string deviceId, string deviceName, string appName, string state, string? error = null);
    List<SelfServiceDeploymentEvent> GetHistory(string orgId, string? deviceId = null, string? status = null, int limit = 200);

    bool IsApprovalRequired(string appId);
    List<string> GetApprovalRequiredAppIds();
    void SetApprovalRequired(string appId, bool required);

    SelfServiceFeaturedConfig GetFeaturedConfig(string orgId);
    void SetFeaturedConfig(string orgId, SelfServiceFeaturedConfig config);

    SelfServiceApprovalRequest CreateOrGetPendingRequest(string orgId, string deviceId, string deviceName, string appId, string appName, string requestedBy);
    List<SelfServiceApprovalRequest> GetApprovalRequests(string orgId, string? status = null);
    SelfServiceApprovalRequest? GetApprovalRequestById(string id);
    SelfServiceApprovalRequest? ResolveApprovalRequest(string orgId, string requestId, bool approved, string resolvedBy, string? adminNote = null);
}

public sealed class SelfServiceWorkflowService : ISelfServiceWorkflowService
{
    private const int MaxHistoryItems = 5000;
    private const int MaxApprovalItems = 2000;

    private readonly string _storePath;
    private readonly ILogger<SelfServiceWorkflowService> _logger;
    private readonly object _lock = new();
    private WorkflowStore _store = new();

    private sealed class WorkflowStore
    {
        public List<SelfServiceDeploymentEvent> History { get; set; } = new();
        public List<SelfServiceApprovalRequest> Approvals { get; set; } = new();
        public HashSet<string> ApprovalRequiredAppIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, SelfServiceFeaturedConfig> FeaturedByOrg { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public SelfServiceWorkflowService(IHostEnvironment hostEnvironment, ILogger<SelfServiceWorkflowService> logger)
    {
        _logger = logger;
        var dir = Path.Combine(hostEnvironment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dir);
        _storePath = Path.Combine(dir, "selfservice-workflow.json");
        Load();
    }

    public void RecordDeploymentStart(string orgId, string deviceId, string deviceName, string appName, string action, string requestedBy)
    {
        lock (_lock)
        {
            var evt = new SelfServiceDeploymentEvent
            {
                OrganizationID = orgId,
                DeviceId = deviceId,
                DeviceName = string.IsNullOrWhiteSpace(deviceName) ? deviceId : deviceName,
                AppName = appName,
                Action = action,
                State = action == "uninstall" ? "uninstalling" : "queued",
                RequestedBy = string.IsNullOrWhiteSpace(requestedBy) ? "End User" : requestedBy,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            };
            _store.History.Insert(0, evt);
            if (_store.History.Count > MaxHistoryItems)
            {
                _store.History.RemoveRange(MaxHistoryItems, _store.History.Count - MaxHistoryItems);
            }
            Save();
        }
    }

    public void RecordDeploymentStatus(string orgId, string deviceId, string deviceName, string appName, string state, string? error = null)
    {
        var normalized = (state ?? string.Empty).ToLowerInvariant();
        if (normalized is not ("installed" or "uninstalled" or "failed" or "installing" or "uninstalling"))
        {
            return;
        }

        lock (_lock)
        {
            var existing = _store.History.FirstOrDefault(h =>
                string.Equals(h.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(h.AppName, appName, StringComparison.OrdinalIgnoreCase) &&
                h.UpdatedAtUtc > DateTimeOffset.UtcNow.AddHours(-1));

            if (existing != null)
            {
                existing.State = normalized;
                existing.Error = error;
                existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
                if (string.IsNullOrWhiteSpace(existing.OrganizationID)) existing.OrganizationID = orgId;
                if (string.IsNullOrWhiteSpace(existing.DeviceName) && !string.IsNullOrWhiteSpace(deviceName)) existing.DeviceName = deviceName;
            }
            else
            {
                _store.History.Insert(0, new SelfServiceDeploymentEvent
                {
                    OrganizationID = orgId,
                    DeviceId = deviceId,
                    DeviceName = string.IsNullOrWhiteSpace(deviceName) ? deviceId : deviceName,
                    AppName = appName,
                    Action = normalized is "uninstalling" or "uninstalled" ? "uninstall" : "install",
                    State = normalized,
                    Error = error,
                    RequestedBy = "Agent",
                    CreatedAtUtc = DateTimeOffset.UtcNow,
                    UpdatedAtUtc = DateTimeOffset.UtcNow
                });
                if (_store.History.Count > MaxHistoryItems)
                {
                    _store.History.RemoveRange(MaxHistoryItems, _store.History.Count - MaxHistoryItems);
                }
            }
            Save();
        }
    }

    public List<SelfServiceDeploymentEvent> GetHistory(string orgId, string? deviceId = null, string? status = null, int limit = 200)
    {
        lock (_lock)
        {
            IEnumerable<SelfServiceDeploymentEvent> query = _store.History;
            if (!string.IsNullOrWhiteSpace(orgId))
            {
                query = query.Where(h => string.Equals(h.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                query = query.Where(h => string.Equals(h.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(h => string.Equals(h.State, status.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            return query.Take(Math.Clamp(limit, 1, 500)).ToList();
        }
    }

    public bool IsApprovalRequired(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return false;
        lock (_lock)
        {
            return _store.ApprovalRequiredAppIds.Contains(appId.Trim());
        }
    }

    public List<string> GetApprovalRequiredAppIds()
    {
        lock (_lock)
        {
            return _store.ApprovalRequiredAppIds.ToList();
        }
    }

    public void SetApprovalRequired(string appId, bool required)
    {
        if (string.IsNullOrWhiteSpace(appId)) return;
        lock (_lock)
        {
            if (required) _store.ApprovalRequiredAppIds.Add(appId.Trim());
            else _store.ApprovalRequiredAppIds.Remove(appId.Trim());
            Save();
        }
    }

    public SelfServiceFeaturedConfig GetFeaturedConfig(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return new SelfServiceFeaturedConfig();
        lock (_lock)
        {
            if (_store.FeaturedByOrg.TryGetValue(orgId.Trim(), out var cfg) && cfg != null)
            {
                return new SelfServiceFeaturedConfig
                {
                    FeaturedAppIds = new List<string>(cfg.FeaturedAppIds ?? new()),
                    AutoRotateSeconds = cfg.AutoRotateSeconds,
                    BadgeText = string.IsNullOrWhiteSpace(cfg.BadgeText) ? "FEATURED APP" : cfg.BadgeText,
                    GradientStart = string.IsNullOrWhiteSpace(cfg.GradientStart) ? "#007AFF" : cfg.GradientStart,
                    GradientEnd = string.IsNullOrWhiteSpace(cfg.GradientEnd) ? "#0055D4" : cfg.GradientEnd,
                    BackgroundImageUrl = cfg.BackgroundImageUrl,
                    CustomBanners = new List<SelfServiceCustomBanner>(cfg.CustomBanners ?? new())
                };
            }
            return new SelfServiceFeaturedConfig();
        }
    }

    public void SetFeaturedConfig(string orgId, SelfServiceFeaturedConfig config)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return;
        lock (_lock)
        {
            _store.FeaturedByOrg[orgId.Trim()] = new SelfServiceFeaturedConfig
            {
                FeaturedAppIds = (config.FeaturedAppIds ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                AutoRotateSeconds = Math.Clamp(config.AutoRotateSeconds, 0, 30),
                BadgeText = string.IsNullOrWhiteSpace(config.BadgeText) ? "FEATURED APP" : config.BadgeText.Trim(),
                GradientStart = string.IsNullOrWhiteSpace(config.GradientStart) ? "#007AFF" : config.GradientStart.Trim(),
                GradientEnd = string.IsNullOrWhiteSpace(config.GradientEnd) ? "#0055D4" : config.GradientEnd.Trim(),
                BackgroundImageUrl = string.IsNullOrWhiteSpace(config.BackgroundImageUrl) ? null : config.BackgroundImageUrl.Trim(),
                CustomBanners = (config.CustomBanners ?? new())
                    .Where(b => b != null && !string.IsNullOrWhiteSpace(b.Title))
                    .Select(b => new SelfServiceCustomBanner
                    {
                        Id = string.IsNullOrWhiteSpace(b.Id) ? Guid.NewGuid().ToString() : b.Id.Trim(),
                        BadgeText = string.IsNullOrWhiteSpace(b.BadgeText) ? "ANNOUNCEMENT" : b.BadgeText.Trim(),
                        Title = b.Title.Trim(),
                        Subtitle = (b.Subtitle ?? string.Empty).Trim(),
                        ButtonText = string.IsNullOrWhiteSpace(b.ButtonText) ? null : b.ButtonText.Trim(),
                        ActionUrl = string.IsNullOrWhiteSpace(b.ActionUrl) ? null : b.ActionUrl.Trim(),
                        GradientStart = string.IsNullOrWhiteSpace(b.GradientStart) ? null : b.GradientStart.Trim(),
                        GradientEnd = string.IsNullOrWhiteSpace(b.GradientEnd) ? null : b.GradientEnd.Trim(),
                        BackgroundImageUrl = string.IsNullOrWhiteSpace(b.BackgroundImageUrl) ? null : b.BackgroundImageUrl.Trim()
                    }).ToList()
            };
            Save();
        }
    }

    public SelfServiceApprovalRequest CreateOrGetPendingRequest(string orgId, string deviceId, string deviceName, string appId, string appName, string requestedBy)
    {
        lock (_lock)
        {
            var existing = _store.Approvals.FirstOrDefault(r =>
                r.Status == "pending" &&
                string.Equals(r.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.AppId, appId, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;

            var req = new SelfServiceApprovalRequest
            {
                OrganizationID = orgId,
                DeviceId = deviceId,
                DeviceName = string.IsNullOrWhiteSpace(deviceName) ? deviceId : deviceName,
                AppId = appId,
                AppName = appName,
                RequestedBy = string.IsNullOrWhiteSpace(requestedBy) ? "End User" : requestedBy,
                Status = "pending",
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            _store.Approvals.Insert(0, req);
            if (_store.Approvals.Count > MaxApprovalItems)
            {
                _store.Approvals.RemoveRange(MaxApprovalItems, _store.Approvals.Count - MaxApprovalItems);
            }
            Save();
            return req;
        }
    }

    public List<SelfServiceApprovalRequest> GetApprovalRequests(string orgId, string? status = null)
    {
        lock (_lock)
        {
            IEnumerable<SelfServiceApprovalRequest> query = _store.Approvals;
            if (!string.IsNullOrWhiteSpace(orgId))
            {
                query = query.Where(r => string.Equals(r.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(r => string.Equals(r.Status, status.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            return query.Take(500).ToList();
        }
    }

    public SelfServiceApprovalRequest? GetApprovalRequestById(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        lock (_lock)
        {
            return _store.Approvals.FirstOrDefault(r => string.Equals(r.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }

    public SelfServiceApprovalRequest? ResolveApprovalRequest(string orgId, string requestId, bool approved, string resolvedBy, string? adminNote = null)
    {
        lock (_lock)
        {
            var req = _store.Approvals.FirstOrDefault(r =>
                string.Equals(r.Id, requestId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase));
            if (req == null || req.Status != "pending") return null;

            req.Status = approved ? "approved" : "denied";
            req.ResolvedBy = resolvedBy;
            req.ResolvedAtUtc = DateTimeOffset.UtcNow;
            req.AdminNote = string.IsNullOrWhiteSpace(adminNote) ? null : adminNote.Trim();
            Save();
            return req;
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_storePath)) return;
            var json = File.ReadAllText(_storePath);
            var loaded = JsonSerializer.Deserialize<WorkflowStore>(json);
            if (loaded != null)
            {
                loaded.ApprovalRequiredAppIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                loaded.FeaturedByOrg ??= new Dictionary<string, SelfServiceFeaturedConfig>(StringComparer.OrdinalIgnoreCase);
                loaded.History ??= new List<SelfServiceDeploymentEvent>();
                loaded.Approvals ??= new List<SelfServiceApprovalRequest>();
                _store = loaded;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load Self-Service workflow store from {Path}.", _storePath);
        }
    }

    private void Save()
    {
        try
        {
            var tmp = _storePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_store));
            File.Move(tmp, _storePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not persist Self-Service workflow store to {Path}.", _storePath);
        }
    }
}
