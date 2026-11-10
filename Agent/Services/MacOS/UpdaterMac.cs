using Zepwire.Agent.Interfaces;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services.MacOS;

public class UpdaterMac : IUpdater
{
    public Task BeginChecking()
    {
        return Task.CompletedTask;
    }

    public Task CheckForUpdates()
    {
        return Task.CompletedTask;
    }

    public Task InstallLatestVersion(string? etag = null)
    {
        return Task.CompletedTask;
    }
}
