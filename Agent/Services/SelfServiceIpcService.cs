using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Zepwire.Shared;

namespace Zepwire.Agent.Services;

/// <summary>
/// Local IPC bridge enabling the unprivileged Desktop Tray / Self-Service UI
/// to perform scoped self-service catalog, install, uninstall, progress, and scan
/// requests without storing or exposing ServerVerificationToken to standard users.
/// </summary>
public class SelfServiceIpcService : BackgroundService
{
    private readonly IConfigService _configService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IAgentHubConnection _agentHubConnection;
    private readonly ILogger<SelfServiceIpcService> _logger;
    private readonly object _scanRateLock = new();
    private DateTimeOffset _lastScanUtc = DateTimeOffset.MinValue;
    private static readonly TimeSpan ScanCooldown = TimeSpan.FromSeconds(10);
    private const int MaxIpcLineLength = 8192;

    private sealed class IpcRequest
    {
        public string Action { get; set; } = string.Empty;
        public string? AppId { get; set; }
        public string? AppName { get; set; }
        public string? Os { get; set; }
        public string? Arch { get; set; }
    }

    private sealed class IpcResponse
    {
        public bool Ok { get; set; }
        public int StatusCode { get; set; }
        public string? Body { get; set; }
        public string? Error { get; set; }
    }

