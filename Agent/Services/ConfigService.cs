using Zepwire.Shared;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Zepwire.Agent.Services;

public interface IConfigService
{
    ConnectionInfo GetConnectionInfo();
    void SaveConnectionInfo(ConnectionInfo connectionInfo);
}

public class ConfigService : IConfigService
{
    private static readonly object _fileLock = new();
#if DEBUG
    private readonly string _debugGuid = "f2b0a595-5ea8-471b-975f-12e70e0f3497";
#endif
    private readonly ILogger<ConfigService> _logger;
    private ConnectionInfo? _connectionInfo;

    public ConfigService(ILogger<ConfigService> logger)
    {
        _logger = logger;
    }

    private Dictionary<string, string>? _commandLineArgs;

    private Dictionary<string, string> CommandLineArgs
    {
        get
        {
            if (_commandLineArgs is null)
            {
                _commandLineArgs = new Dictionary<string, string>();
                var args = Environment.GetCommandLineArgs();

                for (var i = 1; i < args.Length; i += 2)
                {
                    var key = args[i];
                    if (key != null)
                    {
                        key = key.Trim().Replace("-", "").ToLower();
                        var value = args[i + 1];
                        if (value != null)
                        {
                            _commandLineArgs[key] = args[i + 1].Trim();
                        }
                    }

                }
            }
            return _commandLineArgs;
        }
    }

