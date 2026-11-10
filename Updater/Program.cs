using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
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
class Program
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
                    expectedSha256 = File.ReadAllText(companionHashFile).Trim();
                }
            }

            if (!string.IsNullOrEmpty(expectedSha256))
            {
                Log($"Verifying payload SHA-256 (expected: {expectedSha256})...");
                using var fs = File.OpenRead(zipPath);
                using var sha256 = SHA256.Create();
                var actualHashBytes = sha256.ComputeHash(fs);
                var actualHash = Convert.ToHexString(actualHashBytes).ToLowerInvariant();
                var normalizedExpected = expectedSha256.ToLowerInvariant();

                if (!string.Equals(actualHash, normalizedExpected, StringComparison.OrdinalIgnoreCase))
                {
                    Log($"FATAL: Hash mismatch! Expected {normalizedExpected}, but computed {actualHash}. Aborting update.");
                    return;
                }
                Log("SHA-256 verification passed.");
            }

            // Step 2: Wait for agent process to cleanly terminate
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

            // Step 3: Create backup directory for rollback safety
            if (Directory.Exists(backupDir))
            {
                Directory.Delete(backupDir, true);
            }
            Directory.CreateDirectory(backupDir);

            // Step 4: Extract files with backup and retry logic
            Log("Beginning archive extraction...");
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue; // Skip directory entries

                    var destPath = Path.Combine(extractDir, entry.FullName);
                    var destSubDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(destSubDir))
                    {
                        Directory.CreateDirectory(destSubDir);
                    }

                    // Backup existing file if present
                    if (File.Exists(destPath))
                    {
                        var relativePath = Path.GetRelativePath(extractDir, destPath);
                        var backupFilePath = Path.Combine(backupDir, relativePath);
                        var backupFileDir = Path.GetDirectoryName(backupFilePath);
                        if (!string.IsNullOrEmpty(backupFileDir))
                        {
                            Directory.CreateDirectory(backupFileDir);
                        }
                        File.Copy(destPath, backupFilePath, true);
                    }

                    // Extract with retry loop (for file lock resilience)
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
            Log("Archive extracted successfully.");

            // Step 5: Locate agent binary (cross-platform)
            var agentExe = Path.Combine(extractDir, "Zepwire_Agent.exe");
            if (!File.Exists(agentExe))
            {
                var unixAgent = Path.Combine(extractDir, "Zepwire_Agent");
                if (File.Exists(unixAgent))
                {
                    agentExe = unixAgent;
                }
            }

            // Step 6: Launch new agent binary & perform health check
            Log($"Starting agent binary: {agentExe}");
            Process? newProcess = null;
            if (File.Exists(agentExe))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = agentExe,
                    WorkingDirectory = extractDir,
                    UseShellExecute = true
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
            }
            else
            {
                throw new FileNotFoundException($"Agent binary not found at '{agentExe}'");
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
            Log("Initiating automated rollback to previous working version...");
            Rollback(extractDir, backupDir);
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
            foreach (var backupFile in backupFiles)
            {
                var relPath = Path.GetRelativePath(backupDir, backupFile);
                var targetPath = Path.Combine(extractDir, relPath);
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
                    UseShellExecute = true
                });
                Log("Previous agent binary restored and relaunched.");
            }
        }
        catch (Exception rollbackEx)
        {
            Log($"FATAL: Rollback also failed: {rollbackEx.Message}");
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