    public SelfServiceIpcService(
        IConfigService configService,
        IHttpClientFactory httpClientFactory,
        IAgentHubConnection agentHubConnection,
        ILogger<SelfServiceIpcService> logger)
    {
        _configService = configService;
        _httpClientFactory = httpClientFactory;
        _agentHubConnection = agentHubConnection;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var endpoint = AppConstants.ResolveSelfServiceIpcEndpoint();

        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = CreateServerStream(endpoint);
                await server.WaitForConnectionAsync(stoppingToken);
                var accepted = server;
                server = null;
                _ = Task.Run(() => HandleClientAsync(accepted, stoppingToken), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                server?.Dispose();
                _logger.LogDebug(ex, "Error in SelfServiceIpcService listener loop.");
                await Task.Delay(1000, stoppingToken);
            }
        }
    }

    private static NamedPipeServerStream CreateServerStream(string endpoint)
    {
        if (OperatingSystem.IsWindows())
        {
            var pipeSecurity = new PipeSecurity();
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow));

            return NamedPipeServerStreamAcl.Create(
                endpoint,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                0,
                0,
                pipeSecurity);
        }

        var parentDir = Path.GetDirectoryName(endpoint);
        if (!string.IsNullOrEmpty(parentDir))
        {
            Directory.CreateDirectory(parentDir);
            try
            {
                File.SetUnixFileMode(
                    parentDir,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                    UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }
            catch { }
        }

        if (File.Exists(endpoint))
        {
            try { File.Delete(endpoint); } catch { }
        }

        var stream = new NamedPipeServerStream(
            endpoint,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        try
        {
            File.SetUnixFileMode(
                endpoint,
                UnixFileMode.UserRead | UnixFileMode.UserWrite |
                UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
                UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
        }
        catch { }

        return stream;
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        await using (pipe)
        {
            try
            {
                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

                var line = await reader.ReadLineAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(line))
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(new IpcResponse { Ok = false, StatusCode = 400, Error = "Empty request." }));
                    return;
                }

                if (line.Length > MaxIpcLineLength)
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(new IpcResponse { Ok = false, StatusCode = 413, Error = "Request payload too large." }));
                    return;
                }

                var request = JsonSerializer.Deserialize<IpcRequest>(line, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (request is null || string.IsNullOrWhiteSpace(request.Action) || request.Action.Length > 32)
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(new IpcResponse { Ok = false, StatusCode = 400, Error = "Invalid request." }));
                    return;
                }

                var response = await DispatchAsync(request, cancellationToken);
                await writer.WriteLineAsync(JsonSerializer.Serialize(response));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error handling SelfService IPC request.");
            }
        }
    }

    private static bool IsValidOptionalParam(string? value, int maxLength)
    {
        if (value is null) return true;
        if (value.Length > maxLength) return false;
        foreach (var c in value)
        {
            if (char.IsControl(c)) return false;
        }
        return true;
    }

    private async Task<IpcResponse> DispatchAsync(IpcRequest req, CancellationToken cancellationToken)
    {
        if (!IsValidOptionalParam(req.AppId, 128) ||
            !IsValidOptionalParam(req.AppName, 256) ||
            !IsValidOptionalParam(req.Os, 64) ||
            !IsValidOptionalParam(req.Arch, 64))
        {
            return new IpcResponse { Ok = false, StatusCode = 400, Error = "Invalid request parameters." };
        }

        var connInfo = _configService.GetConnectionInfo();
        var host = connInfo.Host?.Trim().TrimEnd('/');
        var deviceId = connInfo.DeviceID?.Trim();
        var token = connInfo.ServerVerificationToken;

        switch (req.Action.Trim().ToLowerInvariant())
        {
            case "scan":
                lock (_scanRateLock)
                {
                    var now = DateTimeOffset.UtcNow;
                    if (now - _lastScanUtc < ScanCooldown)
                    {
                        return new IpcResponse { Ok = false, StatusCode = 429, Error = "Scan rate limit exceeded. Please wait before scanning again." };
                    }
                    _lastScanUtc = now;
                }
                await _agentHubConnection.SendHeartbeat();
                return new IpcResponse { Ok = true, StatusCode = 200, Body = "{\"message\":\"Scan triggered.\"}" };

            case "list":
                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(token))
                {
                    return new IpcResponse { Ok = false, StatusCode = 503, Error = "Agent is not configured or verified." };
                }
                var listUrl = $"{host}/api/SelfServiceApps?deviceId={Uri.EscapeDataString(deviceId)}&os={Uri.EscapeDataString(req.Os ?? string.Empty)}&arch={Uri.EscapeDataString(req.Arch ?? string.Empty)}";
                return await SendSignedRequestAsync(HttpMethod.Get, listUrl, null, token, cancellationToken);

            case "progress":
                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(token))
                {
                    return new IpcResponse { Ok = false, StatusCode = 503, Error = "Agent is not configured or verified." };
                }
                var progressUrl = $"{host}/api/SelfServiceApps/progress?deviceId={Uri.EscapeDataString(deviceId)}&appName={Uri.EscapeDataString(req.AppName ?? string.Empty)}";
                return await SendSignedRequestAsync(HttpMethod.Get, progressUrl, null, token, cancellationToken);

            case "install":
                if (string.IsNullOrWhiteSpace(req.AppId) && string.IsNullOrWhiteSpace(req.AppName))
                {
                    return new IpcResponse { Ok = false, StatusCode = 400, Error = "AppId or AppName is required." };
                }
                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(token))
                {
                    return new IpcResponse { Ok = false, StatusCode = 503, Error = "Agent is not configured or verified." };
                }
                var installPayload = new
                {
                    DeviceId = deviceId,
                    AppId = req.AppId,
                    Name = req.AppName ?? string.Empty
                };
                return await SendSignedRequestAsync(
                    HttpMethod.Post,
                    $"{host}/api/SelfServiceApps/install",
                    JsonSerializer.Serialize(installPayload),
                    token,
                    cancellationToken);

            case "uninstall":
                if (string.IsNullOrWhiteSpace(req.AppId) && string.IsNullOrWhiteSpace(req.AppName))
                {
                    return new IpcResponse { Ok = false, StatusCode = 400, Error = "AppId or AppName is required." };
                }
                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(token))
                {
                    return new IpcResponse { Ok = false, StatusCode = 503, Error = "Agent is not configured or verified." };
                }
                var uninstallPayload = new
                {
                    DeviceId = deviceId,
                    AppId = req.AppId,
                    Name = req.AppName ?? string.Empty
                };
                return await SendSignedRequestAsync(
                    HttpMethod.Post,
                    $"{host}/api/SelfServiceApps/uninstall",
                    JsonSerializer.Serialize(uninstallPayload),
                    token,
                    cancellationToken);

            default:
                return new IpcResponse { Ok = false, StatusCode = 400, Error = "Unsupported action." };
        }
    }

    private async Task<IpcResponse> SendSignedRequestAsync(
        HttpMethod method,
        string url,
        string? jsonBody,
        string verificationToken,
        CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient();
        using var httpReq = new HttpRequestMessage(method, url);
        httpReq.Headers.TryAddWithoutValidation(AppConstants.DeviceVerificationTokenHeaderName, verificationToken);

        if (jsonBody is not null)
        {
            httpReq.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        using var resp = await client.SendAsync(httpReq, cancellationToken);
        var body = await resp.Content.ReadAsStringAsync(cancellationToken);
        return new IpcResponse
        {
            Ok = resp.IsSuccessStatusCode,
            StatusCode = (int)resp.StatusCode,
            Body = body,
            Error = resp.IsSuccessStatusCode ? null : body
        };
    }
}
