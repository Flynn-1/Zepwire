using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Utilities;

namespace Zepwire.Server.Services;

public interface IRemediationDispatcherService
{
    void EnqueueRemediationCheck(string deviceId, string organizationId, string alertType, string? deviceOs = null);
}

public class RemediationDispatcherService : BackgroundService, IRemediationDispatcherService
{
    private readonly System.Threading.Channels.Channel<(string DeviceId, string OrgId, string AlertType, string? DeviceOs)> _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RemediationDispatcherService> _logger;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;

    public RemediationDispatcherService(
        IServiceScopeFactory scopeFactory,
        ILogger<RemediationDispatcherService> logger,
        IAgentHubSessionCache sessionCache,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _sessionCache = sessionCache;
        _agentHubContext = agentHubContext;
        _queue = System.Threading.Channels.Channel.CreateUnbounded<(string, string, string, string?)>();
    }

    public void EnqueueRemediationCheck(string deviceId, string organizationId, string alertType, string? deviceOs = null)
    {
        _queue.Writer.TryWrite((deviceId, organizationId, alertType, deviceOs));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (deviceId, orgId, alertType, deviceOs) in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDb>();

                var policy = await dbContext.RemediationPolicies
                    .FirstOrDefaultAsync(x =>
                        x.OrganizationID == orgId &&
                        x.IsEnabled &&
                        x.AlertType == alertType &&
                        (string.IsNullOrEmpty(x.TargetOs) || string.IsNullOrEmpty(deviceOs) || x.TargetOs == deviceOs),
                        stoppingToken);

                if (policy != null)
                {
                    _logger.LogInformation($"Auto-remediation triggered for {deviceId} (Alert: {alertType})");

                    var scriptRun = new ScriptRun
                    {
                        OrganizationID = orgId,
                        RunAt = DateTimeOffset.Now,
                        SavedScriptId = policy.SavedScriptId,
                        RunOnNextConnect = false,
                        Initiator = $"Auto-Remediation: {alertType}",
                        InputType = ScriptInputType.ScheduledScript
                    };

                    dbContext.ScriptRuns.Add(scriptRun);
                    await dbContext.SaveChangesAsync(stoppingToken);

                    if (_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
                    {
                        var expiringTokenService = scope.ServiceProvider.GetRequiredService<IExpiringTokenService>();
                        var authToken = expiringTokenService.GetToken(Time.Now.AddMinutes(15), orgId, deviceId, policy.SavedScriptId);

                        await _agentHubContext.Clients.Client(connectionId).RunScript(
                            policy.SavedScriptId,
                            scriptRun.Id,
                            "System Auto-Remediation",
                            ScriptInputType.ScheduledScript,
                            authToken,
                            true,
                            string.Empty);
                    }
                    else
                    {
                        _logger.LogWarning($"Device {deviceId} is offline, unable to run remediation script immediately.");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing remediation queue.");
            }
        }
    }
}
