using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Utilities;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services.MacOS;

/// <summary>
/// F-03: macOS agents previously never auto-updated (all methods were no-ops),
/// leaving stale agents indefinitely. This mirrors the Windows flow:
/// authenticated update probe, authenticated SHA-256 fetch, authenticated
/// package download, constant-time hash verification, then delegation to the
/// cross-platform Zepwire_Updater binary (with a zip-slip-safe direct
/// extraction fallback).
/// </summary>
public class UpdaterMac : IUpdater
{
    private readonly SemaphoreSlim _checkForUpdatesLock = new(1, 1);
    private readonly SemaphoreSlim _installLatestVersionLock = new(1, 1);
    private readonly IConfigService _configService;
    private readonly IUpdateDownloader _updateDownloader;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<UpdaterMac> _logger;
    private readonly System.Timers.Timer _updateTimer = new(TimeSpan.FromHours(6).TotalMilliseconds);
    private DateTimeOffset _lastUpdateFailure;

    public UpdaterMac(
        IConfigService configService,
        IUpdateDownloader updateDownloader,
        IHttpClientFactory httpClientFactory,
        ILogger<UpdaterMac> logger)
    {
        _configService = configService;
        _updateDownloader = updateDownloader;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task BeginChecking()
    {
        if (EnvironmentHelper.IsDebug)
        {
            return;
        }

        await CheckForUpdates();
        _updateTimer.Elapsed += UpdateTimer_Elapsed;
        _updateTimer.Start();
    }

    public async Task CheckForUpdates()
    {
        if (!await _checkForUpdatesLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (EnvironmentHelper.IsDebug)
            {
                return;
            }

            if (_lastUpdateFailure.AddDays(1) > DateTimeOffset.Now)
            {
                _logger.LogInformation("Skipping update check due to previous failure. Updating will be tried again after 24 hours have passed.");
                return;
            }

            var connectionInfo = _configService.GetConnectionInfo();
            if (string.IsNullOrWhiteSpace(connectionInfo.ServerVerificationToken))
            {
                _logger.LogDebug("Skipping update check (macOS): device not yet enrolled.");
                return;
            }
            var serverUrl = connectionInfo.Host;
            var platform = GetMacPlatform();

            var fileUrl = serverUrl + $"/Content/Zepwire-MacOS-{platform}.zip";

            using var httpClient = _httpClientFactory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Head, fileUrl);
            if (!string.IsNullOrWhiteSpace(connectionInfo.ServerVerificationToken))
            {
                request.Headers.TryAddWithoutValidation(Zepwire.Shared.AppConstants.DeviceVerificationTokenHeaderName, connectionInfo.ServerVerificationToken);
            }

            if (File.Exists("etag.txt"))
            {
                var lastEtag = await File.ReadAllTextAsync("etag.txt");
                if (!string.IsNullOrWhiteSpace(lastEtag) &&
                    EntityTagHeaderValue.TryParse(lastEtag.Trim(), out var etag))
                {
                    request.Headers.IfNoneMatch.Add(etag);
                }
            }

            using var response = await httpClient.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                _logger.LogInformation("Service Updater (macOS): Version is current.");
                return;
            }

            _logger.LogInformation("Service Updater (macOS): Update found.");

            var newEtag = response.Headers.ETag?.ToString();
            await InstallLatestVersion(newEtag);
        }
        catch (WebException ex) when (ex.Response is HttpWebResponse response && response.StatusCode == HttpStatusCode.NotModified)
        {
            _logger.LogInformation("Service Updater (macOS): Version is current.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while checking for updates (macOS).");
        }
        finally
        {
            _checkForUpdatesLock.Release();
        }
    }

    public async Task InstallLatestVersion(string? etag = null)
    {
        try
        {
            _lastUpdateFailure = DateTimeOffset.MinValue;
            await _installLatestVersionLock.WaitAsync();

            var connectionInfo = _configService.GetConnectionInfo();
            if (string.IsNullOrWhiteSpace(connectionInfo.ServerVerificationToken))
            {
                _logger.LogDebug("Skipping update install (macOS): device not yet enrolled.");
                return;
            }
            var serverUrl = connectionInfo.Host ?? string.Empty;

            _logger.LogInformation("Service Updater (macOS): Downloading install package.");

            var updatesDir = "/Library/Application Support/Zepwire/updates";
            Directory.CreateDirectory(updatesDir);

            var zipPath = Path.Combine(updatesDir, "ZepwireUpdate.zip");
            var platform = GetMacPlatform();
            var normalizedHost = serverUrl.Trim().TrimEnd('/');

            string expectedSha256;
            using (var shaClient = _httpClientFactory.CreateClient())
            {
                using var shaRequest = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"{normalizedHost}/api/AgentUpdate/DownloadPackage/macos-{platform}/sha256");
                if (!string.IsNullOrWhiteSpace(connectionInfo.ServerVerificationToken))
                {
                    shaRequest.Headers.TryAddWithoutValidation(Zepwire.Shared.AppConstants.DeviceVerificationTokenHeaderName, connectionInfo.ServerVerificationToken);
                }

                using var shaResponse = await shaClient.SendAsync(shaRequest);
                shaResponse.EnsureSuccessStatusCode();
                expectedSha256 = (await shaResponse.Content.ReadAsStringAsync())
                    .Trim()
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]
                    .ToLowerInvariant();
            }

            if (!PeerToPeerCacheService.IsValidSha256Hex(expectedSha256))
            {
                _logger.LogError("Service Updater (macOS): Invalid or missing SHA-256 digest from server. Aborting update.");
                _lastUpdateFailure = DateTimeOffset.Now;
                return;
            }

            await _updateDownloader.DownloadFile(
                $"{normalizedHost}/api/AgentUpdate/DownloadPackage/macos-{platform}",
                zipPath,
                connectionInfo.ServerVerificationToken);

            using (var fs = File.OpenRead(zipPath))
            {
                var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs)).ToLowerInvariant();
                if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(actualHash),
                    Encoding.ASCII.GetBytes(expectedSha256)))
                {
                    _logger.LogError("Service Updater (macOS): SHA-256 mismatch for downloaded update (expected {Expected}, got {Actual}). Aborting.", expectedSha256, actualHash);
                    try { File.Delete(zipPath); } catch { }
                    _lastUpdateFailure = DateTimeOffset.Now;
                    return;
                }
            }

            _logger.LogInformation("Launching installer to perform update (macOS).");

            if (!string.IsNullOrEmpty(etag))
            {
                await File.WriteAllTextAsync("etag.txt", etag);
            }

            var agentDir = Path.TrimEndingDirectorySeparator(AppDomain.CurrentDomain.BaseDirectory);
            var updaterPath = Path.Combine(agentDir, "Zepwire_Updater");

            if (File.Exists(updaterPath))
            {
                var pid = Environment.ProcessId;
                var psi = new ProcessStartInfo
                {
                    FileName = updaterPath,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add(pid.ToString());
                psi.ArgumentList.Add(zipPath);
                psi.ArgumentList.Add(agentDir);
                psi.ArgumentList.Add(expectedSha256);
                Process.Start(psi);
            }
            else
            {
                _logger.LogInformation("Zepwire_Updater not found at {UpdaterPath}. Extracting update package directly...", updaterPath);
                try
                {
                    var canonicalAgentRoot = Path.GetFullPath(agentDir)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    using var archive = ZipFile.OpenRead(zipPath);
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        var destinationPath = Path.GetFullPath(Path.Combine(agentDir, entry.FullName));
                        if (!destinationPath.StartsWith(canonicalAgentRoot, StringComparison.Ordinal))
                        {
                            throw new InvalidDataException($"Zip Slip entry blocked in direct update: {entry.FullName}");
                        }

                        var destinationDir = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrEmpty(destinationDir) && !Directory.Exists(destinationDir))
                        {
                            Directory.CreateDirectory(destinationDir);
                        }

                        try
                        {
                            entry.ExtractToFile(destinationPath, overwrite: true);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Could not overwrite file {destinationPath} during direct update extraction.", destinationPath);
                        }
                    }

                    try { File.Delete(zipPath); } catch { }
                    _logger.LogInformation("Direct update extraction complete (macOS). Restarting agent...");
                    Environment.Exit(0);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to perform direct update extraction (macOS).");
                    _lastUpdateFailure = DateTimeOffset.Now;
                }
            }
        }
        catch (WebException ex) when (ex.Status == WebExceptionStatus.Timeout)
        {
            _logger.LogWarning("Timed out while waiting to download update (macOS).");
            _lastUpdateFailure = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while installing latest version (macOS).");
            _lastUpdateFailure = DateTimeOffset.Now;
        }
        finally
        {
            _installLatestVersionLock.Release();
        }
    }

    private static string GetMacPlatform()
        => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    private async void UpdateTimer_Elapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        await CheckForUpdates();
    }
}
