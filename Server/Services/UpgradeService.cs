namespace Zepwire.Server.Services;

public interface IUpgradeService
{
    Version GetCurrentVersion();
    string GetCurrentVersionString();
    bool IsVersionOutdated(string? deviceVersionString, Version? currentVersion = null);
    Task<bool> IsNewVersionAvailable();
}

public class UpgradeService : IUpgradeService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<UpgradeService> _logger;
    private Version? _currentVersion;

    public UpgradeService(IHttpClientFactory httpClientFactory, ILogger<UpgradeService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public Version GetCurrentVersion()
    {
        try
        {
            if (_currentVersion is not null)
            {
                return _currentVersion;
            }

            var asmVersion = typeof(UpgradeService).Assembly.GetName().Version;
            if (asmVersion is not null)
            {
                _currentVersion = asmVersion;
                return _currentVersion;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while getting current version.");
        }

        _currentVersion = new(1, 0);
        return _currentVersion;
    }

    public string GetCurrentVersionString()
    {
        var ver = GetCurrentVersion();
        return ver.Revision > 0 ? ver.ToString(4) : ver.ToString(3);
    }

    public bool IsVersionOutdated(string? deviceVersionString, Version? currentVersion = null)
    {
        if (string.IsNullOrWhiteSpace(deviceVersionString))
        {
            return true;
        }

        if (!Version.TryParse(deviceVersionString.Trim(), out var devVersion))
        {
            return true;
        }

        var cur = currentVersion ?? GetCurrentVersion();

        var devBuild = devVersion.Build >= 0 ? devVersion.Build : 0;
        var curBuild = cur.Build >= 0 ? cur.Build : 0;
        var devRev = devVersion.Revision >= 0 ? devVersion.Revision : 0;
        var curRev = cur.Revision >= 0 ? cur.Revision : 0;

        var normalizedDev = new Version(devVersion.Major, devVersion.Minor, devBuild, devRev);
        var normalizedCur = new Version(cur.Major, cur.Minor, curBuild, curRev);

        return normalizedDev < normalizedCur;
    }
    public async Task<bool> IsNewVersionAvailable()
    {

        try
        {
            using var client = _httpClientFactory.CreateClient();
            var response = await client.GetAsync("https://github.com/zepwire/Zepwire/releases/latest");
            var versionTag = $"{response.RequestMessage?.RequestUri}".Split("/").LastOrDefault();
            if (string.IsNullOrWhiteSpace(versionTag))
            {
                return false;
            }
            var versionString = versionTag[1..];
            var remoteVersion = Version.Parse(versionString);

            var filePath = Directory.GetFiles(Directory.GetCurrentDirectory(), "Zepwire_Server.dll", SearchOption.AllDirectories).First();
            var fileVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(filePath).FileVersion;
            if (string.IsNullOrWhiteSpace(fileVersion))
            {
                return false;
            }
            var localVersion = Version.Parse(fileVersion);

            if (remoteVersion > localVersion)
            {
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to retrieve latest version info.");
        }

        return false;
    }
}
