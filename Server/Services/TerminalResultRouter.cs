using System;
using System.Threading;
using System.Threading.Tasks;
using Bitbound.SimpleMessenger;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Models.Messages;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Services
{
    public class TerminalResultRouter : IHostedService
    {
        private readonly IMessenger _messenger;
        private readonly IHubContext<ViewerHub> _viewerHubContext;
        private readonly IAppDbFactory _appDbFactory;
        private readonly ILogger<TerminalResultRouter> _logger;
        private IDisposable? _registration;

        public TerminalResultRouter(
            IMessenger messenger,
            IHubContext<ViewerHub> viewerHubContext,
            IAppDbFactory appDbFactory,
            ILogger<TerminalResultRouter> logger)
        {
            _messenger = messenger;
            _viewerHubContext = viewerHubContext;
            _appDbFactory = appDbFactory;
            _logger = logger;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("TerminalResultRouter hosted service is starting.");

            _registration = _messenger.Register<ScriptResultMessage>(this, async (subscriber, message) =>
            {
                try
                {
                    var result = message.ScriptResult;
                    var connectionId = result.SenderConnectionID;

                    if (string.IsNullOrWhiteSpace(connectionId))
                    {
                        return;
                    }

                    _logger.LogInformation("Received ScriptResultMessage for connection {connectionId}. Processing...", connectionId);

                    string? deviceName = result.DeviceID;
                    using (var dbContext = _appDbFactory.GetContext())
                    {
                        var device = await dbContext.Devices.FindAsync(result.DeviceID);
                        if (device != null)
                        {
                            deviceName = device.DeviceName;

                            // Record persistent terminal command audit entry
                            dbContext.Activities.Add(new Activity
                            {
                                OrganizationID = device.OrganizationID,
                                EntityName = device.DeviceName ?? device.ID,
                                Type = Zepwire.Shared.ActivityTypes.CommandExecution,
                                Text = $"Terminal execution completed on {device.DeviceName}",
                                StatusLabel = "Completed",
                                CreatedAt = DateTime.UtcNow
                            });
                            await dbContext.SaveChangesAsync();
                        }
                    }

                    var header = $"{deviceName ?? result.DeviceID} @ {result.TimeStamp}";
                    var client = _viewerHubContext.Clients.Client(connectionId);

                    if (client != null)
                    {
                        await client.SendAsync("TerminalOutput", header, "font-weight-bold");

                        foreach (var line in result.StandardOutput ?? Array.Empty<string>())
                        {
                            await client.SendAsync("TerminalOutput", line, "text-info");
                        }

                        foreach (var line in result.ErrorOutput ?? Array.Empty<string>())
                        {
                            await client.SendAsync("TerminalOutput", line, "text-danger");
                        }

                        _logger.LogInformation("Successfully sent terminal output to connection {connectionId}.", connectionId);
                    }
                    else
                    {
                        _logger.LogWarning("No ViewerHub client connection found for ID {connectionId}.", connectionId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error routing script result message to ViewerHub client.");
                }
            });

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("TerminalResultRouter hosted service is stopping.");
            _registration?.Dispose();
            return Task.CompletedTask;
        }
    }
}
