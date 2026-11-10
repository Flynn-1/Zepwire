using System.Threading.Tasks;

namespace Zepwire.Agent.Interfaces;

public interface IUpdater
{
    Task BeginChecking();
    Task CheckForUpdates();
    Task InstallLatestVersion(string? etag = null);
}