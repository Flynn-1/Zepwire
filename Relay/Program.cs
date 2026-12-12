using System.Diagnostics;
using System.Net.WebSockets;
using StackExchange.Redis;
using Zepwire.Relay;

var builder = WebApplication.CreateBuilder(args);

var options = new RelayOptions();
builder.Configuration.GetSection(RelayOptions.SectionName).Bind(options);
if (string.IsNullOrWhiteSpace(options.Id))
{
    options.Id = $"{Environment.MachineName}-{Environment.ProcessId}";
}
if (string.IsNullOrWhiteSpace(options.AdvertisedUrl))
{
    options.AdvertisedUrl = builder.Configuration["Kestrel:Endpoints:Https:Url"] ?? "http://localhost:7001";
}
if (string.IsNullOrWhiteSpace(options.SharedSecret))
{
    throw new InvalidOperationException("Relay:SharedSecret must be configured (must match the core server's Relay:SharedSecret).");
}

builder.Services.AddSingleton(options);
builder.Services.AddSingleton<RelaySessionManager>();
builder.Services.AddSingleton(new RelayTokenValidator(options.SharedSecret));

var redisConnection = builder.Configuration.GetConnectionString("Redis");
IConnectionMultiplexer? redis = null;
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    redis = ConnectionMultiplexer.Connect(redisConnection);
    builder.Services.AddSingleton(redis);
}

var app = builder.Build();

var sessions = app.Services.GetRequiredService<RelaySessionManager>();
var validator = app.Services.GetRequiredService<RelayTokenValidator>();
var logger = app.Logger;
var draining = false;

RelayMetrics MetricsFactory()
{
    var cpu = 0d;
    try
    {
        using var process = Process.GetCurrentProcess();
        cpu = process.TotalProcessorTime.TotalMilliseconds;
    }
    catch
    {
        // CPU sampling is best-effort.
    }

    return new RelayMetrics(
        sessions.ActiveSessions,
        sessions.TotalSessions,
        sessions.CurrentThroughputBytesPerSecond,
        cpu);
}

RelayRegistry? registry = null;
if (redis is not null)
{
    registry = new RelayRegistry(redis, sessions, options, app.Services.GetRequiredService<ILogger<RelayRegistry>>(), MetricsFactory);
    app.Lifetime.ApplicationStopping.Register(() => registry.MarkDraining());
    _ = registry.StartAsync(CancellationToken.None);
}

app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.MapGet("/ping", () => Results.Ok(new { pong = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));

app.MapGet("/health", () => draining
    ? Results.StatusCode(503)
    : Results.Ok(new { status = "healthy", relayId = options.Id }));

app.MapGet("/metrics", () =>
{
    var m = MetricsFactory();
    return Results.Ok(new
    {
        relayId = options.Id,
        region = options.Region,
        draining,
        m.ActiveSessions,
        m.TotalSessions,
        m.ThroughputBytesPerSecond,
        m.CpuPercent
    });
});

app.Map("/ws/{token}", async context =>
{
    if (draining)
    {
        context.Response.StatusCode = 503;
        return;
    }

    if (sessions.ActiveSessions >= options.MaxSessions)
    {
        context.Response.StatusCode = 503;
        return;
    }

    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    var token = context.Request.RouteValues["token"]?.ToString();
    if (!validator.TryValidate(token, out var sessionId, out var role))
    {
        context.Response.StatusCode = 401;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    if (!sessions.TryAttach(sessionId, role, socket))
    {
        logger.LogWarning("Relay rejected duplicate {Role} connection for session {SessionId}.", role, sessionId);
        return;
    }

    await sessions.RunPairAsync(sessionId, role, context.RequestAborted);
});

app.Lifetime.ApplicationStopping.Register(() =>
{
    draining = true;
    logger.LogWarning("Relay {RelayId} is draining: no new sessions will be accepted.", options.Id);
});

app.Run();
