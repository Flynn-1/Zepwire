namespace Zepwire.Server.Services;

/// <summary>
/// Identity of this server process within a multi-instance deployment,
/// plus the graceful-drain flag set when the host begins shutting down.
/// </summary>
public interface IServerInstanceInfo
{
    string InstanceId { get; }
    string? AdvertisedUrl { get; }
    bool IsDraining { get; }
    void BeginDrain();
}

public sealed class ServerInstanceInfo : IServerInstanceInfo
{
    private volatile bool _isDraining;

    public ServerInstanceInfo(IConfiguration configuration)
    {
        InstanceId = configuration["Instance:Id"]
            ?? $"{Environment.MachineName}-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var advertised = configuration["Instance:AdvertisedUrl"];
        AdvertisedUrl = string.IsNullOrWhiteSpace(advertised) ? null : advertised.TrimEnd('/');
    }

    public string InstanceId { get; }

    public string? AdvertisedUrl { get; }

    public bool IsDraining => _isDraining;

    public void BeginDrain() => _isDraining = true;
}
