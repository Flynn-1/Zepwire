using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace Zepwire.Shared.Utilities;

public static class AppVersionHelper
{
    public static string GetAppVersion(string defaultVersion = "7.8.0")
    {
        try
        {
            var entryAssembly = Assembly.GetEntryAssembly() ?? typeof(AppVersionHelper).Assembly;

            // 1. Try InformationalVersion attribute (e.g. from Version in csproj)
            var infoVer = entryAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer))
            {
                var clean = infoVer.Split('+')[0].Trim();
                if (Version.TryParse(clean, out var parsedInfo))
                {
                    return parsedInfo.ToString(3);
                }
            }

            // 2. Try Assembly Version
            var asmVer = entryAssembly.GetName().Version;
            if (asmVer != null && asmVer != new Version(0, 0, 0, 0))
            {
                return asmVer.ToString(3);
            }

            // 3. Try File Version from assembly location
            var filePath = entryAssembly.Location;
            if (TryGetFileVersion(filePath, out var asmVersion))
            {
                return asmVersion;
            }

            // 4. Try File Version from Environment.ProcessPath
            if (TryGetFileVersion(Environment.ProcessPath, out var exeVersion))
            {
                return exeVersion;
            }

            return defaultVersion;
        }
        catch
        {
            return defaultVersion;
        }
    }

    private static bool TryGetFileVersion(string? filePath, out string version)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                var versionInfo = FileVersionInfo.GetVersionInfo(filePath);
                if (Version.TryParse(versionInfo.FileVersion, out var parsed))
                {
                    version = parsed.ToString(3);
                    return true;
                }
            }
        }
        catch
        {
            // Ignored.
        }

        version = string.Empty;
        return false;
    }
}
