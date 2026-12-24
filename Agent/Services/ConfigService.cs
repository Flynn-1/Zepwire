using Zepwire.Shared;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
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

                for (var i = 1; i + 1 < args.Length; i += 2)
                {
                    var key = args[i];
                    if (key != null)
                    {
                        key = key.Trim().Replace("-", "").ToLower();
                        var value = args[i + 1];
                        if (value != null)
                        {
                            _commandLineArgs[key] = value.Trim();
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
#if DEBUG
            // For debugging purposes (i.e. launch of a bunch of instances).
            // F-01: command-line enrolment overrides are DEBUG-only; in Release
            // the agent must use its protected identity store so anyone able to
            // launch the binary cannot enrol as an arbitrary org/host/device.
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
#endif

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
                    // TIER 1 (PRIMARY): OS-Level Persistent Keystore (%ProgramData%\Zepwire\identity.dat on Windows, /etc/zepwire/identity.json on Linux, /Library/Application Support/Zepwire/identity.json on macOS)
                    _connectionInfo = TryLoadFromPersistentKeystore();

                    // TIER 2: Try Windows Registry (legacy / MSI installer metadata)
                    if (_connectionInfo == null && OperatingSystem.IsWindows())
                    {
                        _connectionInfo = TryLoadFromRegistry();
                    }

                    // TIER 3: Try ConnectionInfo.json (legacy / local fallback)
                    if (_connectionInfo == null)
                    {
                        _connectionInfo = TryLoadFromLocalJson();
                    }

                    // TIER 4: Try EmbeddedServerData (from current executable path only)
                    if (_connectionInfo == null || string.IsNullOrWhiteSpace(_connectionInfo.Host) || _connectionInfo.Host.Contains("localhost:5000"))
                    {
                        var dynamicInfo = TryLoadFromEmbeddedServerData();
                        if (dynamicInfo != null)
                        {
                            _connectionInfo = dynamicInfo;
                        }
                    }

                    // Promote to primary OS-level keystore and scrub plaintext secrets from legacy locations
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

            // 1. Save full identity (including secrets) to OS-Level Persistent Keystore
            bool persistedKeystore = SaveToPersistentKeystore(connectionInfo);

            // 2. On Windows, persist non-secret DeviceID to Registry and scrub ServerVerificationToken once stored in identity.dat
            if (OperatingSystem.IsWindows())
            {
                EnsureDeviceIdPersisted(connectionInfo, scrubSecretToken: persistedKeystore);
            }

            // 3. Save sanitized non-secret metadata to local ConnectionInfo.json (for unprivileged Tray/Branding discovery)
            try
            {
                var connectionInfoPath = OperatingSystem.IsMacOS()
                    ? "/Library/Application Support/Zepwire/Agent/ConnectionInfo.json"
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ConnectionInfo.json");
                var connectionInfoDir = Path.GetDirectoryName(connectionInfoPath);
                if (!string.IsNullOrEmpty(connectionInfoDir))
                {
                    Directory.CreateDirectory(connectionInfoDir);
                }
                var sanitizedInfo = new ConnectionInfo
                {
                    DeviceID = connectionInfo.DeviceID,
                    Host = connectionInfo.Host,
                    OrganizationID = connectionInfo.OrganizationID,
                    EnableP2PCache = connectionInfo.EnableP2PCache,
                    ServerVerificationToken = persistedKeystore ? null : connectionInfo.ServerVerificationToken,
                    EnrollmentToken = null,
                    P2PHmacKey = null
                };
                var json = JsonSerializer.Serialize(sanitizedInfo, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(connectionInfoPath, json);

                if (!OperatingSystem.IsWindows())
                {
                    if (persistedKeystore)
                    {
                        File.SetUnixFileMode(
                            connectionInfoPath,
                            UnixFileMode.UserRead | UnixFileMode.UserWrite |
                            UnixFileMode.GroupRead | UnixFileMode.OtherRead);
                    }
                    else
                    {
                        EnsurePosixPermissions(connectionInfoPath, isDirectory: false);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not write local ConnectionInfo.json metadata.");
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
                var json = File.ReadAllText(path);
                var info = JsonSerializer.Deserialize<ConnectionInfo>(json);
                if (info != null && !string.IsNullOrWhiteSpace(info.Host) && !string.IsNullOrWhiteSpace(info.OrganizationID))
                {
                    EnsurePosixPermissions(path, isDirectory: false);
                    if (OperatingSystem.IsLinux())
                    {
                        EnsurePosixPermissions(GetPersistentKeystoreDirectory(), isDirectory: true);
                    }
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

    private bool SaveToPersistentKeystore(ConnectionInfo info)
    {
        try
        {
            var dir = GetPersistentKeystoreDirectory();
            Directory.CreateDirectory(dir);

            var path = GetPersistentKeystorePath();
            var json = JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true });

            if (OperatingSystem.IsWindows())
            {
                ApplyStrictWindowsDirectoryAcl(dir);
                var logsDir = Path.Combine(dir, "Logs");
                Directory.CreateDirectory(logsDir);
                ApplyStrictWindowsDirectoryAcl(logsDir);

                var rawBytes = System.Text.Encoding.UTF8.GetBytes(json);
                var encryptedBytes = System.Security.Cryptography.ProtectedData.Protect(
                    rawBytes,
                    null,
                    System.Security.Cryptography.DataProtectionScope.LocalMachine);

                File.WriteAllBytes(path, encryptedBytes);
                ApplyStrictWindowsFileAcl(path);
                return true;
            }
            else
            {
                if (OperatingSystem.IsLinux())
                {
                    EnsurePosixPermissions(dir, isDirectory: true);
                }

                File.WriteAllText(path, json);
                EnsurePosixPermissions(path, isDirectory: false);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist identity to OS Keystore.");
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    internal static void ApplyStrictWindowsDirectoryAcl(string directoryPath)
    {
        try
        {
            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            var dirInfo = new DirectoryInfo(directoryPath);
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

            security.AddAccessRule(new FileSystemAccessRule(
                systemSid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            security.AddAccessRule(new FileSystemAccessRule(
                adminsSid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            dirInfo.SetAccessControl(security);
        }
        catch
        {
            // Non-elevated test context may lack SeSecurityPrivilege / ownership
        }
    }

    [SupportedOSPlatform("windows")]
    internal static void ApplyStrictWindowsFileAcl(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return;

            var fileInfo = new FileInfo(filePath);
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

            security.AddAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(adminsSid, FileSystemRights.FullControl, AccessControlType.Allow));

            fileInfo.SetAccessControl(security);
        }
        catch
        {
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

    private static void EnsurePosixPermissions(string path, bool isDirectory)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                var mode = isDirectory ? "700" : "600";
                try
                {
                    if (isDirectory)
                    {
                        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    }
                    else
                    {
                        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    }
                }
                catch
                {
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
        }
        catch { }
    }

    [SupportedOSPlatform("windows")]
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

    [SupportedOSPlatform("windows")]
    private void EnsureDeviceIdPersisted(ConnectionInfo info, bool scrubSecretToken)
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

                    if (!string.IsNullOrWhiteSpace(info.DeviceID) &&
                        (key.GetValue("DeviceId") == null || string.IsNullOrWhiteSpace(key.GetValue("DeviceId")?.ToString())))
                    {
                        key.SetValue("DeviceId", info.DeviceID);
                        _logger.LogInformation("Persisted DeviceID to registry ({View}): {DeviceID}", view, info.DeviceID);
                    }

                    if (scrubSecretToken)
                    {
                        key.DeleteValue("ServerVerificationToken", throwOnMissingValue: false);
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not update DeviceID/scrub token in registry.");
        }
    }

    private ConnectionInfo? TryLoadFromEmbeddedServerData()
    {
        try
        {
            // SECURITY: Only inspect the current executable's own path/embedded trailer.
            // Never scan /Users/*/Downloads or world-writable directories.
            var processPath = Environment.ProcessPath ?? Environment.GetCommandLineArgs().FirstOrDefault() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            {
                return null;
            }

            var embedded = EmbeddedServerDataProvider.Instance.TryGetEmbeddedData(processPath);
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
