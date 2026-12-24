using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Services;
using Bitbound.SimpleMessenger;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using Zepwire.Server.Models.Messages;
using Zepwire.Shared;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Zepwire.Server.Auth;

namespace Zepwire.Server.Hubs;

public class AgentHub : Hub<IAgentHubClient>
{
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _authorizedChatViewers = new(StringComparer.Ordinal);

    public static void AuthorizeChatViewer(string deviceId, string viewerConnectionId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(viewerConnectionId))
        {
            return;
        }
        var viewers = _authorizedChatViewers.GetOrAdd(deviceId, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal));
        viewers[viewerConnectionId] = 0;
    }

    public static void RevokeChatViewer(string deviceId, string viewerConnectionId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(viewerConnectionId))
        {
            return;
        }
        if (_authorizedChatViewers.TryGetValue(deviceId, out var viewers))
        {
            viewers.TryRemove(viewerConnectionId, out _);
            if (viewers.IsEmpty)
            {
                _authorizedChatViewers.TryRemove(deviceId, out _);
            }
        }
    }

    public static void RevokeChatViewer(string viewerConnectionId)
    {
        if (string.IsNullOrWhiteSpace(viewerConnectionId))
        {
            return;
        }
        foreach (var kv in _authorizedChatViewers)
        {
            if (kv.Value.TryRemove(viewerConnectionId, out _) && kv.Value.IsEmpty)
            {
                _authorizedChatViewers.TryRemove(kv.Key, out _);
            }
        }
    }

    private static bool IsAuthorizedChatViewer(string deviceId, string viewerConnectionId) =>
        _authorizedChatViewers.TryGetValue(deviceId, out var viewers) &&
        viewers.ContainsKey(viewerConnectionId);

    private readonly IDataService _dataService;
    private readonly ICircuitManager _circuitManager;
    private readonly IExpiringTokenService _expiringTokenService;
    private readonly ILogger<AgentHub> _logger;
    private readonly IMessenger _messenger;
    private readonly IRemoteControlSessionCache _remoteControlSessions;
    private readonly IAgentHubSessionCache _serviceSessionCache;
    private readonly IHubContext<ViewerHub> _viewerHubContext;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Microsoft.Extensions.Caching.Distributed.IDistributedCache _distributedCache;
    private readonly StackExchange.Redis.IConnectionMultiplexer? _redis;
    private readonly ISecretProtectionService _secretProtection;
    private readonly TelemetryIngestionService? _telemetryIngestion;

    public AgentHub(
        IDataService dataService,
        IAgentHubSessionCache serviceSessionCache,
        IHubContext<ViewerHub> viewerHubContext,
        ICircuitManager circuitManager,
        IExpiringTokenService expiringTokenService,
        IRemoteControlSessionCache remoteControlSessionCache,
        IMessenger messenger,
        IServiceScopeFactory scopeFactory,
        Microsoft.Extensions.Caching.Distributed.IDistributedCache distributedCache,
        ILogger<AgentHub> logger,
        StackExchange.Redis.IConnectionMultiplexer? redis = null,
        ISecretProtectionService? secretProtection = null,
        TelemetryIngestionService? telemetryIngestion = null)
    {
        _dataService = dataService;
        _serviceSessionCache = serviceSessionCache;
        _viewerHubContext = viewerHubContext;
        _circuitManager = circuitManager;
        _expiringTokenService = expiringTokenService;
        _remoteControlSessions = remoteControlSessionCache;
        _messenger = messenger;
        _scopeFactory = scopeFactory;
        _distributedCache = distributedCache;
        _logger = logger;
        _redis = redis;
        _secretProtection = secretProtection ?? SecretProtectionService.Fallback;
        _telemetryIngestion = telemetryIngestion;
    }

    private bool EnsureAuthenticatedDevice()
    {
        if (Device is not null)
        {
            return true;
        }
        _logger.LogWarning("Rejected unauthenticated AgentHub RPC on connection {ConnectionId}.", Context.ConnectionId);
        return false;
    }

    private static bool FixedTimeTokenEquals(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return false;
        }
        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        return bytesA.Length == bytesB.Length && CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }

    private static string HashEnrollmentSecret(string secret)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    private async Task RecordRefusedEnrollmentAsync(DeviceClientDto device, string reason)
    {
        try
        {
            var ip = Context?.GetHttpContext()?.Connection?.RemoteIpAddress;
            if (ip is { IsIPv4MappedToIPv6: true })
            {
                ip = ip.MapToIPv4();
            }

            await _dataService.RecordPendingDeviceRequest(device, $"{ip}", reason);
        }
        catch (Exception ex)
        {
            // Telemetry only — never let pending-request recording break enrolment.
            _logger.LogDebug(ex, "Failed to record refused enrolment for claimed device {DeviceId}.", device.ID);
        }
    }

    // LO-2: In-memory fast path for same-instance completions; distributed cache + Redis pub/sub handles multi-node clusters.
    public static readonly ConcurrentDictionary<string, TaskCompletionSource<string>> ApiScriptCompletions = new();
    public static readonly ConcurrentDictionary<string, TaskCompletionSource<string>> ServiceRequestCompletions = new();
    public static IMemoryCache AppProgressCache { get; } = new MemoryCache(new MemoryCacheOptions());

    private static string ServiceCompletionCacheKey(string requestId) =>
        $"service_request_completion_{requestId}";

    /// <summary>
    /// Waits for an agent response to a service request.  The response may be
    /// completed either in-process (same server instance) via the TCS or on a
    /// different server instance via the distributed cache (Redis backplane).
    /// </summary>
    public static async Task<string?> WaitForServiceRequestCompletion(
        IDistributedCache distributedCache,
        string requestId,
        TimeSpan timeout)
    {
        var hasTcs = ServiceRequestCompletions.TryGetValue(requestId, out var tcs);
        var deadline = DateTime.UtcNow.Add(timeout);

        while (DateTime.UtcNow < deadline)
        {
            var cached = await distributedCache.GetStringAsync(ServiceCompletionCacheKey(requestId));
            if (!string.IsNullOrEmpty(cached))
            {
                return cached;
            }

            if (hasTcs && tcs!.Task.IsCompleted)
            {
                return tcs.Task.Result;
            }

            await Task.Delay(200);
        }

        return null;
    }

    /// <summary>
    /// Completes a service request on both the in-process TCS (fast path) and
    /// the distributed cache (cross-instance path).
    /// </summary>
    private async Task CompleteServiceRequest(string requestId, string result)
    {
        if (ServiceRequestCompletions.TryGetValue(requestId, out var tcs))
        {
            tcs.TrySetResult(result);
        }

        await _distributedCache.SetStringAsync(
            ServiceCompletionCacheKey(requestId),
            result,
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2)
            });
    }

    private Device? Device
    {
        get
        {
            if (Context.Items.TryGetValue("Device", out var deviceObj) && deviceObj is Device device)
            {
                return device;
            }
            _logger.LogDebug("Device has not been set in the context items yet (first enrollment or post-disconnect).");
            return null;
        }
        set
        {
            Context.Items["Device"] = value;
        }
    }

    // FU4: AgentHub is device-token authenticated (no user identity), so no
    // tenant scope is applied here. Tenancy is enforced per-device: the
    // ServerVerificationToken check below binds the connection to a device
    // (and its OrganizationID), and viewer-initiated calls are gated by
    // ViewerHub.CallerHasAccessToDeviceAsync / IsAuthorizedCircuitConnection.
    public override async Task OnConnectedAsync()
    {
        // AgentHub uses header/query tokens that browsers cannot set cross-origin;
        // only reject a present Origin that is not same-origin (absent Origin = non-browser client).
        var originHttpContext = Context.GetHttpContext();
        var origin = originHttpContext?.Request.Headers.Origin.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(origin))
        {
            var host = originHttpContext!.Request.Host.Host;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri) ||
                string.IsNullOrEmpty(host) ||
                !string.Equals(originUri.Host, host, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Rejecting AgentHub connection {ConnectionId} with untrusted Origin.", Context.ConnectionId);
                Context.Abort();
                return;
            }
        }

        _logger.LogInformation("SignalR Connection established for connection ID: {ConnectionId}", Context.ConnectionId);
        
        var httpContext = Context.GetHttpContext();
        var token = httpContext?.Request.Headers[AppConstants.DeviceVerificationTokenHeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            token = httpContext?.Request.Headers["X-Agent-Token"].FirstOrDefault();
        }
        if (string.IsNullOrWhiteSpace(token))
        {
            token = httpContext?.Request.Query["token"].ToString();
        }

        var deviceId = httpContext?.Request.Headers["X-Device-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            deviceId = httpContext?.Request.Query["deviceId"].ToString();
        }

        if (string.IsNullOrEmpty(deviceId))
        {
            _logger.LogWarning("Rejecting AgentHub connection: missing deviceId.");
            Context.Abort();
            return;
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var device = await db.Devices.FindAsync(deviceId);
            if (device != null)
            {
                if (!string.IsNullOrEmpty(device.ServerVerificationToken) &&
                    FixedTimeTokenEquals(device.ServerVerificationToken, token))
                {
                    device.IsOnline = true;
                    await db.SaveChangesAsync();

                    Device = device;
                    _serviceSessionCache.AddOrUpdateByConnectionId(Context.ConnectionId, device);

                    var userIDs = _circuitManager.Registrations.Select(x => x.UserId);
                    var filteredUserIDs = _dataService.FilterUsersByDevicePermission(userIDs, device.ID);
                    var connections = _circuitManager.Registrations
                        .Where(x => x.OrganizationId == device.OrganizationID &&
                            filteredUserIDs.Contains(x.UserId));

                    foreach (var connection in connections)
                    {
                        var message = new DeviceStateChangedMessage(device);
                        await _messenger.Send(message, connection.ConnectionId);
                    }
                }
                else if (string.IsNullOrEmpty(device.ServerVerificationToken) &&
                         (!string.IsNullOrEmpty(device.EnrollmentSecretHash) ||
                          (device.EnrollmentGraceUntil.HasValue && device.EnrollmentGraceUntil.Value > DateTimeOffset.UtcNow)))
                {
                }
                else
                {
                    _logger.LogWarning("Rejecting AgentHub connection for device {DeviceId}: invalid or missing verification token.", deviceId);
                    Context.Abort();
                    return;
                }
            }
            else if (!string.IsNullOrWhiteSpace(token))
            {
                _logger.LogWarning("Rejecting AgentHub connection for unknown device {DeviceId}: verification token provided.", deviceId);
                Context.Abort();
                return;
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task SendTelemetryAlert(string message)
    {
        if (Device is null)
        {
            return;
        }

        try
        {
            await _dataService.AddAlert(Device.ID, Device.OrganizationID, message, "Edge Telemetry Alert");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save edge telemetry alert for device {DeviceId}.", Device.ID);
        }
    }

    private bool IsAuthorizedCircuitConnection(string? connectionId)
    {
        if (Device is null || string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        if (_circuitManager.TryGetRegistration(connectionId, out var registration))
        {
            return registration.IsServerAdmin ||
                   string.Equals(registration.OrganizationId, Device.OrganizationID, StringComparison.Ordinal);
        }

        return false;
    }

    private bool IsAuthorizedViewerConnection(string? connectionId)
    {
        if (Device is null || string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        if (IsAuthorizedCircuitConnection(connectionId))
        {
            return true;
        }

        return _remoteControlSessions.IsViewerInSessionForAgent(Context.ConnectionId, connectionId);
    }

    public async Task Chat(string messageText, bool disconnected, string browserConnectionId)
    {
        if (Device is null)
        {
            return;
        }

        if (_circuitManager.TryGetRegistration(browserConnectionId, out _))
        {
            if (!IsAuthorizedCircuitConnection(browserConnectionId))
            {
                _logger.LogWarning("Rejected Chat from device {DeviceId} to unauthorized circuit {ConnectionId}.", Device.ID, browserConnectionId);
                return;
            }
            var message = new ChatReceivedMessage(Device.ID, $"{Device.DeviceName}", messageText, disconnected);
            await _messenger.Send(message, browserConnectionId);
        }
        else
        {
            if (!IsAuthorizedViewerConnection(browserConnectionId) && !IsAuthorizedChatViewer(Device.ID, browserConnectionId))
            {
                _logger.LogWarning("Rejected Chat from device {DeviceId} to unauthorized viewer {ConnectionId}.", Device.ID, browserConnectionId);
                return;
            }
            if (disconnected)
            {
                RevokeChatViewer(Device.ID, browserConnectionId);
            }
            // Forward to ViewerHub connection (React client)
            await _viewerHubContext.Clients.Client(browserConnectionId).SendAsync("ChatReceived", Device.ID, $"{Device.DeviceName}", messageText, disconnected);
        }
    }

    public async Task CheckForPendingRemoteControlSessions()
    {
        try
        {
            if (Device is null)
            {
                return;
            }

            _logger.LogDebug(
                "Checking for pending remote control sessions for device {deviceId}.",
                Device.ID);

            var waitingSessions = _remoteControlSessions
                .Sessions
                .Where(x => x.DeviceId == Device.ID);

            foreach (var session in waitingSessions)
            {
                _logger.LogDebug(
                    "Restarting remote control session {sessionId}.",
                    session.UnattendedSessionId);

                session.AgentConnectionId = Context.ConnectionId;
                await Clients.Caller.RestartScreenCaster(
                    session.ViewerList.ToArray(),
                    $"{session.UnattendedSessionId}",
                    session.AccessKey,
                    session.UserConnectionId,
                    session.RequesterName,
                    session.OrganizationName,
                    session.OrganizationId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while checking for pending remote control sessions.");
        }
    }

    public async Task CheckForPendingScriptRuns()
    {
        if (Device is null)
        {
            return;
        }

        var scriptRuns = await _dataService.GetPendingScriptRuns(Device.ID);

        foreach (var run in scriptRuns)
        {
            if (run.SavedScriptId is null)
            {
                continue;
            }
            var runAuthToken = _expiringTokenService.GetToken(
                Time.Now.AddMinutes(AppConstants.ScriptRunExpirationMinutes),
                Device.OrganizationID,
                Device.ID,
                run.SavedScriptId);
            await Clients.Caller.RunScript(
                run.SavedScriptId.Value,
                run.Id,
                run.Initiator ?? "Unknown Initiator",
                run.InputType,
                runAuthToken,
                true,
                string.Empty);
        }

        // Check for pending queued commands for this newly connected device
        try
        {
            var pendingCommands = await _dataService.GetPendingQueuedCommands(Device.ID);
            foreach (var queuedCmd in pendingCommands)
            {
                _logger.LogInformation("Dispatching queued terminal command {cmdId} to device {deviceId}.", queuedCmd.Id, Device.ID);
                var cmdAuthToken = _expiringTokenService.GetToken(
                    Time.Now.AddMinutes(5),
                    Device.OrganizationID,
                    Device.ID);
                await Clients.Caller.ExecuteCommand(
                    queuedCmd.Shell,
                    queuedCmd.Command,
                    cmdAuthToken,
                    queuedCmd.SenderUsername,
                    queuedCmd.SenderConnectionId,
                    queuedCmd.RunAsSystem);

                await _dataService.MarkQueuedCommandExecuted(queuedCmd.Id);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while checking pending queued commands for device {deviceId}.", Device.ID);
        }
    }

    public async Task<DeviceRegistrationResult> DeviceCameOnline(DeviceClientDto device, string verificationToken = "")
    {
        try
        {
            if (await CheckForDeviceBan(device.OrganizationID, device.ID, device.DeviceName))
            {
                return new DeviceRegistrationResult { IsSuccess = false, Reason = "Device is banned." };
            }

            string? issuedToken = null;
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();

                // F-01: enrolment is keyed strictly by the claimed Device.ID.
                // Hardware descriptors (serial/name/manufacturer) are
                // attacker-suppliable and are never used to resolve or adopt
                // an existing device record.
                var existingDevice = await db.Devices.FindAsync(device.ID);

                var autoApproved = false;
                if (existingDevice is null)
                {
                    var canAutoApprove = !string.IsNullOrWhiteSpace(device.OrganizationID) &&
                        await db.Organizations.AnyAsync(o => o.ID == device.OrganizationID) &&
                        await Zepwire.Server.API.DeviceEnrollmentPolicyController.IsAutoApproveEnabledAsync(db, device.OrganizationID);

                    if (canAutoApprove)
                    {
                        existingDevice = new Device
                        {
                            ID = device.ID,
                            OrganizationID = device.OrganizationID,
                            DeviceName = device.DeviceName,
                            Platform = device.Platform,
                            Is64Bit = device.Is64Bit,
                            OSDescription = device.OSDescription,
                            ServerVerificationToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()
                        };
                        db.Devices.Add(existingDevice);
                        await db.SaveChangesAsync();
                        autoApproved = true;
                        issuedToken = existingDevice.ServerVerificationToken;
                        _logger.LogInformation("Auto-approved new device {DeviceId} for org {OrgId}.", device.ID, device.OrganizationID);
                    }
                    else
                    {
                        _logger.LogWarning("Rejecting DeviceCameOnline for unknown device {DeviceId}: no pre-provisioned record (enrolment secret required).", device.ID);
                        await RecordRefusedEnrollmentAsync(device, "Unknown device: no pre-provisioned record. Enrolment secret required.");
                        return new DeviceRegistrationResult { IsSuccess = false, Reason = "Unknown device. Enrolment secret required." };
                    }
                }

                // 1. Enforce Organization Tenant Isolation: device cannot omit or alter organization
                if (!string.IsNullOrEmpty(existingDevice.OrganizationID))
                {
                    if (string.IsNullOrEmpty(device.OrganizationID) || existingDevice.OrganizationID != device.OrganizationID)
                    {
                        _logger.LogWarning("Rejecting DeviceCameOnline for device {DeviceId}: Organization mismatch (Existing: {ExistingOrg}, Request: {RequestOrg}).",
                            device.ID, existingDevice.OrganizationID, device.OrganizationID);
                        await RecordRefusedEnrollmentAsync(device, "Organization mismatch.");
                        return new DeviceRegistrationResult { IsSuccess = false, Reason = "Organization mismatch." };
                    }
                }

                // Pin the DTO to the stored org so update paths can never be
                // influenced by caller-supplied organization values.
                if (!string.IsNullOrEmpty(existingDevice.OrganizationID))
                {
                    device.OrganizationID = existingDevice.OrganizationID;
                }

                if (autoApproved)
                {
                }
                else if (!string.IsNullOrEmpty(existingDevice.ServerVerificationToken))
                {
                    // 2a. Established device: constant-time token check (unchanged).
                    if (!FixedTimeTokenEquals(existingDevice.ServerVerificationToken, verificationToken))
                    {
                        _logger.LogWarning("Rejecting DeviceCameOnline for device {DeviceId}: Invalid verification token.", device.ID);
                        await RecordRefusedEnrollmentAsync(device, "Invalid verification token.");
                        return new DeviceRegistrationResult { IsSuccess = false, Reason = "Invalid device verification token." };
                    }
                }
                else if (!string.IsNullOrEmpty(existingDevice.EnrollmentSecretHash) &&
                         !string.IsNullOrEmpty(verificationToken) &&
                         FixedTimeTokenEquals(existingDevice.EnrollmentSecretHash, HashEnrollmentSecret(verificationToken)))
                {
                    // 2b. Pre-provisioned device proving possession of its one-time
                    // enrolment secret. The established token is generated
                    // server-side — caller-supplied token material is never adopted.
                    existingDevice.ServerVerificationToken =
                        Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
                    existingDevice.EnrollmentSecretHash = null;
                    existingDevice.EnrollmentGraceUntil = null;
                    issuedToken = existingDevice.ServerVerificationToken;
                    await db.SaveChangesAsync();
                    _logger.LogInformation("Device {DeviceId} completed proof-of-possession enrolment.", device.ID);
                }
                else if (existingDevice.EnrollmentGraceUntil.HasValue &&
                         existingDevice.EnrollmentGraceUntil.Value > DateTimeOffset.UtcNow)
                {
                    existingDevice.ServerVerificationToken =
                        Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
                    existingDevice.EnrollmentGraceUntil = null;
                    existingDevice.EnrollmentSecretHash = null;
                    issuedToken = existingDevice.ServerVerificationToken;
                    await db.SaveChangesAsync();
                    _logger.LogInformation("Approved device {DeviceId} enrolled inside grace window; verification token issued server-side.", device.ID);
                }
                else
                {
                    _logger.LogWarning("Rejecting DeviceCameOnline for device {DeviceId}: no valid enrolment proof.", device.ID);
                    await RecordRefusedEnrollmentAsync(device, "No valid enrolment proof.");
                    return new DeviceRegistrationResult { IsSuccess = false, Reason = "Invalid device verification token." };
                }
            }

            var ip = Context.GetHttpContext()?.Connection?.RemoteIpAddress;
            if (ip != null && ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }
            device.PublicIP = $"{ip}";

            if (await CheckForDeviceBan(device.OrganizationID, device.PublicIP))
            {
                return new DeviceRegistrationResult { IsSuccess = false, Reason = "IP address is banned." };
            }

            var result = await _dataService.AddOrUpdateDevice(device);
            if (!result.IsSuccess)
            {
                _logger.LogWarning("AddOrUpdateDevice failed for device {DeviceId} ({DeviceName}): {Reason}", device.ID, device.DeviceName, result.Reason);
                return new DeviceRegistrationResult { IsSuccess = false, Reason = result.Reason ?? "AddOrUpdateDevice failed." };
            }

            Device = result.Value;

            _serviceSessionCache.AddOrUpdateByConnectionId(Context.ConnectionId, Device);

            var userIDs = _circuitManager.Registrations.Select(x => x.UserId);

            var filteredUserIDs = _dataService.FilterUsersByDevicePermission(userIDs, Device.ID);

            var connections = _circuitManager.Registrations
                .Where(x => x.OrganizationId == Device.OrganizationID &&
                    filteredUserIDs.Contains(x.UserId));

            foreach (var connection in connections)
            {
                var message = new DeviceStateChangedMessage(Device);
                await _messenger.Send(message, connection.ConnectionId);
            }

            return new DeviceRegistrationResult
            {
                IsSuccess = true,
                DeviceId = Device.ID,
                OrganizationId = Device.OrganizationID,
                IssuedVerificationToken = issuedToken
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while setting device to online status.");
        }

        Context.Abort();
        return new DeviceRegistrationResult { IsSuccess = false, Reason = "An error occurred on the server." };
    }

    public async Task DeviceHeartbeat(DeviceClientDto device)
    {
        if (!EnsureAuthenticatedDevice() || Device is null)
        {
            return;
        }

        // Bind heartbeat strictly to the authenticated session's DeviceID and OrganizationID
        device.ID = Device.ID;
        device.OrganizationID = Device.OrganizationID;

        if (await CheckForDeviceBan(device.OrganizationID, device.ID, device.DeviceName))
        {
            return;
        }

        var ip = Context.GetHttpContext()?.Connection?.RemoteIpAddress;
        if (ip != null && ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }
        device.PublicIP = $"{ip}";

        if (await CheckForDeviceBan(device.OrganizationID, device.PublicIP))
        {
            return;
        }


        if (_telemetryIngestion != null)
        {
            // Batched path: the writer service persists this heartbeat within
            // ~2s. Build the local session-cache copy from the DTO (same
            // field mapping the data service applies) so notifications and
            // the session cache stay current without a synchronous DB write.
            _telemetryIngestion.Enqueue(device);

            var localDevice = new Device
            {
                ID = device.ID,
                OrganizationID = device.OrganizationID
            };
            DataService.ApplyDeviceDto(localDevice, device);
            Device = localDevice;
        }
        else
        {
            var result = await _dataService.AddOrUpdateDevice(device);

            if (!result.IsSuccess)
            {
                _logger.LogError("Failed to update device heartbeat. Result: {result}", result);
                return;
            }

            Device = result.Value;
        }

        _serviceSessionCache.AddOrUpdateByConnectionId(Context.ConnectionId, Device);

        var userIDs = _circuitManager.Registrations.Select(x => x.UserId);

        var filteredUserIDs = _dataService.FilterUsersByDevicePermission(userIDs, Device.ID);

        var connections = _circuitManager.Registrations
            .Where(x => x.OrganizationId == Device.OrganizationID &&
                filteredUserIDs.Contains(x.UserId));

        foreach (var connection in connections)
        {
            var message = new DeviceStateChangedMessage(Device);
            await _messenger.Send(message, connection.ConnectionId);
        }

        await CheckForPendingScriptRuns();
    }

    public async Task ReportPatches(IEnumerable<DevicePatch> patches)
    {
        if (Device is null) return;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var existingPatches = await db.DevicePatches
                .Where(p => p.DeviceID == Device.ID)
                .ToListAsync();

            var incomingList = (patches ?? Enumerable.Empty<DevicePatch>())
                .Where(p => !string.IsNullOrWhiteSpace(p.PatchId) || !string.IsNullOrWhiteSpace(p.Title))
                .ToList();

            var incomingMap = incomingList
                .GroupBy(p => (p.PatchId ?? p.Title).Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.First());

            var existingMap = existingPatches
                .GroupBy(p => (p.PatchId ?? p.Title).Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.First());

            var now = DateTimeOffset.Now;

            foreach (var kvp in incomingMap)
            {
                var incoming = kvp.Value;
                if (existingMap.TryGetValue(kvp.Key, out var existingItem))
                {
                    existingItem.Title = incoming.Title;
                    existingItem.Severity = incoming.Severity ?? existingItem.Severity;
                    existingItem.CurrentVersion = incoming.CurrentVersion ?? existingItem.CurrentVersion;
                    existingItem.AvailableVersion = incoming.AvailableVersion ?? existingItem.AvailableVersion;
                    existingItem.PatchType = incoming.PatchType ?? existingItem.PatchType;
                    if (existingItem.Status != "Completed" && existingItem.Status != "In Progress")
                    {
                        existingItem.Status = incoming.Status ?? "Available";
                        existingItem.IsInstalled = false;
                    }
                }
                else
                {
                    db.DevicePatches.Add(new DevicePatch
                    {
                        DeviceID = Device.ID,
                        PatchId = incoming.PatchId ?? Guid.NewGuid().ToString(),
                        Title = incoming.Title,
                        Severity = incoming.Severity ?? "Normal",
                        CurrentVersion = incoming.CurrentVersion,
                        AvailableVersion = incoming.AvailableVersion,
                        PatchType = incoming.PatchType ?? "OS",
                        Status = "Available",
                        IsInstalled = false,
                        CreatedOn = now
                    });
                }
            }

            foreach (var existingItem in existingPatches)
            {
                var key = (existingItem.PatchId ?? existingItem.Title).Trim().ToLowerInvariant();
                if (!incomingMap.ContainsKey(key) && existingItem.Status != "Completed")
                {
                    existingItem.Status = "Completed";
                    existingItem.IsInstalled = true;
                    existingItem.UpdatedOn = now;
                }
            }

            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update reported patches for device {DeviceId}.", Device?.ID);
        }
    }

    public async Task ReportPatchProgress(string status, int percent)
    {
        if (Device is null) return;
        AppProgressCache.Set($"{Device.ID}_patch_progress_status", status, TimeSpan.FromMinutes(10));
        AppProgressCache.Set($"{Device.ID}_patch_progress_percent", percent, TimeSpan.FromMinutes(10));

        if (status.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) || percent >= 100)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var activePatches = await db.DevicePatches
                    .Where(p => p.DeviceID == Device.ID && (p.Status == "Available" || p.Status == "In Progress"))
                    .ToListAsync();

                var now = DateTimeOffset.Now;
                foreach (var p in activePatches)
                {
                    p.Status = "Completed";
                    p.IsInstalled = true;
                    p.UpdatedOn = now;
                }
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update DB patch progress to Completed for device {DeviceId}.", Device.ID);
            }
        }
        else if (status.StartsWith("Failed", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var activePatches = await db.DevicePatches
                    .Where(p => p.DeviceID == Device.ID && (p.Status == "Available" || p.Status == "In Progress"))
                    .ToListAsync();

                var now = DateTimeOffset.Now;
                foreach (var p in activePatches)
                {
                    p.Status = "Failed";
                    p.UpdatedOn = now;
                }
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update DB patch progress to Failed for device {DeviceId}.", Device.ID);
            }
        }
    }

    public Task DisplayMessage(string consoleMessage, string popupMessage, string className, string requesterId)
    {
        if (!EnsureAuthenticatedDevice() || !IsAuthorizedCircuitConnection(requesterId)) return Task.CompletedTask;
        var message = new DisplayNotificationMessage(consoleMessage, popupMessage, className);
        return _messenger.Send(message, requesterId);
    }

    public Task DownloadFile(string fileID, string requesterId)
    {
        if (!EnsureAuthenticatedDevice() || !IsAuthorizedCircuitConnection(requesterId)) return Task.CompletedTask;
        var message = new DownloadFileMessage(fileID);
        return _messenger.Send(message, requesterId);
    }

    public Task DownloadFileProgress(int progressPercent, string requesterId)
    {
        if (!EnsureAuthenticatedDevice() || !IsAuthorizedCircuitConnection(requesterId)) return Task.CompletedTask;
        var message = new DownloadFileProgressMessage(progressPercent);
        return _messenger.Send(message, requesterId);
    }

    public async Task<string> GetServerUrl()
    {
        if (!EnsureAuthenticatedDevice()) return string.Empty;
        var settings = await _dataService.GetSettings();
        return settings.ServerUrl;
    }

    public string GetServerVerificationToken()
    {
        if (!EnsureAuthenticatedDevice()) return string.Empty;
        return $"{Device?.ServerVerificationToken}";
    }

    public string VerifyServerChallenge(string clientNonce)
    {
        if (!EnsureAuthenticatedDevice() || string.IsNullOrWhiteSpace(Device?.ServerVerificationToken) || string.IsNullOrWhiteSpace(clientNonce))
        {
            return string.Empty;
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(Device.ServerVerificationToken));
        var digest = hmac.ComputeHash(Encoding.UTF8.GetBytes("zepwire-server-verify:" + clientNonce));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    public async Task<object> GetP2PConfig()
    {
        if (!EnsureAuthenticatedDevice() || string.IsNullOrWhiteSpace(Device?.OrganizationID))
        {
            return new { Enabled = false, HmacKey = (string?)null };
        }

        var orgConfig = await _dataService.GetOrganizationConfig(Device.OrganizationID);
        if (!orgConfig.EnableP2PCache)
        {
            return new { Enabled = false, HmacKey = (string?)null };
        }

        var keyBytes = _secretProtection.DeriveSubkey($"zepwire:p2p:org:{Device.OrganizationID}");
        return new { Enabled = true, HmacKey = Convert.ToBase64String(keyBytes) };
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            if (Device != null)
            {
                _dataService.DeviceDisconnected(Device.ID);

                Device.IsOnline = false;

                var userIDs = _circuitManager.Registrations.Select(x => x.UserId);

                var filteredUserIDs = _dataService.FilterUsersByDevicePermission(userIDs, Device.ID);

                var connections = _circuitManager.Registrations
                    .Where(x => x.OrganizationId == Device.OrganizationID &&
                        filteredUserIDs.Contains(x.UserId));

                foreach (var connection in connections)
                {
                    var message = new DeviceStateChangedMessage(Device);
                    await _messenger.Send(message, connection.ConnectionId);
                }
            }
            await base.OnDisconnectedAsync(exception);
        }
        finally
        {
            _serviceSessionCache.TryRemoveByConnectionId(Context.ConnectionId, out _);
        }
    }

    public Task ReturnPowerShellCompletions(PwshCommandCompletion completion, CompletionIntent intent, string senderConnectionId)
    {
        if (!EnsureAuthenticatedDevice()) return Task.CompletedTask;
        var message = new PowerShellCompletionsMessage(completion, intent);
        return _messenger.Send(message, senderConnectionId);
    }

    public async Task ScriptResult(string scriptResultId)
    {
        if (!EnsureAuthenticatedDevice() || Device is null) return;
        var result = await _dataService.GetScriptResult(scriptResultId, Device.OrganizationID);
        if (!result.IsSuccess || result.Value.DeviceID != Device.ID)
        {
            return;
        }

        var scriptResult = result.Value;
        var senderConnectionId = scriptResult.SenderConnectionID;

        // Send via IMessenger for Blazor circuit subscribers (old UI)
        var message = new ScriptResultMessage(scriptResult);
        await _messenger.Send(message, $"{senderConnectionId}");

        // Send directly to ViewerHub SignalR client and device terminal group
        try
        {
            // Build header line
            string deviceName = scriptResult.DeviceID;
            var devices = _dataService.GetDevices(new[] { scriptResult.DeviceID });
            if (devices.Count > 0)
            {
                deviceName = devices[0].DeviceName ?? deviceName;
            }

            var header = $"{deviceName ?? scriptResult.DeviceID} @ {scriptResult.TimeStamp}";

            async Task SendTerminalLine(string line, string className)
            {
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    try
                    {
                        await _viewerHubContext.Clients.Client(senderConnectionId).SendAsync("TerminalOutput", line, className);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to send direct terminal output to client {connId}", senderConnectionId);
                    }

                    try
                    {
                        await _viewerHubContext.Clients.GroupExcept($"device-terminal-{scriptResult.DeviceID}", new[] { senderConnectionId }).SendAsync("TerminalOutput", line, className);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to send terminal output to group for device {devId}", scriptResult.DeviceID);
                    }
                }
                else
                {
                    try
                    {
                        await _viewerHubContext.Clients.Group($"device-terminal-{scriptResult.DeviceID}").SendAsync("TerminalOutput", line, className);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to send terminal output to group for device {devId}", scriptResult.DeviceID);
                    }
                }
            }

            await SendTerminalLine(header, "font-weight-bold");

            var sentAnyOutput = false;

            if (scriptResult.StandardOutput != null)
            {
                foreach (var rawLine in scriptResult.StandardOutput)
                {
                    if (rawLine == null) continue;
                    var split = rawLine.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    foreach (var line in split)
                    {
                        await SendTerminalLine(line, "text-info");
                        sentAnyOutput = true;
                    }
                }
            }

            if (scriptResult.ErrorOutput != null)
            {
                foreach (var rawLine in scriptResult.ErrorOutput)
                {
                    if (rawLine == null) continue;
                    var split = rawLine.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    foreach (var line in split)
                    {
                        await SendTerminalLine(line, "text-danger");
                        sentAnyOutput = true;
                    }
                }
            }

            if (!sentAnyOutput)
            {
                await SendTerminalLine(string.Empty, string.Empty);
            }

            // Emit ScriptCompleted event for real-time failure/success tracking in the UI
            try
            {
                var completionData = new
                {
                    deviceId = scriptResult.DeviceID,
                    deviceName,
                    hadErrors = scriptResult.HadErrors,
                    savedScriptId = scriptResult.SavedScriptId,
                    scriptResultId = scriptResult.ID
                };
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    await _viewerHubContext.Clients.Client(senderConnectionId).SendAsync("ScriptCompleted", completionData);
                }
                await _viewerHubContext.Clients.Group($"device-terminal-{scriptResult.DeviceID}").SendAsync("ScriptCompleted", completionData);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to send ScriptCompleted notification for device {devId}", scriptResult.DeviceID);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send terminal output for device {deviceId}.", scriptResult.DeviceID);
        }
    }

    public async Task SubmitScriptResult(ScriptResultDto result)
    {
        if (!EnsureAuthenticatedDevice() || Device is null) return;
        result.DeviceID = Device.ID;
        try
        {
            var addResult = await _dataService.AddScriptResult(result);
            if (addResult.IsSuccess)
            {
                await ScriptResult(addResult.Value.ID);
            }
            else
            {
                _logger.LogWarning("SubmitScriptResult persistence failed: {reason}. Broadcasting directly to terminal.", addResult.Reason);
                await BroadcastScriptResultDirect(result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing SubmitScriptResult. Broadcasting directly to terminal.");
            await BroadcastScriptResultDirect(result);
        }
    }

    private async Task BroadcastScriptResultDirect(ScriptResultDto result)
    {
        try
        {
            var senderConnectionId = result.SenderConnectionID;
            string deviceName = result.DeviceID;
            var devices = _dataService.GetDevices(new[] { result.DeviceID });
            if (devices.Count > 0)
            {
                deviceName = devices[0].DeviceName ?? deviceName;
            }

            var header = $"{deviceName ?? result.DeviceID} @ {result.TimeStamp}";

            async Task SendTerminalLine(string line, string className)
            {
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    try
                    {
                        await _viewerHubContext.Clients.Client(senderConnectionId).SendAsync("TerminalOutput", line, className);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to send direct terminal output to client {connId}", senderConnectionId);
                    }

                    try
                    {
                        await _viewerHubContext.Clients.GroupExcept($"device-terminal-{result.DeviceID}", new[] { senderConnectionId }).SendAsync("TerminalOutput", line, className);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to send terminal output to group for device {devId}", result.DeviceID);
                    }
                }
                else
                {
                    try
                    {
                        await _viewerHubContext.Clients.Group($"device-terminal-{result.DeviceID}").SendAsync("TerminalOutput", line, className);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to send terminal output to group for device {devId}", result.DeviceID);
                    }
                }
            }

            await SendTerminalLine(header, "font-weight-bold");

            var sentAnyOutput = false;
            if (result.StandardOutput != null)
            {
                foreach (var rawLine in result.StandardOutput)
                {
                    if (rawLine == null) continue;
                    var split = rawLine.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    foreach (var line in split)
                    {
                        await SendTerminalLine(line, "text-info");
                        sentAnyOutput = true;
                    }
                }
            }

            if (result.ErrorOutput != null)
            {
                foreach (var rawLine in result.ErrorOutput)
                {
                    if (rawLine == null) continue;
                    var split = rawLine.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    foreach (var line in split)
                    {
                        await SendTerminalLine(line, "text-danger");
                        sentAnyOutput = true;
                    }
                }
            }

            if (!sentAnyOutput)
            {
                await SendTerminalLine(string.Empty, string.Empty);
            }

            // Emit ScriptCompleted event for direct broadcast
            try
            {
                var completionData = new
                {
                    deviceId = result.DeviceID,
                    deviceName,
                    hadErrors = result.HadErrors,
                    savedScriptId = result.SavedScriptId,
                    scriptResultId = string.Empty
                };
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    await _viewerHubContext.Clients.Client(senderConnectionId).SendAsync("ScriptCompleted", completionData);
                }
                await _viewerHubContext.Clients.Group($"device-terminal-{result.DeviceID}").SendAsync("ScriptCompleted", completionData);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to send ScriptCompleted notification for device {devId}", result.DeviceID);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to broadcast script result directly for device {deviceId}.", result.DeviceID);
        }
    }

    public async Task ScriptResultViaApi(string commandID, string requestID)
    {
        if (!EnsureAuthenticatedDevice()) return;
        if (ApiScriptCompletions.TryGetValue(requestID, out var tcs))
        {
            tcs.TrySetResult(commandID);
        }
        await _distributedCache.SetStringAsync($"api_script_completion_{requestID}", commandID, new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });

        // LO-2 · Cross-node notification via Redis Pub/Sub
        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var sub = _redis.GetSubscriber();
                await sub.PublishAsync(StackExchange.Redis.RedisChannel.Literal($"zepwire:script:complete:{requestID}"), commandID);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to publish script completion to Redis for request {RequestId}", requestID);
            }
        }
    }

    public async Task SelfServiceAppProgress(string appName, int progress)
    {
        if (Device is null) return;
        var state = progress >= 100 ? "installing" : "downloading";
        await SelfServiceAppStatus(appName, state, progress, null);
    }

    public async Task SelfServiceAppStatus(string appName, string state, int progress, string? error = null)
    {
        if (Device is null) return;
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            state,
            progress,
            error,
            updatedAt = DateTimeOffset.UtcNow
        });
        await _distributedCache.SetStringAsync($"app_progress_{Device.ID}_{appName}", payload, new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
        });
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var workflow = scope.ServiceProvider.GetService<ISelfServiceWorkflowService>();
            workflow?.RecordDeploymentStatus(
                Device.OrganizationID ?? string.Empty,
                Device.ID,
                Device.DeviceName ?? Device.ID,
                appName,
                state,
                error);
        }
        catch { }
    }

    public async Task UpdateSoftwareInventory(List<SoftwareItem> softwareList)
    {
        if (Device is null || softwareList is null) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();

            var existing = await db.DeviceSoftware
                .Where(x => x.DeviceID == Device.ID)
                .ToListAsync();

            var hasBaseline = existing.Count > 0;
            var deviceLabel = !string.IsNullOrWhiteSpace(Device.DeviceName) ? Device.DeviceName : Device.ID;
            var orgId = Device.OrganizationID;
            if (string.IsNullOrWhiteSpace(orgId))
            {
                var dbDevice = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.ID == Device.ID);
                orgId = dbDevice?.OrganizationID ?? string.Empty;
            }

            var now = DateTimeOffset.UtcNow;
            var incomingMap = softwareList
                .Where(s => !string.IsNullOrWhiteSpace(s.Name))
                .GroupBy(s => s.Name.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.First());

            // Remove uninstalled apps (present in DB but not in incoming scan)
            var toDelete = existing
                .Where(e => !incomingMap.ContainsKey(e.Name.Trim().ToLowerInvariant()))
                .ToList();
            if (toDelete.Count > 0)
            {
                db.DeviceSoftware.RemoveRange(toDelete);

                if (hasBaseline && !string.IsNullOrWhiteSpace(orgId))
                {
                    foreach (var removed in toDelete.Take(25))
                    {
                        var verSuffix = string.IsNullOrWhiteSpace(removed.Version) ? "" : $" (v{removed.Version})";
                        db.Activities.Add(new Activity
                        {
                            OrganizationID = orgId,
                            EntityName = deviceLabel,
                            Type = Zepwire.Shared.ActivityTypes.AppRemoved,
                            Text = $"Uninstalled application '{removed.Name}'{verSuffix} on {deviceLabel}",
                            StatusLabel = "Removed",
                            ActorName = "Zepwire Agent",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
            }

            // Update existing or add new
            var existingMap = existing
                .GroupBy(e => e.Name.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.First());
            var addedLogs = 0;
            foreach (var kvp in incomingMap)
            {
                var item = kvp.Value;
                var newVersion = item.Version?.Trim() ?? "";
                if (existingMap.TryGetValue(kvp.Key, out var existingItem))
                {
                    var oldVersion = existingItem.Version?.Trim() ?? "";
                    if (hasBaseline &&
                        !string.IsNullOrWhiteSpace(orgId) &&
                        !string.IsNullOrWhiteSpace(newVersion) &&
                        !string.Equals(oldVersion, newVersion, StringComparison.OrdinalIgnoreCase) &&
                        addedLogs < 25)
                    {
                        addedLogs++;
                        var fromVer = string.IsNullOrWhiteSpace(oldVersion) ? "unknown" : oldVersion;
                        db.Activities.Add(new Activity
                        {
                            OrganizationID = orgId,
                            EntityName = deviceLabel,
                            Type = Zepwire.Shared.ActivityTypes.AppUpdate,
                            Text = $"Upgraded application '{item.Name.Trim()}' from v{fromVer} to v{newVersion} on {deviceLabel}",
                            StatusLabel = "Upgraded",
                            ActorName = "Zepwire Agent",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    existingItem.Version = newVersion;
                    existingItem.Publisher = item.Publisher?.Trim() ?? "";
                    existingItem.InstallDate = item.InstallDate?.Trim() ?? "";
                    existingItem.UninstallString = item.UninstallString?.Trim() ?? "";
                    existingItem.Architecture = item.Architecture?.Trim() ?? "";
                    existingItem.LastSynced = now;
                }
                else
                {
                    db.DeviceSoftware.Add(new DeviceSoftware
                    {
                        DeviceID = Device.ID,
                        Name = item.Name.Trim(),
                        Version = newVersion,
                        Publisher = item.Publisher?.Trim() ?? "",
                        InstallDate = item.InstallDate?.Trim() ?? "",
                        UninstallString = item.UninstallString?.Trim() ?? "",
                        Architecture = item.Architecture?.Trim() ?? "",
                        LastSynced = now
                    });

                    if (hasBaseline && !string.IsNullOrWhiteSpace(orgId) && addedLogs < 25)
                    {
                        addedLogs++;
                        var verSuffix = string.IsNullOrWhiteSpace(newVersion) ? "" : $" (v{newVersion})";
                        db.Activities.Add(new Activity
                        {
                            OrganizationID = orgId,
                            EntityName = deviceLabel,
                            Type = Zepwire.Shared.ActivityTypes.AppAdded,
                            Text = $"Installed application '{item.Name.Trim()}'{verSuffix} on {deviceLabel}",
                            StatusLabel = "Installed",
                            ActorName = "Zepwire Agent",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
            }

            await db.SaveChangesAsync();
            _logger.LogInformation("Synchronized software inventory for device {DeviceId}: {Count} items recorded.", Device.ID, incomingMap.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update software inventory for device {DeviceId}.", Device?.ID);
        }
    }

    public Task SendConnectionFailedToViewers(List<string> viewerIDs)
    {
        if (!EnsureAuthenticatedDevice() || viewerIDs is null || viewerIDs.Count == 0) return Task.CompletedTask;
        var authorizedViewers = viewerIDs.Where(IsAuthorizedViewerConnection).ToList();
        if (authorizedViewers.Count == 0) return Task.CompletedTask;
        return _viewerHubContext.Clients.Clients(authorizedViewers).SendAsync("ConnectionFailed");
    }

    public Task SendLogs(string logChunk, string requesterConnectionId)
    {
        if (!EnsureAuthenticatedDevice() || !IsAuthorizedCircuitConnection(requesterConnectionId)) return Task.CompletedTask;
        var message = new ReceiveLogsMessage(logChunk);
        return _messenger.Send(message, requesterConnectionId);
    }

    // F-01: agents must never set the shared verification token. The server
    // generates it during proof-of-possession enrolment (DeviceCameOnline);
    // the agent retrieves it via GetServerVerificationToken below. This RPC is
    // intentionally retained as a no-op so older agents fail soft (they will
    // still obtain the server-generated token on their next reconnect).
    public void SetServerVerificationToken(string verificationToken)
    {
        _logger.LogWarning("Ignoring agent-supplied SetServerVerificationToken; tokens are server-generated (F-01).");
    }

    public Task TransferCompleted(string transferId, string requesterId)
    {
        if (!EnsureAuthenticatedDevice() || !IsAuthorizedCircuitConnection(requesterId)) return Task.CompletedTask;
        var message = new TransferCompleteMessage(transferId);
        return _messenger.Send(message, requesterId);
    }

    public async Task TerminalDataReceived(string sessionId, string viewerConnectionId, string base64Data)
    {
        if (!EnsureAuthenticatedDevice() ||
            (!IsAuthorizedViewerConnection(viewerConnectionId) &&
             !ViewerHub.IsAuthorizedTerminalViewer(Device!.ID, viewerConnectionId))) return;
        await _viewerHubContext.Clients.Client(viewerConnectionId).SendAsync("TerminalDataReceived", base64Data);
    }

    public async Task TerminalSessionEnded(string sessionId, string viewerConnectionId)
    {
        if (!EnsureAuthenticatedDevice() ||
            (!IsAuthorizedViewerConnection(viewerConnectionId) &&
             !ViewerHub.IsAuthorizedTerminalViewer(Device!.ID, viewerConnectionId))) return;
        await _viewerHubContext.Clients.Client(viewerConnectionId).SendAsync("TerminalSessionEnded");
    }

    public async Task TerminalOutputForConnection(string viewerConnectionId, string text, string className)
    {
        if (!EnsureAuthenticatedDevice() ||
            (!IsAuthorizedViewerConnection(viewerConnectionId) &&
             !ViewerHub.IsAuthorizedTerminalViewer(Device!.ID, viewerConnectionId))) return;
        try
        {
            await _viewerHubContext.Clients.Client(viewerConnectionId).SendAsync("TerminalOutput", text, className);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to send terminal output to viewer connection {connId}", viewerConnectionId);
        }
    }

    public async Task SendServicesList(string requestId, string jsonList)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonList);
    }

    public async Task SendServiceControlResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendDirectoryContents(string requestId, string jsonList)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonList);
    }

    public async Task SendDeleteResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendFileChunkResult(string requestId, string base64Content)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, base64Content);
    }

    public async Task SendRenameResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendMoveResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendCopyResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendCreateDirectoryResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendCreateFileResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendSoftwareList(string requestId, string jsonList)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonList);
    }

    public async Task SendUninstallSoftwareResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendProcessesList(string requestId, string jsonList)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonList);
    }

    public async Task SendKillProcessResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendRegistryKeyResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendRegistryOpResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendEventLogsResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendEventLogsOpResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendScheduledTasksResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendScheduledTaskOpResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendHardwareHealthResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendSecurityPostureResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);

        var connId = Context.ConnectionId;
        var devId = Device?.ID;
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                if (string.IsNullOrEmpty(devId) && _serviceSessionCache.TryGetByConnectionId(connId, out var dev))
                {
                    devId = dev.ID;
                }

                if (!string.IsNullOrEmpty(devId))
                {
                    var existing = await db.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == devId);
                    int score = 0;
                    string bitLockerKeys = "{}";
                    string sanitizedPostureJson = jsonResult;
                    try
                    {
                        var node = JsonNode.Parse(jsonResult) as JsonObject;
                        if (node != null)
                        {
                            if (node.TryGetPropertyValue("score", out var scNode) && scNode != null && int.TryParse(scNode.ToString(), out var sVal))
                            {
                                score = sVal;
                            }
                            if (node.TryGetPropertyValue("recoveryKeys", out var rkNode) && rkNode != null)
                            {
                                bitLockerKeys = rkNode.ToJsonString();
                                node.Remove("recoveryKeys");
                                sanitizedPostureJson = node.ToJsonString();
                            }
                        }
                    }
                    catch { }

                    var protectedKeys = bitLockerKeys != "{}" && !string.IsNullOrWhiteSpace(bitLockerKeys)
                        ? (_secretProtection.Protect(bitLockerKeys) ?? bitLockerKeys)
                        : "{}";

                    if (existing == null)
                    {
                        db.DeviceSecurityPostures.Add(new DeviceSecurityPosture
                        {
                            ID = Guid.NewGuid().ToString(),
                            DeviceID = devId,
                            Score = score,
                            PostureJson = sanitizedPostureJson,
                            BitLockerKeysJson = protectedKeys,
                            LastSynced = DateTimeOffset.Now
                        });
                    }
                    else
                    {
                        existing.Score = score;
                        existing.PostureJson = sanitizedPostureJson;
                        if (protectedKeys != "{}")
                        {
                            existing.BitLockerKeysJson = protectedKeys;
                        }
                        existing.LastSynced = DateTimeOffset.Now;
                    }
                    await db.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist security posture for device.");
            }
        });
    }

    public async Task SendBitLockerKeyResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);

        var connId = Context.ConnectionId;
        var devId = Device?.ID;
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                if (string.IsNullOrEmpty(devId) && _serviceSessionCache.TryGetByConnectionId(connId, out var dev))
                {
                    devId = dev.ID;
                }

                if (!string.IsNullOrEmpty(devId))
                {
                    var existing = await db.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == devId);
                    if (existing != null)
                    {
                        var dict = new Dictionary<string, object>();
                        try
                        {
                            var unprotected = _secretProtection.Unprotect(existing.BitLockerKeysJson);
                            if (!string.IsNullOrWhiteSpace(unprotected) && unprotected != "{}")
                            {
                                dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(unprotected) ?? new();
                            }
                        }
                        catch { }

                        try
                        {
                            using var doc = System.Text.Json.JsonDocument.Parse(jsonResult);
                            var drive = doc.RootElement.TryGetProperty("drive", out var dr) ? dr.GetString() ?? "C:" : "C:";
                            dict[drive] = System.Text.Json.JsonSerializer.Deserialize<object>(jsonResult) ?? new object();
                            var rawJson = System.Text.Json.JsonSerializer.Serialize(dict);
                            existing.BitLockerKeysJson = _secretProtection.Protect(rawJson) ?? rawJson;
                            existing.LastSynced = DateTimeOffset.Now;
                            await db.SaveChangesAsync();
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist BitLocker recovery key for device.");
            }
        });
    }

    public async Task SendNetworkDiagResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);

        var connId = Context.ConnectionId;
        var devId = Device?.ID;
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                if (string.IsNullOrEmpty(devId) && _serviceSessionCache.TryGetByConnectionId(connId, out var dev))
                {
                    devId = dev.ID;
                }

                if (!string.IsNullOrEmpty(devId))
                {
                    var existing = await db.DeviceNetworkDiagnostics.FirstOrDefaultAsync(x => x.DeviceID == devId);
                    if (existing == null)
                    {
                        db.DeviceNetworkDiagnostics.Add(new DeviceNetworkDiagnostics
                        {
                            ID = Guid.NewGuid().ToString(),
                            DeviceID = devId,
                            DiagnosticsJson = jsonResult,
                            LastSynced = DateTimeOffset.Now
                        });
                    }
                    else
                    {
                        existing.DiagnosticsJson = jsonResult;
                        existing.LastSynced = DateTimeOffset.Now;
                    }
                    await db.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist network diagnostics for device.");
            }
        });
    }

    public async Task SendFlushDnsResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendPingResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }

    public async Task SendTracerouteResult(string requestId, string jsonResult)
    {
        if (!EnsureAuthenticatedDevice()) return;
        await CompleteServiceRequest(requestId, jsonResult);
    }




    private async Task<bool> CheckForDeviceBan(string? orgId, params string[] deviceIdNameOrIPs)
    {
        var settings = await _dataService.GetSettings();
        var bannedList = new List<string>(settings.BannedDevices);
        if (!string.IsNullOrWhiteSpace(orgId))
        {
            var orgConfig = await _dataService.GetOrganizationConfig(orgId);
            if (orgConfig.BannedDevices != null)
            {
                bannedList.AddRange(orgConfig.BannedDevices);
            }
        }

        foreach (var device in deviceIdNameOrIPs)
        {
            if (string.IsNullOrWhiteSpace(device))
            {
                continue;
            }

            if (bannedList.Any(x => !string.IsNullOrWhiteSpace(x) &&
                x.Equals(device, StringComparison.OrdinalIgnoreCase)))
            {
                _logger.LogWarning("Device ID/name/IP ({device}) is banned in org {orgId} or globally. Sending uninstall command.", device, orgId);

                await Clients.Caller.UninstallAgent();
                return true;
            }
        }

        return false;
    }
}
