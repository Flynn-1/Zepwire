using Zepwire.Shared.Primitives;
using Zepwire.Shared.Utilities;

namespace Zepwire.Shared.Services;
public static class FileLoggerDefaults
{
    private static readonly SemaphoreSlim _logLock = new(1, 1);

    public static string LogsFolderPath
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                var logsPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "Zepwire",
                    "Logs");

                if (EnvironmentHelper.IsDebug)
                {
                    logsPath += "_Debug";
                }
                return logsPath;
            }

            if (OperatingSystem.IsMacOS())
            {
                if (EnvironmentHelper.IsDebug)
                {
                    return "/var/log/zepwire_debug";
                }
                if (Environment.UserName != "root")
                {
                    var userLogs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "Zepwire");
                    return userLogs;
                }
                return "/var/log/zepwire";
            }

            if (OperatingSystem.IsLinux())
            {
                if (EnvironmentHelper.IsDebug)
                {
                    return "/var/log/zepwire_debug";
                }
                return "/var/log/zepwire";
            }

            throw new PlatformNotSupportedException();
        }
    }

    public static async Task<IDisposable> AcquireLock(CancellationToken cancellationToken = default)
    {
        await _logLock.WaitAsync(cancellationToken);
        return new CallbackDisposable(() => _logLock.Release());
    }

    public static IDisposable AcquireLockSync(int timeoutMs = 5000)
    {
        _logLock.Wait(timeoutMs);
        return new CallbackDisposable(() => _logLock.Release());
    }

    public static string GetLogPath(string componentName) => 
        Path.Combine(LogsFolderPath, componentName, $"LogFile_{DateTime.Now:yyyy-MM-dd}.log");

}
