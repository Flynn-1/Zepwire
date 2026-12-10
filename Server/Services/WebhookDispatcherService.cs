using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Zepwire.Server.Data;

namespace Zepwire.Server.Services;

public interface IWebhookDispatcherService
{
    void EnqueueEvent(string organizationId, string eventType, object payload);
}

public class WebhookDispatcherService : BackgroundService, IWebhookDispatcherService
{
    private readonly Channel<WebhookEvent> _channel;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<WebhookDispatcherService> _logger;
    private readonly HttpClient _httpClient;

    public WebhookDispatcherService(
        IServiceProvider serviceProvider,
        ILogger<WebhookDispatcherService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _channel = Channel.CreateUnbounded<WebhookEvent>();
        _httpClient = SafeOutboundHttpValidator.CreateSafeHttpClient(TimeSpan.FromSeconds(15));
    }

    public void EnqueueEvent(string organizationId, string eventType, object payload)
    {
        _channel.Writer.TryWrite(new WebhookEvent(organizationId, eventType, payload));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var secretProtection = _serviceProvider.GetService<ISecretProtectionService>() ?? SecretProtectionService.Fallback;

        await foreach (var webhookEvent in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();

                var endpoints = db.WebhookEndpoints
                    .Where(x => x.OrganizationID == webhookEvent.OrganizationId && x.IsEnabled)
                    .ToList();

                if (!endpoints.Any())
                {
                    continue;
                }

                var nowTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var jsonPayload = JsonSerializer.Serialize(new
                {
                    EventType = webhookEvent.EventType,
                    Data = webhookEvent.Payload,
                    Timestamp = nowTimestamp
                });

                foreach (var endpoint in endpoints)
                {
                    var (isSafeUrl, urlError, _) = await SafeOutboundHttpValidator.ValidateUrlAsync(endpoint.Url, requireHttps: false, stoppingToken);
                    if (!isSafeUrl)
                    {
                        _logger.LogWarning("Blocked outbound webhook delivery to unsafe URL {Url}: {Error}", endpoint.Url, urlError);
                        continue;
                    }

                    var plainSecret = secretProtection.Unprotect(endpoint.SecretToken);
                    var deliveryId = Guid.NewGuid().ToString();
                    var maxAttempts = 3;
                    var success = false;

                    for (var attempt = 1; attempt <= maxAttempts && !success; attempt++)
                    {
                        try
                        {
                            using var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                            content.Headers.Add("X-Zepwire-Delivery-ID", deliveryId);

                            if (!string.IsNullOrWhiteSpace(plainSecret))
                            {
                                var signaturePayload = $"t={nowTimestamp}.{jsonPayload}";
                                using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(plainSecret));
                                var hash = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(signaturePayload))).ToLowerInvariant();
                                content.Headers.Add("X-Zepwire-Signature", $"t={nowTimestamp},v1={hash}");
                            }

                            using var response = await _httpClient.PostAsync(endpoint.Url, content, stoppingToken);

                            if (response.IsSuccessStatusCode)
                            {
                                success = true;
                            }
                            else
                            {
                                _logger.LogWarning("Webhook to {Url} failed on attempt {Attempt}/{Max} with status {StatusCode}", endpoint.Url, attempt, maxAttempts, response.StatusCode);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Failed to send webhook to {Url} on attempt {Attempt}/{Max}", endpoint.Url, attempt, maxAttempts);
                        }

                        if (!success && attempt < maxAttempts)
                        {
                            var delaySeconds = (int)Math.Pow(2, attempt);
                            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing webhook event");
            }
        }
    }

    private record WebhookEvent(string OrganizationId, string EventType, object Payload);
}
