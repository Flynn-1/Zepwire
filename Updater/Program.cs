using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace Updater;

/// <summary>
/// LO-3 · Hardened Zepwire Agent Updater
///
/// Features:
/// 1. SHA-256 checksum verification before applying payload.
/// 2. Pre-update backup of replaced files into .update_backup.
/// 3. Resilient retry loops for file unlocking (anti-virus / OS locks).
/// 4. Automatic rollback to previous working version if new binary fails to launch.
/// 5. Cross-platform executable detection (Windows .exe, Linux/macOS binary).
/// 6. Comprehensive audit logging to updater.log.
/// </summary>
public class Program
{
    private static string _logFile = "updater.log";

    static void Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("Usage: Updater.exe <AgentPid> <ZipFilePath> <ExtractDir> [ExpectedSha256]");
            return;
        }

        if (!int.TryParse(args[0], out int pid))
        {
            Console.WriteLine("Error: Invalid PID specified.");
            return;
        }

        string zipPath = args[1];
        string extractDir = args[2];
        string? expectedSha256 = args.Length >= 4 ? args[3].Trim() : null;

        _logFile = Path.Combine(extractDir, "updater.log");
        Log($"=== Zepwire Updater started for PID {pid} ===");
        Log($"Payload: {zipPath}");
        Log($"Target Directory: {extractDir}");

        string backupDir = Path.Combine(extractDir, ".update_backup");
        string stagingDir = Path.Combine(Path.GetTempPath(), $"zepwire_update_stage_{Guid.NewGuid():N}");
        bool appliedToTarget = false;

        try
        {
            if (!File.Exists(zipPath))
            {
                Log($"Error: Update payload zip not found at '{zipPath}'");
                return;
            }

            // Step 1: SHA-256 Hash Verification
            if (string.IsNullOrEmpty(expectedSha256))
            {
                var companionHashFile = zipPath + ".sha256";
                if (File.Exists(companionHashFile))
                {
                    expectedSha256 = File.ReadAllText(companionHashFile).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                }
            }

#if !DEBUG
            if (string.IsNullOrWhiteSpace(expectedSha256))
            {
                Log("FATAL: SHA-256 checksum is required in release builds. Aborting update.");
                return;
            }
#endif

            if (!string.IsNullOrEmpty(expectedSha256))
            {
                Log($"Verifying payload SHA-256 (expected: {expectedSha256})...");
                using var fs = File.OpenRead(zipPath);
                using var sha256 = SHA256.Create();
                var actualHashBytes = sha256.ComputeHash(fs);
                var actualHash = Convert.ToHexString(actualHashBytes).ToLowerInvariant();
                var normalizedExpected = expectedSha256.ToLowerInvariant();

                if (actualHash.Length != normalizedExpected.Length ||
                    !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actualHash), Encoding.ASCII.GetBytes(normalizedExpected)))
                {
                    Log($"FATAL: Hash mismatch! Expected {normalizedExpected}, but computed {actualHash}. Aborting update.");
                    return;
                }
                Log("SHA-256 verification passed.");
            }

            // Step 2: Extract payload to isolated staging directory & verify binary before touching extractDir
            Log($"Staging archive extraction in '{stagingDir}'...");
            Directory.CreateDirectory(stagingDir);
            ExtractZipWithBackup(zipPath, stagingDir, backupDir: null);

            var stagedAgentExe = FindAgentBinary(stagingDir);
            if (stagedAgentExe == null)
            {
                throw new FileNotFoundException($"Agent binary not found in staged update '{stagingDir}'.");
            }

            if (OperatingSystem.IsWindows())
            {
                var existingAgentExe = Path.Combine(extractDir, "Zepwire_Agent.exe");
                var sigStatus = VerifyWindowsAuthenticode(stagedAgentExe, existingAgentExe);
#if !DEBUG
                if (sigStatus != 0)
                {
                    throw new InvalidOperationException($"Authenticode verification failed for staged '{stagedAgentExe}' (WinVerifyTrust=0x{sigStatus:X8}). Aborting update.");
                }
#else
                // In Debug builds allow unsigned local dev binaries (TRUST_E_NOSIGNATURE = 0x800B0100), but still fail on tampered or untrusted signatures.
                if (sigStatus != 0 && sigStatus != unchecked((int)0x800B0100))
                {
                    throw new InvalidOperationException($"Authenticode signature verification failed for staged '{stagedAgentExe}' (WinVerifyTrust=0x{sigStatus:X8}).");
                }
#endif
                Log("Staged Authenticode verification passed.");
            }

            // Step 3: Wait for agent process to cleanly terminate
            Log($"Waiting for process {pid} to terminate...");
            try
            {
                var process = Process.GetProcessById(pid);
                if (!process.WaitForExit(15000))
                {
                    Log($"Process {pid} did not exit within 15 seconds. Attempting kill...");
                    process.Kill();
                    process.WaitForExit(3000);
                }
            }
            catch (ArgumentException)
            {
                // Process already exited
                Log($"Process {pid} has already exited.");
            }

            // Allow extra time for OS file handles to be released
            Thread.Sleep(1500);

            // Step 4: Create backup directory for rollback safety & apply staged files
            if (Directory.Exists(backupDir))
            {
                Directory.Delete(backupDir, true);
            }
            Directory.CreateDirectory(backupDir);

            Log("Applying staged update to target directory with backup...");
            appliedToTarget = true;
            ApplyStagedDirectoryWithBackup(stagingDir, extractDir, backupDir);
            Log("Staged update applied successfully.");

            // Step 5: Locate agent binary (cross-platform)
            var agentExe = FindAgentBinary(extractDir)
                ?? throw new FileNotFoundException($"Agent binary not found in '{extractDir}'.");

            // Step 6: Launch new agent binary & perform health check
            Log($"Starting agent binary: {agentExe}");
            Process? newProcess = null;
            var psi = new ProcessStartInfo
            {
                FileName = agentExe,
                WorkingDirectory = extractDir,
                UseShellExecute = false
            };

            newProcess = Process.Start(psi);
            if (newProcess != null)
            {
                // Monitor new process for early crash
                Thread.Sleep(3000);
                if (newProcess.HasExited && newProcess.ExitCode != 0)
                {
                    throw new InvalidOperationException($"New agent process exited prematurely with code {newProcess.ExitCode}.");
                }
                Log($"Agent successfully started with PID {newProcess.Id}.");
            }

            // Step 7: Clean up zip & backup on success
            try
            {
                if (File.Exists(zipPath))
                {
                    File.Delete(zipPath);
                }
                var companionHash = zipPath + ".sha256";
                if (File.Exists(companionHash))
                {
                    File.Delete(companionHash);
                }
                if (Directory.Exists(backupDir))
                {
                    Directory.Delete(backupDir, true);
                }
                Log("Cleanup completed. Update succeeded!");
            }
            catch (Exception ex)
            {
                Log($"Warning during post-update cleanup: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            Log($"CRITICAL UPDATE FAILURE: {ex.Message}");
            if (appliedToTarget)
            {
                Log("Initiating automated rollback to previous working version...");
                Rollback(extractDir, backupDir);
            }
            else
            {
                Log("Update aborted during staging before target directory was modified.");
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(stagingDir))
                {
                    Directory.Delete(stagingDir, true);
                }
            }
            catch (Exception ex)
            {
                Log($"Warning cleaning up staging directory '{stagingDir}': {ex.Message}");
            }
        }
    }

    private static void Rollback(string extractDir, string backupDir)
    {
        try
        {
            if (!Directory.Exists(backupDir))
            {
                Log("Rollback failed: No backup directory found.");
                return;
            }

            var backupFiles = Directory.GetFiles(backupDir, "*", SearchOption.AllDirectories);
            var canonicalExtractRoot = Path.GetFullPath(extractDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            foreach (var backupFile in backupFiles)
            {
                var relPath = Path.GetRelativePath(backupDir, backupFile);
                var targetPath = Path.GetFullPath(Path.Combine(extractDir, relPath));
                if (!targetPath.StartsWith(canonicalExtractRoot, pathComparison))
                {
                    throw new InvalidDataException($"Rollback path traversal blocked: {relPath}");
                }
                var targetDir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }
                File.Copy(backupFile, targetPath, true);
            }
            Log("Files restored from backup.");

            // Relaunch the restored agent
            var agentExe = Path.Combine(extractDir, "Zepwire_Agent.exe");
            if (!File.Exists(agentExe))
            {
                var unixAgent = Path.Combine(extractDir, "Zepwire_Agent");
                if (File.Exists(unixAgent))
                {
                    agentExe = unixAgent;
                }
            }

            if (File.Exists(agentExe))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = agentExe,
                    WorkingDirectory = extractDir,
                    UseShellExecute = false
                });
                Log("Previous agent binary restored and relaunched.");
            }
        }
        catch (Exception rollbackEx)
        {
            Log($"FATAL: Rollback also failed: {rollbackEx.Message}");
        }
    }

    public static void ExtractZipWithBackup(string zipPath, string extractDir, string? backupDir = null)
    {
        var canonicalExtractRoot = Path.GetFullPath(extractDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var canonicalBackupRoot = string.IsNullOrEmpty(backupDir)
            ? null
            : Path.GetFullPath(backupDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            var destPath = Path.GetFullPath(Path.Combine(extractDir, entry.FullName));
            if (!destPath.StartsWith(canonicalExtractRoot, comparison))
            {
                throw new InvalidDataException($"Blocked Zip Slip entry: '{entry.FullName}'");
            }

            var destSubDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destSubDir))
            {
                Directory.CreateDirectory(destSubDir);
            }

            if (canonicalBackupRoot != null && File.Exists(destPath))
            {
                var relativePath = Path.GetRelativePath(extractDir, destPath);
                var backupFilePath = Path.GetFullPath(Path.Combine(backupDir!, relativePath));
                if (!backupFilePath.StartsWith(canonicalBackupRoot, comparison))
                {
                    throw new InvalidDataException($"Blocked backup path traversal: '{relativePath}'");
                }
                var backupFileDir = Path.GetDirectoryName(backupFilePath);
                if (!string.IsNullOrEmpty(backupFileDir))
                {
                    Directory.CreateDirectory(backupFileDir);
                }
                File.Copy(destPath, backupFilePath, true);
            }

            bool extracted = false;
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                try
                {
                    entry.ExtractToFile(destPath, overwrite: true);
                    extracted = true;
                    break;
                }
                catch (IOException) when (attempt < 5)
                {
                    Thread.Sleep(500 * attempt);
                }
            }

            if (!extracted)
            {
                throw new IOException($"Failed to overwrite '{destPath}' after multiple attempts.");
            }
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

    private static string? FindAgentBinary(string directory)
    {
        var winAgent = Path.Combine(directory, "Zepwire_Agent.exe");
        if (File.Exists(winAgent))
        {
            return winAgent;
        }

        var unixAgent = Path.Combine(directory, "Zepwire_Agent");
        if (File.Exists(unixAgent))
        {
            return unixAgent;
        }

        return null;
    }

    private static void ApplyStagedDirectoryWithBackup(string stagingDir, string extractDir, string backupDir)
    {
        var canonicalExtractRoot = Path.GetFullPath(extractDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var canonicalBackupRoot = Path.GetFullPath(backupDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        foreach (var stagedFile in Directory.GetFiles(stagingDir, "*", SearchOption.AllDirectories))
        {
            var relPath = Path.GetRelativePath(stagingDir, stagedFile);
            var destPath = Path.GetFullPath(Path.Combine(extractDir, relPath));
            if (!destPath.StartsWith(canonicalExtractRoot, comparison))
            {
                throw new InvalidDataException($"Blocked staged path traversal: '{relPath}'");
            }

            var destSubDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destSubDir))
            {
                Directory.CreateDirectory(destSubDir);
            }

            if (File.Exists(destPath))
            {
                var backupFilePath = Path.GetFullPath(Path.Combine(backupDir, relPath));
                if (!backupFilePath.StartsWith(canonicalBackupRoot, comparison))
                {
                    throw new InvalidDataException($"Blocked backup path traversal: '{relPath}'");
                }
                var backupFileDir = Path.GetDirectoryName(backupFilePath);
                if (!string.IsNullOrEmpty(backupFileDir))
                {
                    Directory.CreateDirectory(backupFileDir);
                }
                File.Copy(destPath, backupFilePath, true);
            }

            bool copied = false;
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                try
                {
                    File.Copy(stagedFile, destPath, overwrite: true);
                    copied = true;
                    break;
                }
                catch (IOException) when (attempt < 5)
                {
                    Thread.Sleep(500 * attempt);
                }
            }

            if (!copied)
            {
                throw new IOException($"Failed to overwrite '{destPath}' after multiple attempts.");
            }
        }
    }

    public static int VerifyWindowsAuthenticode(string filePath, string? referenceSignedPath = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            return 0;
        }

        var fullPath = Path.GetFullPath(filePath);
        int result = RunWinVerifyTrust(fullPath);
        if (result != 0)
        {
            return result;
        }

        using var candidateCert = TryLoadSignerCertificate(fullPath);
        if (candidateCert == null)
        {
            return unchecked((int)0x800B0100); // TRUST_E_NOSIGNATURE
        }

        using var referenceCert = TryLoadTrustedReferenceCertificate(referenceSignedPath);
        if (referenceCert != null)
        {
            bool thumbprintMatch = string.Equals(candidateCert.Thumbprint, referenceCert.Thumbprint, StringComparison.OrdinalIgnoreCase);
            bool subjectMatch = string.Equals(candidateCert.Subject, referenceCert.Subject, StringComparison.OrdinalIgnoreCase);
            if (!thumbprintMatch && !subjectMatch)
            {
                Log($"FATAL: Authenticode signer mismatch! Expected '{referenceCert.Subject}' ({referenceCert.Thumbprint}), got '{candidateCert.Subject}' ({candidateCert.Thumbprint}).");
                return unchecked((int)0x800B0004); // TRUST_E_SUBJECT_NOT_TRUSTED
            }
        }

        return 0;
    }

    private static X509Certificate2? TryLoadTrustedReferenceCertificate(string? referenceSignedPath)
    {
        var candidates = new[] { Environment.ProcessPath, referenceSignedPath };
        foreach (var path in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                continue;
            }

            var fullRefPath = Path.GetFullPath(path);
            if (RunWinVerifyTrust(fullRefPath) != 0)
            {
                continue;
            }

            var cert = TryLoadSignerCertificate(fullRefPath);
            if (cert != null)
            {
                return cert;
            }
        }

        return null;
    }

    private static X509Certificate2? TryLoadSignerCertificate(string filePath)
    {
        try
        {
            using var baseCert = X509Certificate.CreateFromSignedFile(filePath);
            return new X509Certificate2(baseCert);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static int RunWinVerifyTrust(string fullPath)
    {
        var actionGenericVerifyV2 = new Guid("{00AAC56B-CD44-11d0-8CC2-00C04FC295EE}");
        var fileInfo = new WINTRUST_FILE_INFO
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
            pcwszFilePath = fullPath,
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
                dwUIChoice = 2, // WTD_UI_NONE
                fdwRevocationChecks = 0, // WTD_REVOKE_NONE (do not break offline hosts)
                dwUnionChoice = 1, // WTD_CHOICE_FILE
                pFile = fileInfoPtr,
                dwStateAction = 1, // WTD_STATEACTION_VERIFY
                dwProvFlags = 0x00000080 // WTD_CACHE_ONLY_URL_RETRIEVAL
            };

            int result = WinVerifyTrust(nint.Zero, actionGenericVerifyV2, ref wvtData);
            wvtData.dwStateAction = 2; // WTD_STATEACTION_CLOSE
            WinVerifyTrust(nint.Zero, actionGenericVerifyV2, ref wvtData);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(fileInfoPtr);
        }
    }

    private static void Log(string message)
    {
        var line = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}] {message}";
        Console.WriteLine(line);
        try
        {
            File.AppendAllText(_logFile, line + Environment.NewLine);
        }
        catch { /* best-effort logging */ }
    }
}
