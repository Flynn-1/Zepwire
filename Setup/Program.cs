#nullable disable
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using Microsoft.Win32;

namespace Zepwire.Setup;

class Program
{
    public static string CurrentVersion => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "7.8.0";

    [STAThread]
    static void Main(string[] args)
    {
        bool silent = args.Contains("--silent") || args.Contains("-s");
        if (args.Contains("--uninstall"))
        {
            UninstallAgent();
            return;
        }
        var config = GetDefaultServerConfig();
        string host = config.Host;
        string orgId = config.OrgId;

        for (int i = 0; i < args.Length; i++)
        {
            if ((args[i].Equals("--host", StringComparison.OrdinalIgnoreCase) || args[i].Equals("-h", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
            {
                host = args[i + 1];
            }
            else if ((args[i].Equals("--org", StringComparison.OrdinalIgnoreCase) || args[i].Equals("-o", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
            {
                orgId = args[i + 1];
            }
        }

        if (!IsAdministrator())
        {
            if (silent)
            {
                Console.WriteLine("Error: Setup must be run as Administrator.");
            }
            else
            {
                MessageBox.Show("Error: Setup must be run as Administrator. Please right-click and select 'Run as Administrator'.", 
                    "Administrator Privileges Required", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return;
        }

        if (string.IsNullOrEmpty(orgId) && !string.IsNullOrEmpty(host))
        {
            try
            {
                var (fetchedOrg, _) = FetchOrgIdFromServer(host).GetAwaiter().GetResult();
                if (!string.IsNullOrEmpty(fetchedOrg))
                {
                    orgId = fetchedOrg;
                }
            }
            catch { }
        }

        if (silent)
        {
            Console.WriteLine("=================================================");
            Console.WriteLine($"  Zepwire Remote Agent Installer v{CurrentVersion}");
            Console.WriteLine("=================================================");
            try
            {
                ExecuteInstallationAction(status => Console.WriteLine(status), host, orgId);
                Console.WriteLine("\nInstallation finished successfully!");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Installation failed with error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }
        else
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm(host, orgId));
        }
    }

    private static bool IsAdministrator()
    {
        var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static (string Host, string OrgId) GetConfigNextToInstaller()
    {
        try
        {
            var exeDirectory = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule?.FileName ?? "");
            if (!string.IsNullOrEmpty(exeDirectory))
            {
                var jsonPath = Path.Combine(exeDirectory, "ConnectionInfo.json");
                if (File.Exists(jsonPath))
                {
                    var content = File.ReadAllText(jsonPath);
                    using var doc = System.Text.Json.JsonDocument.Parse(content);
                    string host = "";
                    string orgId = "";

                    if (doc.RootElement.TryGetProperty("Host", out var h))
                    {
                        host = h.GetString() ?? "";
                    }
                    if (doc.RootElement.TryGetProperty("OrganizationID", out var o))
                    {
                        orgId = o.GetString() ?? "";
                    }

                    if (!string.IsNullOrEmpty(host))
                    {
                        return (host, orgId);
                    }
                }

                var confPath = Path.Combine(exeDirectory, "server.conf");
                if (File.Exists(confPath))
                {
                    var lines = File.ReadAllLines(confPath);
                    string host = "";
                    string orgId = "0";
                    foreach (var line in lines)
                    {
                        var parts = line.Split('=', 2);
                        if (parts.Length == 2)
                        {
                            var key = parts[0].Trim();
                            var val = parts[1].Trim();
                            if (key.Equals("Host", StringComparison.OrdinalIgnoreCase) || key.Equals("ServerUrl", StringComparison.OrdinalIgnoreCase))
                                host = val;
                            else if (key.Equals("OrganizationID", StringComparison.OrdinalIgnoreCase) || key.Equals("OrgId", StringComparison.OrdinalIgnoreCase))
                                orgId = val;
                        }
                    }
                    if (!string.IsNullOrEmpty(host))
                    {
                        return (host, orgId);
                    }
                }
            }
        }
        catch { }
        return ("", "");
    }

    internal static (string Host, string OrgId) ReadConfigFromExeTrailer()
    {
        try
        {
            var exePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                return ("", "");

            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var searchLength = (int)Math.Min(4096, fs.Length);
            fs.Seek(-searchLength, SeekOrigin.End);
            var buffer = new byte[searchLength];
            var bytesRead = fs.Read(buffer, 0, searchLength);
            var text = System.Text.Encoding.UTF8.GetString(buffer, 0, bytesRead);

            var markerStart = text.LastIndexOf("[ZEPWIRE_CONFIG:", StringComparison.OrdinalIgnoreCase);
            if (markerStart >= 0)
            {
                var markerEnd = text.IndexOf(']', markerStart);
                if (markerEnd > markerStart)
                {
                    var payload = text.Substring(markerStart + 16, markerEnd - (markerStart + 16));
                    string host = "";
                    string orgId = "";
                    var pairs = payload.Split(';');
                    foreach (var pair in pairs)
                    {
                        var kv = pair.Split('=', 2);
                        if (kv.Length == 2)
                        {
                            var k = kv[0].Trim();
                            var v = kv[1].Trim();
                            if (k.Equals("HOST", StringComparison.OrdinalIgnoreCase)) host = v;
                            else if (k.Equals("ORG", StringComparison.OrdinalIgnoreCase)) orgId = v;
                        }
                    }
                    if (!string.IsNullOrEmpty(host))
                    {
                        return (host, orgId);
                    }
                }
            }
        }
        catch { }
        return ("", "");
    }

    internal static (string Host, string OrgId) GetDownloadSourceConfig()
    {
        try
        {
            var exePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                return ("", "");

            if (OperatingSystem.IsWindows())
            {
                var zoneStreamPath = $"{exePath}:Zone.Identifier";
                if (File.Exists(zoneStreamPath))
                {
                    var lines = File.ReadAllLines(zoneStreamPath);
                    string host = "";
                    string orgId = "";
                    foreach (var line in lines)
                    {
                        if (line.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase) ||
                            line.StartsWith("ReferrerUrl=", StringComparison.OrdinalIgnoreCase))
                        {
                            var val = line.Split('=', 2)[1].Trim();
                            if (val.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                val.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            {
                                if (Uri.TryCreate(val, UriKind.Absolute, out var uri))
                                {
                                    if (string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(uri.Host))
                                    {
                                        host = $"{uri.Scheme}://{uri.Host}{(uri.IsDefaultPort ? "" : ":" + uri.Port)}";
                                    }

                                    var segments = uri.AbsolutePath.Trim('/').Split('/');
                                    for (int i = 0; i < segments.Length; i++)
                                    {
                                        if (segments[i].Equals("WindowsExeInstaller", StringComparison.OrdinalIgnoreCase) && i + 1 < segments.Length)
                                        {
                                            var candidate = segments[i + 1].Trim();
                                            if (!string.IsNullOrEmpty(candidate) && !candidate.Contains(".exe", StringComparison.OrdinalIgnoreCase))
                                            {
                                                orgId = candidate;
                                                break;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(host))
                    {
                        return (host, orgId);
                    }
                }
            }
        }
        catch { }
        return ("", "");
    }

    internal static (string Host, string OrgId) GetDefaultServerConfig()
    {
        // 1. Check binary config trailer embedded during download
        var trailer = ReadConfigFromExeTrailer();
        string host = trailer.Host;
        string orgId = trailer.OrgId;

        // 2. Check browser download Zone.Identifier NTFS stream
        if (string.IsNullOrEmpty(host))
        {
            var dl = GetDownloadSourceConfig();
            if (!string.IsNullOrEmpty(dl.Host)) host = dl.Host;
            if (!string.IsNullOrEmpty(dl.OrgId) && string.IsNullOrEmpty(orgId)) orgId = dl.OrgId;
        }

        // 3. Check ConnectionInfo.json or server.conf next to installer
        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(orgId))
        {
            var nextTo = GetConfigNextToInstaller();
            if (string.IsNullOrEmpty(host)) host = nextTo.Host;
            if (string.IsNullOrEmpty(orgId)) orgId = nextTo.OrgId;
        }

        // 4. Default fallback
        if (string.IsNullOrEmpty(host))
        {
            host = GetDefaultServerUrl();
        }

        return (host, orgId);
    }

    internal static string GetDownloadSourceUrl()
    {
        var trailer = ReadConfigFromExeTrailer();
        if (!string.IsNullOrEmpty(trailer.Host)) return trailer.Host;
        return GetDownloadSourceConfig().Host;
    }

    internal static string GetDefaultServerUrl()
    {
        var trailer = ReadConfigFromExeTrailer();
        if (!string.IsNullOrEmpty(trailer.Host))
        {
            return trailer.Host;
        }

        var sourceUrl = GetDownloadSourceUrl();
        if (!string.IsNullOrEmpty(sourceUrl))
        {
            return sourceUrl;
        }

        var nextToConfig = GetConfigNextToInstaller();
        if (!string.IsNullOrEmpty(nextToConfig.Host))
        {
            return nextToConfig.Host;
        }

        try
        {
            var exePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exePath))
            {
                var fileName = Path.GetFileNameWithoutExtension(exePath);
                var parts = fileName.Split('_');
                foreach (var part in parts)
                {
                    if (part.Contains(".") && (part.Split('.').Length == 4 || part.Contains("localhost") || part.Contains("com") || part.Contains("net") || part.Contains("org")))
                    {
                        var cleaned = part.Replace("-", ".");
                        if (cleaned.Contains("http"))
                            return cleaned;
                        return $"http://{cleaned}:5000";
                    }
                }
            }
        }
        catch { }
        return "http://localhost:5000";
    }

    /// <summary>
    /// Contacts the Zepwire server and retrieves the default organization ID automatically.
    /// In single-tenant mode there is exactly one organization on the server, so the user
    /// never needs to know or copy-paste an org ID manually.
    /// Returns (OrgId, OrgName) on success, or (Empty, Empty) on failure.
    /// </summary>
    internal static async Task<(string OrgId, string OrgName)> FetchOrgIdFromServer(string serverUrl)
    {
        try
        {
            // GET /api/branding (no org ID) returns the default org's branding including its OrganizationId
            var url = $"{serverUrl.TrimEnd('/')}/api/branding";
            using var http = new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(10);

            var json = await http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);

            // BrandingInfo entity serializes as camelCase: organizationId, product
            string orgId = string.Empty;
            string orgName = "Zepwire";

            // Try camelCase first (ASP.NET Core default), then PascalCase
            if (doc.RootElement.TryGetProperty("organizationId", out var orgIdProp) ||
                doc.RootElement.TryGetProperty("OrganizationId", out orgIdProp))
            {
                orgId = orgIdProp.GetString() ?? string.Empty;
            }

            if (doc.RootElement.TryGetProperty("product", out var nameProp) ||
                doc.RootElement.TryGetProperty("Product", out nameProp))
            {
                orgName = nameProp.GetString() ?? orgName;
            }

            if (!string.IsNullOrWhiteSpace(orgId))
            {
                return (orgId, orgName);
            }
        }
        catch { }

        return (string.Empty, string.Empty);
    }

    public static void ExecuteInstallationAction(Action<string> log, string host = "http://localhost:5000", string organizationID = "")
    {
        host = host.TrimEnd('/');
        var progFiles = Environment.GetEnvironmentVariable("ProgramW6432");
        if (string.IsNullOrWhiteSpace(progFiles))
        {
            progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        }
        var installPath = Path.Combine(progFiles, "Zepwire");
        var targetAgent = Path.Combine(installPath, "Agent");
        var agentExePath = Path.Combine(targetAgent, "Zepwire_Agent.exe");

        log("Stopping background services...");
        RunCommand("cmd.exe", "/c sc stop Zepwire_Service");
        System.Threading.Thread.Sleep(1500);

        log("Terminating running agent processes...");
        try
        {
            int currentPid = Environment.ProcessId;
            foreach (var proc in Process.GetProcessesByName("Zepwire_Agent"))
            {
                if (proc.Id != currentPid)
                {
                    try { proc.Kill(true); } catch { }
                }
            }
            foreach (var proc in Process.GetProcessesByName("Zepwire_Desktop"))
            {
                if (proc.Id != currentPid)
                {
                    try { proc.Kill(true); } catch { }
                }
            }
        }
        catch { }
        log("Checking .NET Desktop Runtime prerequisites...");
        EnsureDotNetDesktopRuntime(log);

        log("Creating installation directory...");
        Directory.CreateDirectory(installPath);
        Directory.CreateDirectory(targetAgent);

        log("Extracting Zepwire Agent payload...");
        ExtractResource("Zepwire.Setup.AgentPayload.zip", targetAgent);

        log("Writing Zepwire registry configuration...");
        RegisterAgentRegistry(targetAgent, host, organizationID);

        log("Configuring connection profile...");
        var connInfoPath = Path.Combine(targetAgent, "ConnectionInfo.json");
        string deviceId = "";
        string serverVerificationToken = "";

        // 1. Check if DeviceID already exists in Windows Registry
        try
        {
            var views = new[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (var view in views)
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.OpenSubKey(@"Software\Zepwire");
                if (key != null)
                {
                    if (string.IsNullOrWhiteSpace(deviceId))
                        deviceId = key.GetValue("DeviceId")?.ToString() ?? "";
                    if (string.IsNullOrWhiteSpace(serverVerificationToken))
                        serverVerificationToken = key.GetValue("ServerVerificationToken")?.ToString() ?? "";
                    if (string.IsNullOrWhiteSpace(organizationID))
                        organizationID = key.GetValue("OrgId")?.ToString() ?? "";
                }
                if (!string.IsNullOrWhiteSpace(deviceId) && !string.IsNullOrWhiteSpace(organizationID))
                    break;
            }
        }
        catch { }

        // 2. Check if DeviceID exists in %ProgramData%\Zepwire\identity.dat
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            try
            {
                var pdPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Zepwire", "identity.dat");
                if (File.Exists(pdPath))
                {
                    var bytes = File.ReadAllBytes(pdPath);
                    var decrypted = System.Security.Cryptography.ProtectedData.Unprotect(bytes, null, System.Security.Cryptography.DataProtectionScope.LocalMachine);
                    using var doc = JsonDocument.Parse(decrypted);
                    if (doc.RootElement.TryGetProperty("DeviceID", out var dProp))
                    {
                        deviceId = dProp.GetString() ?? "";
                    }
                    if (doc.RootElement.TryGetProperty("ServerVerificationToken", out var tProp))
                    {
                        serverVerificationToken = tProp.GetString() ?? "";
                    }
                }
            }
            catch { }
        }

        // 3. Check existing ConnectionInfo.json
        if (string.IsNullOrWhiteSpace(deviceId) && File.Exists(connInfoPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(connInfoPath));
                if (doc.RootElement.TryGetProperty("DeviceID", out var dProp))
                {
                    deviceId = dProp.GetString() ?? "";
                }
                if (doc.RootElement.TryGetProperty("ServerVerificationToken", out var tProp))
                {
                    serverVerificationToken = tProp.GetString() ?? "";
                }
            }
            catch { }
        }

        // 4. If completely new installation, generate fresh DeviceID
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            deviceId = Guid.NewGuid().ToString();
        }

        var connObj = new
        {
            DeviceID = deviceId,
            Host = host,
            OrganizationID = organizationID
        };
        var connJson = JsonSerializer.Serialize(connObj, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(connInfoPath, connJson);

        // Protect any legacy or migrated ServerVerificationToken strictly inside DPAPI-encrypted identity.dat
        if (!string.IsNullOrWhiteSpace(serverVerificationToken))
        {
            try
            {
                var identityDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Zepwire");
                Directory.CreateDirectory(identityDir);
                var pdPath = Path.Combine(identityDir, "identity.dat");
                var identityObj = new
                {
                    DeviceID = deviceId,
                    Host = host,
                    OrganizationID = organizationID,
                    ServerVerificationToken = serverVerificationToken
                };
                var plainBytes = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(identityObj));
                var encryptedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.LocalMachine);
                File.WriteAllBytes(pdPath, encryptedBytes);
            }
            catch { }
        }

        // Persist non-secret DeviceId in Registry and scrub any legacy plaintext ServerVerificationToken
        try
        {
            var views = new[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (var view in views)
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.CreateSubKey(@"Software\Zepwire", true);
                if (key != null)
                {
                    key.SetValue("DeviceId", deviceId, RegistryValueKind.String);
                    try { key.DeleteValue("ServerVerificationToken", false); } catch { }
                }
            }
        }
        catch { }

        log("Registering Zepwire Agent Service...");
        RunCommand("cmd.exe", "/c sc delete Zepwire_Service");
        CreateService("Zepwire_Service",
            agentExePath,
            "Zepwire Service",
            "Zepwire Management and Background Command Agent");

        log("Configuring service failover policies...");
        RunCommand("cmd.exe", "/c sc failure Zepwire_Service reset= 60 actions= restart/5000/restart/5000/restart/5000");

        log("Registering Desktop Tray autostart...");
        RegisterStartupKey(agentExePath);

        log("Starting Zepwire Service...");
        RunCommand("cmd.exe", "/c sc start Zepwire_Service");
        System.Threading.Thread.Sleep(2000);

        log("Registering Windows uninstall entry...");
        RegisterUninstallKey(installPath, agentExePath);

        log("Launching Zepwire Desktop Tray...");
        LaunchDesktopTrayApp(agentExePath);
    }

    private static void RegisterAgentRegistry(string installPath, string hostUrl, string orgId)
    {
        try
        {
            var views = new[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (var view in views)
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.CreateSubKey(@"Software\Zepwire", true);
                if (key != null)
                {
                    key.SetValue("InstallPath", installPath, RegistryValueKind.String);
                    key.SetValue("HostUrl", hostUrl, RegistryValueKind.String);
                    key.SetValue("OrgId", orgId, RegistryValueKind.String);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to write Agent registry settings: {ex.Message}");
        }
    }

    private static void RegisterStartupKey(string agentExePath)
    {
        try
        {
            var views = new[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (var view in views)
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (key != null)
                {
                    key.SetValue("ZepwireTray", $"\"{agentExePath}\" --mode Tray", RegistryValueKind.String);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to write startup registry keys: {ex.Message}");
        }
    }

    private static void LaunchDesktopTrayApp(string agentExePath)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = agentExePath,
                Arguments = "--mode Tray",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to launch desktop tray app: {ex.Message}");
        }
    }

    private static void EnsureDotNetDesktopRuntime(Action<string> log)
    {
        try
        {
            if (IsDotNetDesktopRuntimeInstalled())
            {
                log(".NET 8 Desktop Runtime is already installed. Skipping prerequisite.");
                return;
            }

            log("Downloading .NET 8 Desktop Runtime prerequisite...");
            var workDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Zepwire", "work");
            Directory.CreateDirectory(workDir);
            var tempInstaller = Path.Combine(workDir, "windowsdesktop-runtime-8.0.14-win-x64.exe");

            using (var client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromMinutes(5);
                var downloadUrl = "https://builds.dotnet.microsoft.com/dotnet/Runtime/8.0.14/windowsdesktop-runtime-8.0.14-win-x64.exe";
                var response = client.GetAsync(downloadUrl).GetAwaiter().GetResult();
                response.EnsureSuccessStatusCode();
                using var fs = new FileStream(tempInstaller, FileMode.Create, FileAccess.Write, FileShare.None);
                response.Content.CopyToAsync(fs).GetAwaiter().GetResult();
            }

            if (VerifyWindowsAuthenticode(tempInstaller) != 0)
            {
                try { File.Delete(tempInstaller); } catch { }
                throw new InvalidOperationException("Downloaded .NET 8 Desktop Runtime failed Windows Authenticode signature verification.");
            }

            log("Installing .NET 8 Desktop Runtime silently...");
            var psi = new ProcessStartInfo
            {
                FileName = tempInstaller,
                Arguments = "/install /quiet /norestart",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            var proc = Process.Start(psi);
            proc?.WaitForExit(180000);

            try { File.Delete(tempInstaller); } catch { }

            log(".NET 8 Desktop Runtime prerequisite completed.");
        }
        catch (Exception ex)
        {
            log($"Warning: Could not auto-install .NET Desktop Runtime: {ex.Message}");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public nint hFile;
        public nint pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public nint pPolicyCallbackData;
        public nint pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public nint pFile;
        public uint dwStateAction;
        public nint hWVTStateData;
        public nint pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public nint pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(nint hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

    private static int VerifyWindowsAuthenticode(string filePath)
    {
        var actionGenericVerifyV2 = new Guid("{00AAC56B-CD44-11d0-8CC2-00C04FC295EE}");
        var fileInfo = new WINTRUST_FILE_INFO
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
            pcwszFilePath = Path.GetFullPath(filePath),
            hFile = nint.Zero,
            pgKnownSubject = nint.Zero
        };
        var fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
        try
        {
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);
            var wvtData = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                dwUIChoice = 2,
                fdwRevocationChecks = 0,
                dwUnionChoice = 1,
                pFile = fileInfoPtr,
                dwStateAction = 1,
                dwProvFlags = 0x00000080
            };
            int result = WinVerifyTrust(nint.Zero, actionGenericVerifyV2, ref wvtData);
            wvtData.dwStateAction = 2;
            WinVerifyTrust(nint.Zero, actionGenericVerifyV2, ref wvtData);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(fileInfoPtr);
        }
    }

    private static bool IsDotNetDesktopRuntimeInstalled()
    {
        try
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var runtimeDir = Path.Combine(programFiles, "dotnet", "shared", "Microsoft.WindowsDesktop.App");
            if (Directory.Exists(runtimeDir))
            {
                var dirs = Directory.GetDirectories(runtimeDir, "8.*");
                if (dirs.Length > 0) return true;
            }

            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var runtimeDirX86 = Path.Combine(programFilesX86, "dotnet", "shared", "Microsoft.WindowsDesktop.App");
            if (Directory.Exists(runtimeDirX86))
            {
                var dirs = Directory.GetDirectories(runtimeDirX86, "8.*");
                if (dirs.Length > 0) return true;
            }

            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var subKey = baseKey.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App");
            if (subKey != null)
            {
                foreach (var val in subKey.GetValueNames())
                {
                    if (val.StartsWith("8.")) return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static void ExtractResource(string resourceName, string targetDir)
    {
        var assembly = typeof(Program).Assembly;
        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            throw new Exception($"Embedded resource {resourceName} not found in installer executable.");
        }
        using var archive = new ZipArchive(stream);
        archive.ExtractToDirectory(targetDir, true);
    }

    private static void RunCommand(string file, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = file,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            p?.WaitForExit();
        }
        catch { }
    }

    private static void CreateService(string name, string exePath, string displayName, string description)
    {
        try
        {
            var binPath = $"\\\"{exePath}\\\"";
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"create {name} binPath= \"{binPath}\" start= auto DisplayName= \"{displayName}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            p?.WaitForExit();

            RunCommand("sc.exe", $"description {name} \"{description}\"");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to create service {name}: {ex.Message}");
        }
    }

    private static void RegisterUninstallKey(string installPath, string agentExePath)
    {
        try
        {
            // 1. Proactively clean up any redundant 32-bit (WOW6432Node) entry on 64-bit systems
            // to prevent duplicate entries in Windows Programs and Features.
            if (Environment.Is64BitOperatingSystem)
            {
                try
                {
                    using var baseKey32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
                    using var uninstallKey32 = baseKey32.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", true);
                    uninstallKey32?.DeleteSubKeyTree("ZepwireAgent", false);
                }
                catch { }
            }

            // 2. Register exclusively in the native system architecture view (64-bit on x64)
            var nativeView = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, nativeView);
            using var key = baseKey.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ZepwireAgent", true);
            if (key != null)
            {
                key.SetValue("DisplayName", "Zepwire Remote Management Agent", RegistryValueKind.String);
                key.SetValue("UninstallString", $"\"{agentExePath}\" --uninstall", RegistryValueKind.String);
                key.SetValue("QuietUninstallString", $"\"{agentExePath}\" --uninstall", RegistryValueKind.String);
                key.SetValue("InstallLocation", installPath, RegistryValueKind.String);
                key.SetValue("Publisher", "Zepwire Networks", RegistryValueKind.String);
                key.SetValue("DisplayVersion", CurrentVersion, RegistryValueKind.String);
                key.SetValue("DisplayIcon", $"\"{agentExePath}\",0", RegistryValueKind.String);
                key.SetValue("HelpLink", "https://zepwire.com", RegistryValueKind.String);
                key.SetValue("URLInfoAbout", "https://zepwire.com", RegistryValueKind.String);
                key.SetValue("URLUpdateInfo", "https://zepwire.com", RegistryValueKind.String);
                key.SetValue("Contact", "Zepwire Networks Support", RegistryValueKind.String);
                key.SetValue("Comments", "Zepwire Remote Management Agent", RegistryValueKind.String);
                key.SetValue("Readme", "https://zepwire.com", RegistryValueKind.String);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);

                if (Version.TryParse(CurrentVersion, out var parsedVer))
                {
                    key.SetValue("VersionMajor", parsedVer.Major, RegistryValueKind.DWord);
                    key.SetValue("VersionMinor", parsedVer.Minor, RegistryValueKind.DWord);
                }

                // Calculate and record EstimatedSize in KB so the "Size" column displays properly in Programs and Features
                try
                {
                    long totalBytes = 0;
                    if (Directory.Exists(installPath))
                    {
                        var dirInfo = new DirectoryInfo(installPath);
                        foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.AllDirectories))
                        {
                            totalBytes += file.Length;
                        }
                    }
                    if (totalBytes > 0)
                    {
                        key.SetValue("EstimatedSize", (int)(totalBytes / 1024), RegistryValueKind.DWord);
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to write uninstall registry keys: {ex.Message}");
        }
    }

    private static void UninstallAgent()
    {
        try
        {
            Console.WriteLine("Uninstalling Zepwire Remote Management Agent...");

            // 1. Kill running processes
            RunCommand("cmd.exe", "/c taskkill /f /im Zepwire_Desktop.exe /t");
            RunCommand("cmd.exe", "/c taskkill /f /im Zepwire_Agent.exe /t");

            // 2. Stop and delete Windows service
            RunCommand("cmd.exe", "/c sc stop Zepwire_Service");
            RunCommand("cmd.exe", "/c sc delete Zepwire_Service");

            // 3. Remove uninstall registry keys from both 64-bit and 32-bit views
            var views = new[] { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (var view in views)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var uninstallKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", true);
                    uninstallKey?.DeleteSubKeyTree("ZepwireAgent", false);
                    uninstallKey?.DeleteSubKeyTree("Zepwire", false);
                }
                catch { }
            }

            // 4. Remove Run key
            try
            {
                using var runKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                    .OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                runKey?.DeleteValue("ZepwireTray", false);
            }
            catch { }

            // 5. Clean up files
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var zepwireDir = Path.Combine(programFiles, "Zepwire");
            if (Directory.Exists(zepwireDir))
            {
                RunCommand("cmd.exe", $"/c timeout /t 2 /nobreak >nul & rd /s /q \"{zepwireDir}\"");
            }

            Console.WriteLine("Uninstallation completed successfully.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error during uninstallation: {ex.Message}");
        }
    }
}

public class InstallerForm : Form
{
    private string _host;
    private string _orgId;
    private string _orgName = "";
    private RichTextBox txtEula;
    private CheckBox chkAccept;
    private Button btnInstall;
    private Button btnCancel;
    private ProgressBar progressBar;
    private Label lblStatus;
    private Label lblConnection;

    public InstallerForm(string host = "http://localhost:5000", string orgId = "")
    {
        _host = string.IsNullOrWhiteSpace(host) ? "http://localhost:5000" : host.TrimEnd('/');
        _orgId = orgId ?? "";

        this.Text = "Zepwire Remote Management Agent Setup";
        this.Size = new Size(510, 420);
        this.FormBorderStyle = FormBorderStyle.FixedDialog;
        this.MaximizeBox = false;
        this.MinimizeBox = false;
        this.StartPosition = FormStartPosition.CenterScreen;
        this.BackColor = Color.FromArgb(240, 240, 240); // Standard Windows Control Background

        // Load application icon if available
        try
        {
            var asm = typeof(Program).Assembly;
            using var iconStream = asm.GetManifestResourceStream("zepwireIcon.ico");
            if (iconStream != null)
            {
                this.Icon = new Icon(iconStream);
            }
            else
            {
                var iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "zepwireIcon.ico");
                if (File.Exists(iconPath))
                {
                    this.Icon = new Icon(iconPath);
                }
            }
        }
        catch { }

        // Top Header Panel (Classic MSI Style: White background, subtle bottom border line)
        var pnlHeader = new Panel
        {
            Size = new Size(510, 62),
            Location = new Point(0, 0),
            BackColor = Color.White
        };
        pnlHeader.Paint += (s, e) =>
        {
            using var pen = new Pen(Color.FromArgb(217, 217, 217));
            e.Graphics.DrawLine(pen, 0, 61, 510, 61);
        };

        var lblHeaderTitle = new Label
        {
            Text = "End-User License Agreement",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(15, 23, 42),
            Location = new Point(16, 12),
            AutoSize = true
        };
        pnlHeader.Controls.Add(lblHeaderTitle);

        var lblHeaderSub = new Label
        {
            Text = "Please read the following license agreement carefully",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
            ForeColor = Color.FromArgb(100, 116, 139),
            Location = new Point(28, 33),
            AutoSize = true
        };
        pnlHeader.Controls.Add(lblHeaderSub);

        // Header Icon on the right (Clean MSI-style icon)
        if (this.Icon != null)
        {
            var picHeaderIcon = new PictureBox
            {
                Image = this.Icon.ToBitmap(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(445, 12),
                Size = new Size(38, 38),
                BackColor = Color.Transparent
            };
            pnlHeader.Controls.Add(picHeaderIcon);
        }

        this.Controls.Add(pnlHeader);

        // EULA RichTextBox
        txtEula = new RichTextBox
        {
            Location = new Point(18, 76),
            Size = new Size(460, 195),
            ReadOnly = true,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.5f),
            Text = GetEulaText()
        };
        this.Controls.Add(txtEula);

        // Accept Checkbox
        chkAccept = new CheckBox
        {
            Text = "I accept the terms in the License Agreement",
            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
            ForeColor = Color.FromArgb(15, 23, 42),
            Location = new Point(18, 278),
            Size = new Size(460, 22)
        };
        chkAccept.CheckedChanged += (s, e) =>
        {
            btnInstall.Enabled = chkAccept.Checked;
        };
        this.Controls.Add(chkAccept);

        // Auto-detected connection information line
        lblConnection = new Label
        {
            Text = $"Server: {_host}" + (!string.IsNullOrEmpty(_orgId) ? $"  |  Organization: {_orgId}" : " (Auto-detecting...)"),
            Font = new Font("Segoe UI", 8f, FontStyle.Regular),
            ForeColor = Color.FromArgb(100, 116, 139),
            Location = new Point(20, 304),
            Size = new Size(455, 18)
        };
        this.Controls.Add(lblConnection);

        // Progress Bar
        progressBar = new ProgressBar
        {
            Location = new Point(18, 298),
            Size = new Size(460, 18),
            Visible = false
        };
        this.Controls.Add(progressBar);

        // Status Label (during installation)
        lblStatus = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(71, 85, 105),
            Location = new Point(18, 320),
            Size = new Size(460, 18),
            Visible = false
        };
        this.Controls.Add(lblStatus);

        // Bottom Button Bar Panel
        var pnlBottom = new Panel
        {
            Size = new Size(510, 48),
            Location = new Point(0, 335),
            BackColor = Color.FromArgb(240, 240, 240)
        };
        pnlBottom.Paint += (s, e) =>
        {
            using var pen = new Pen(Color.FromArgb(217, 217, 217));
            e.Graphics.DrawLine(pen, 0, 0, 510, 0);
        };

        btnInstall = new Button
        {
            Text = "Install",
            Location = new Point(300, 11),
            Size = new Size(88, 26),
            Font = new Font("Segoe UI", 8.5f),
            Enabled = false,
            BackColor = SystemColors.ControlLight,
            UseVisualStyleBackColor = true
        };
        btnInstall.Click += async (s, e) =>
        {
            await RunInstallation();
        };
        pnlBottom.Controls.Add(btnInstall);

        btnCancel = new Button
        {
            Text = "Cancel",
            Location = new Point(395, 11),
            Size = new Size(88, 26),
            Font = new Font("Segoe UI", 8.5f),
            BackColor = SystemColors.ControlLight,
            UseVisualStyleBackColor = true
        };
        btnCancel.Click += (s, e) =>
        {
            this.Close();
        };
        pnlBottom.Controls.Add(btnCancel);

        this.Controls.Add(pnlBottom);

        // Background auto-discovery for organization name/branding
        this.Load += async (s, e) =>
        {
            if (!string.IsNullOrEmpty(_host))
            {
                try
                {
                    var (fetchedOrg, name) = await Program.FetchOrgIdFromServer(_host);
                    if (string.IsNullOrEmpty(_orgId) && !string.IsNullOrEmpty(fetchedOrg))
                    {
                        _orgId = fetchedOrg;
                    }
                    _orgName = name;
                    lblConnection.Text = $"Server: {_host}  |  Organization: {(!string.IsNullOrEmpty(_orgName) ? _orgName : (!string.IsNullOrEmpty(_orgId) ? _orgId : "Default"))}";
                }
                catch { }
            }
        };
    }

    private string GetEulaText()
    {
        return @"END USER LICENSE AGREEMENT (EULA) FOR ZEPWIRE REMOTE MANAGEMENT AGENT

1. LICENSE GRANT
Subject to the terms and conditions of this Agreement, Zepwire grants you a non-exclusive, non-transferable, limited license to install and run the Zepwire Remote Management Agent on your authorized devices.

2. SERVICE ACCESS & SECURITY
The Zepwire Remote Agent runs as a background system service (NT AUTHORITY\SYSTEM) to facilitate unattended remote control, support, and administrative execution. You are solely responsible for configuring secure communication hosts and authorization rules.

3. PROHIBITED USE
You may not use this software for unauthorized remote control, malicious execution, monitoring, or deployment of unapproved software on any device or network.

4. DATA & PRIVACY
Zepwire Remote Agent collects device metadata (hostname, OS version, hardware ID) for remote management purposes only. No personal data is transmitted without explicit configuration.

5. NO WARRANTY
THE SOFTWARE IS PROVIDED 'AS IS', WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. ZEPWIRE SHALL NOT BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY ARISING FROM THE USE OF THIS SOFTWARE.

6. UNINSTALLATION
You can fully uninstall Zepwire Remote Agent at any time via Windows Settings > Installed Apps, or by running the agent executable with the '--uninstall' flag.";
    }

    private async Task RunInstallation()
    {
        string host = _host;
        string orgId = _orgId;

        chkAccept.Enabled = false;
        btnInstall.Enabled = false;
        btnCancel.Enabled = false;
        lblConnection.Visible = false;

        progressBar.Visible = true;
        lblStatus.Visible = true;
        progressBar.Style = ProgressBarStyle.Marquee;
        lblStatus.Text = "Starting installation...";

        try
        {
            await Task.Run(() =>
            {
                Program.ExecuteInstallationAction(status =>
                {
                    this.Invoke((MethodInvoker)delegate
                    {
                        lblStatus.Text = status;
                    });
                }, host, orgId);
            });

            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 100;
            lblStatus.Text = "Zepwire installation completed successfully!";
            MessageBox.Show(
                "✅ Zepwire Remote Agent has been installed successfully!\n\n" +
                "• Zepwire Agent service is now running in the background\n" +
                "• Look for the Zepwire icon in your system tray",
                "Zepwire Installation Complete",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            this.Close();
        }
        catch (Exception ex)
        {
            progressBar.Style = ProgressBarStyle.Blocks;
            lblStatus.Text = "Installation failed!";
            MessageBox.Show($"Installation failed:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            chkAccept.Enabled = true;
            btnInstall.Enabled = true;
            btnCancel.Enabled = true;
            lblConnection.Visible = true;
        }
    }
}