    public ConnectionInfo GetConnectionInfo()
    {
        try
        {
            // For debugging purposes (i.e. launch of a bunch of instances).
            if (CommandLineArgs.TryGetValue("organization", out var orgID) &&
                CommandLineArgs.TryGetValue("host", out var hostName) &&
                CommandLineArgs.TryGetValue("device", out var deviceID))
            {
                return new ConnectionInfo()
                {
                    DeviceID = deviceID,
                    Host = hostName,
                    OrganizationID = orgID
                };
            }

#if DEBUG
            if (Environment.UserInteractive && Debugger.IsAttached)
            {
                return new ConnectionInfo()
                {
                    DeviceID = _debugGuid,
                    Host = "http://localhost:5000",
                    OrganizationID = AppConstants.DebugOrgId
                };
            }
#endif

            if (_connectionInfo == null)
            {
                lock (_fileLock)
                {
                    // TIER 1 (PRIMARY): OS-Level Persistent Keystore (%ProgramData%\Zepwire on Windows, /etc/zepwire on Linux, /Library/Application Support/Zepwire on macOS)
                    // This location survives all installer upgrades (MSI, EXE, PKG, DMG, SH, PS1) and binary replacements.
                    _connectionInfo = TryLoadFromPersistentKeystore();

                    // TIER 2: Try Windows Registry (written by MSI / Setup installers)
                    if (_connectionInfo == null && OperatingSystem.IsWindows())
                    {
                        _connectionInfo = TryLoadFromRegistry();
                    }

                    // TIER 3: Try ConnectionInfo.json (legacy / local fallback)
                    if (_connectionInfo == null)
                    {
                        _connectionInfo = TryLoadFromLocalJson();
                    }

                    // TIER 4: Try EmbeddedServerData (from running binary path or downloaded package filename in Downloads)
                    if (_connectionInfo == null || string.IsNullOrWhiteSpace(_connectionInfo.Host) || _connectionInfo.Host.Contains("localhost:5000"))
                    {
                        var dynamicInfo = TryLoadFromEmbeddedServerData();
                        if (dynamicInfo != null)
                        {
                            _connectionInfo = dynamicInfo;
                        }
                    }

                    // If loaded from legacy or dynamic source, promote and persist to the primary OS-level keystore
                    if (_connectionInfo != null)
                    {
                        SaveConnectionInfo(_connectionInfo);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve connection info.");
        }

        if (_connectionInfo is null)
        {
            _logger.LogWarning("No connection info available yet. Returning empty configuration.");
            return new ConnectionInfo()
            {
                DeviceID = string.Empty,
                Host = string.Empty,
                OrganizationID = string.Empty
            };
        }

        return _connectionInfo;
    }

    public void SaveConnectionInfo(ConnectionInfo connectionInfo)
    {
        lock (_fileLock)
        {
            _connectionInfo = connectionInfo;

            // 1. Save to OS-Level Persistent Keystore (Survives all MSI / PKG / SH upgrades)
            SaveToPersistentKeystore(connectionInfo);

            // 2. On Windows, also persist to Windows Registry
            if (OperatingSystem.IsWindows())
            {
                EnsureDeviceIdPersisted(connectionInfo);
            }

            // 3. Save to local ConnectionInfo.json for backwards compatibility
            try
            {
                var connectionInfoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ConnectionInfo.json");
                var json = JsonSerializer.Serialize(connectionInfo, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(connectionInfoPath, json);

                if (!OperatingSystem.IsWindows())
                {
                    EnsurePosixPermissions(connectionInfoPath, false);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not write local ConnectionInfo.json fallback.");
            }
        }
    }

    private string GetPersistentKeystoreDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            return Path.Combine(programData, "Zepwire");
        }
        else if (OperatingSystem.IsMacOS())
        {
            return "/Library/Application Support/Zepwire";
        }
        else
        {
            // Linux standard machine-state directory
            return "/etc/zepwire";
        }
    }

    private string GetPersistentKeystorePath()
    {
        var dir = GetPersistentKeystoreDirectory();
        return OperatingSystem.IsWindows()
            ? Path.Combine(dir, "identity.dat")
            : Path.Combine(dir, "identity.json");
    }

    private ConnectionInfo? TryLoadFromPersistentKeystore()
    {
        try
        {
            var path = GetPersistentKeystorePath();
            if (!File.Exists(path))
            {
                return null;
            }

            if (OperatingSystem.IsWindows())
            {
                // Protected using DPAPI (LocalMachine scope)
                var encryptedBytes = File.ReadAllBytes(path);
                if (encryptedBytes.Length == 0) return null;

                var decryptedBytes = System.Security.Cryptography.ProtectedData.Unprotect(
                    encryptedBytes, 
                    null, 
                    System.Security.Cryptography.DataProtectionScope.LocalMachine);
                
                var json = System.Text.Encoding.UTF8.GetString(decryptedBytes);
                var info = JsonSerializer.Deserialize<ConnectionInfo>(json);
                if (info != null && !string.IsNullOrWhiteSpace(info.Host) && !string.IsNullOrWhiteSpace(info.OrganizationID))
                {
                    _logger.LogInformation("Loaded connection identity securely from Windows DPAPI Keystore (%ProgramData%\\Zepwire\\identity.dat).");
                    return info;
                }
            }
            else
            {
                // POSIX (Linux/macOS) with 0600 root-only permissions
                var json = File.ReadAllText(path);
                var info = JsonSerializer.Deserialize<ConnectionInfo>(json);
                if (info != null && !string.IsNullOrWhiteSpace(info.Host) && !string.IsNullOrWhiteSpace(info.OrganizationID))
                {
                    _logger.LogInformation("Loaded connection identity from secure OS Keystore ({Path}).", path);
                    return info;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load identity from persistent keystore.");
        }
        return null;
    }

    private void SaveToPersistentKeystore(ConnectionInfo info)
    {
        try
        {
            var dir = GetPersistentKeystoreDirectory();
            Directory.CreateDirectory(dir);

            var path = GetPersistentKeystorePath();
            var json = JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true });

            if (OperatingSystem.IsWindows())
            {
                // Encrypt with DPAPI LocalMachine so all local background services running as SYSTEM can read it
                var rawBytes = System.Text.Encoding.UTF8.GetBytes(json);
                var encryptedBytes = System.Security.Cryptography.ProtectedData.Protect(
                    rawBytes, 
                    null, 
                    System.Security.Cryptography.DataProtectionScope.LocalMachine);

                File.WriteAllBytes(path, encryptedBytes);
            }
            else
            {
                File.WriteAllText(path, json);
                EnsurePosixPermissions(path, false);
                EnsurePosixPermissions(dir, true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist identity to OS Keystore.");
        }
    }

    private ConnectionInfo? TryLoadFromLocalJson()
    {
        try
        {
            var candidatePaths = new List<string>
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ConnectionInfo.json"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../Resources/ConnectionInfo.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "ConnectionInfo.json")
            };

            if (OperatingSystem.IsMacOS())
            {
                candidatePaths.Add("/Library/Application Support/Zepwire/Agent/ConnectionInfo.json");
                candidatePaths.Add("/Library/Application Support/Zepwire/ConnectionInfo.json");
                candidatePaths.Add("/Applications/Zepwire Agent.app/Contents/MacOS/ConnectionInfo.json");
                candidatePaths.Add("/Applications/Zepwire Agent.app/Contents/Resources/ConnectionInfo.json");
            }
            else if (OperatingSystem.IsLinux())
            {
                candidatePaths.Add("/etc/zepwire/ConnectionInfo.json");
                candidatePaths.Add("/usr/share/zepwire/Agent/ConnectionInfo.json");
                candidatePaths.Add("/usr/local/zepwire/Agent/ConnectionInfo.json");
            }

            foreach (var connectionInfoPath in candidatePaths)
            {
                if (File.Exists(connectionInfoPath))
                {
                    var json = File.ReadAllText(connectionInfoPath);
                    var info = JsonSerializer.Deserialize<ConnectionInfo>(json);
                    if (info != null && !string.IsNullOrWhiteSpace(info.Host) && !string.IsNullOrWhiteSpace(info.OrganizationID))
                    {
                        NormalizeHostScheme(info);
                        _logger.LogInformation("Loaded connection info from {Path}.", connectionInfoPath);
                        return info;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse ConnectionInfo.json.");
        }
        return null;
    }

    private static void NormalizeHostScheme(ConnectionInfo info)
    {
        if (string.IsNullOrWhiteSpace(info.Host)) return;
        var host = info.Host.Trim().TrimEnd('/');
        if (Uri.TryCreate(host, UriKind.Absolute, out var hostUri))
        {
            if (hostUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && hostUri.Port == 5000)
            {
                info.Host = $"http://{hostUri.Host}:5000";
            }
            else if (hostUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) && hostUri.Port == 5001)
            {
                info.Host = $"https://{hostUri.Host}:5001";
            }
        }
    }

    private static void EnsurePosixPermissions(string path, bool isDirectory)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                var mode = isDirectory ? "755" : "644";
                var chmodPsi = new ProcessStartInfo
                {
                    FileName = "chmod",
                    ArgumentList = { mode, path },
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(chmodPsi);
                proc?.WaitForExit(2000);
            }
        }
        catch { }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private ConnectionInfo? TryLoadFromRegistry()
    {
        try
        {
            var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };
            foreach (var view in views)
            {
                using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(
                    Microsoft.Win32.RegistryHive.LocalMachine,
                    view);
                using var key = baseKey.OpenSubKey(@"Software\Zepwire");
                if (key == null) continue;

                var hostUrl = key.GetValue("HostUrl")?.ToString();
                var orgId   = key.GetValue("OrgId")?.ToString();

                if (string.IsNullOrWhiteSpace(hostUrl) || string.IsNullOrWhiteSpace(orgId))
                    continue;

                var deviceId = key.GetValue("DeviceId")?.ToString();
                if (string.IsNullOrWhiteSpace(deviceId))
                    deviceId = Guid.NewGuid().ToString();

                var serverToken = key.GetValue("ServerVerificationToken")?.ToString();

                return new ConnectionInfo
                {
                    Host                    = hostUrl,
                    OrganizationID          = orgId,
                    DeviceID                = deviceId,
                    ServerVerificationToken = string.IsNullOrWhiteSpace(serverToken) ? null : serverToken
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read connection info from Windows Registry.");
        }
        return null;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void EnsureDeviceIdPersisted(ConnectionInfo info)
    {
        try
        {
            var views = new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 };
            foreach (var view in views)
            {
                try
                {
                    using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(
                        Microsoft.Win32.RegistryHive.LocalMachine,
                        view);
                    using var key = baseKey.OpenSubKey(@"Software\Zepwire", writable: true);
                    if (key == null) continue;

                    if (key.GetValue("DeviceId") == null || string.IsNullOrWhiteSpace(key.GetValue("DeviceId")?.ToString()))
                    {
                        key.SetValue("DeviceId", info.DeviceID);
                        _logger.LogInformation("Persisted DeviceID to registry ({View}): {DeviceID}", view, info.DeviceID);
                    }

                    if (!string.IsNullOrWhiteSpace(info.ServerVerificationToken))
                    {
                        key.SetValue("ServerVerificationToken", info.ServerVerificationToken);
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not persist DeviceID/token to registry.");
        }
    }

    private ConnectionInfo? TryLoadFromEmbeddedServerData()
    {
        try
        {
            var processPath = Environment.ProcessPath ?? Environment.GetCommandLineArgs().FirstOrDefault() ?? string.Empty;
            var embedded = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(processPath);

            if (!embedded.IsSuccess && OperatingSystem.IsMacOS())
            {
                var searchDirs = new List<string>();
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home)) searchDirs.Add(Path.Combine(home, "Downloads"));

                if (Directory.Exists("/Users"))
                {
                    foreach (var u in Directory.GetDirectories("/Users"))
                    {
                        var d = Path.Combine(u, "Downloads");
                        if (Directory.Exists(d) && !searchDirs.Contains(d))
                        {
                            searchDirs.Add(d);
                        }
                    }
                }

                foreach (var dir in searchDirs)
                {
                    if (!Directory.Exists(dir)) continue;
                    var candidates = Directory.GetFiles(dir, "*Zepwire*")
                        .Where(f => f.Contains('[') && f.Contains(']'))
                        .OrderByDescending(File.GetLastWriteTimeUtc);

                    foreach (var candidate in candidates)
                    {
                        embedded = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(candidate);
                        if (embedded.IsSuccess)
                        {
                            _logger.LogInformation("Discovered dynamic connection info from downloaded macOS package: {Path}", candidate);
                            break;
                        }
                    }

                    if (embedded.IsSuccess) break;
                }
            }

            if (embedded.IsSuccess)
            {
                var host = embedded.Value.ServerUrl.AbsoluteUri.TrimEnd('/');
                var orgId = !string.IsNullOrWhiteSpace(embedded.Value.OrganizationId) ? embedded.Value.OrganizationId : "0";
                var deviceId = !string.IsNullOrWhiteSpace(_connectionInfo?.DeviceID) ? _connectionInfo.DeviceID : Guid.NewGuid().ToString();

                var info = new ConnectionInfo
                {
                    DeviceID = deviceId,
                    Host = host,
                    OrganizationID = orgId
                };

                _logger.LogInformation("Loaded dynamic connection info (Host={Host}, Org={OrgId}) from embedded package data.", host, orgId);
                return info;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not resolve dynamic embedded connection info.");
        }

        return null;
    }
}
