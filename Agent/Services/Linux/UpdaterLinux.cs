using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Utilities;
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services.Linux;


public class UpdaterLinux : IUpdater
{
    private readonly SemaphoreSlim _checkForUpdatesLock = new(1, 1);
    private readonly IConfigService _configService;
    private readonly IUpdateDownloader _updateDownloader;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<UpdaterLinux> _logger;
    private readonly SemaphoreSlim _installLatestVersionLock = new(1, 1);
    private readonly System.Timers.Timer _updateTimer = new(TimeSpan.FromHours(6).TotalMilliseconds);
    private DateTimeOffset _lastUpdateFailure;

    public UpdaterLinux(
        IConfigService configService,
        IUpdateDownloader updateDownloader,
        IHttpClientFactory httpClientFactory,
        ILogger<UpdaterLinux> logger)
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
                _logger.LogInformation("Skipping update check due to previous failure.  Restart the service to try again, or manually install the update.");
                return;
            }


            var connectionInfo = _configService.GetConnectionInfo();
            var serverUrl = _configService.GetConnectionInfo().Host;

            var fileUrl = serverUrl + $"/Content/Zepwire-Linux.zip";

            using var httpClient = _httpClientFactory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Head, fileUrl);
            // F-03: carry the device token on the update probe as well.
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
                _logger.LogInformation("Service Updater: Version is current.");
                return;
            }

            _logger.LogInformation("Service Updater: Update found.");

            var newEtag = response.Headers.ETag?.ToString();
            await InstallLatestVersion(newEtag);

        }
        catch (WebException ex) when (ex.Response is HttpWebResponse http && http.StatusCode == HttpStatusCode.NotModified)
        {
            _logger.LogInformation("Service Updater: Version is current.");
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while checking for updates.");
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
            await _installLatestVersionLock.WaitAsync();

            var connectionInfo = _configService.GetConnectionInfo();
            var serverUrl = connectionInfo.Host ?? string.Empty;

            _logger.LogInformation("Service Updater: Downloading install package.");

            const string updatesDir = "/var/lib/zepwire/updates";
            Directory.CreateDirectory(updatesDir);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(updatesDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
            }

            var zipPath = Path.Combine(updatesDir, "ZepwireUpdate.zip");
            var installerPath = Path.Combine(updatesDir, "ZepwireUpdate.sh");
            var normalizedHost = serverUrl.Trim().TrimEnd('/');

            string platform;

            if (RuntimeInformation.OSDescription.Contains("Ubuntu", StringComparison.OrdinalIgnoreCase))
            {
                platform = "UbuntuInstaller-x64";
            }
            else if (RuntimeInformation.OSDescription.Contains("Manjaro", StringComparison.OrdinalIgnoreCase))
            {
                platform = "ManjaroInstaller-x64";
            }
            else
            {
                throw new PlatformNotSupportedException();
            }

            string expectedSha256;
            string expectedScriptSha256;
            using (var shaClient = _httpClientFactory.CreateClient())
            {
                // F-03: hash endpoints require the enrolled-device token.
                async Task<string> GetHashAsync(string url)
                {
                    using var hashRequest = new HttpRequestMessage(HttpMethod.Get, url);
                    if (!string.IsNullOrWhiteSpace(connectionInfo.ServerVerificationToken))
                    {
                        hashRequest.Headers.TryAddWithoutValidation(Zepwire.Shared.AppConstants.DeviceVerificationTokenHeaderName, connectionInfo.ServerVerificationToken);
                    }

                    using var hashResponse = await shaClient.SendAsync(hashRequest);
                    hashResponse.EnsureSuccessStatusCode();
                    return (await hashResponse.Content.ReadAsStringAsync())
                        .Trim()
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]
                        .ToLowerInvariant();
                }

                expectedSha256 = await GetHashAsync($"{normalizedHost}/api/AgentUpdate/DownloadPackage/linux/sha256");
                expectedScriptSha256 = await GetHashAsync($"{normalizedHost}/API/ClientDownloads/{platform}/{connectionInfo.OrganizationID}/sha256");
            }

            if (!PeerToPeerCacheService.IsValidSha256Hex(expectedSha256))
            {
                _logger.LogError("Service Updater: Invalid or missing SHA-256 digest from server. Aborting Linux update.");
                _lastUpdateFailure = DateTimeOffset.Now;
                return;
            }

            if (!PeerToPeerCacheService.IsValidSha256Hex(expectedScriptSha256))
            {
                _logger.LogError("Service Updater: Invalid or missing script SHA-256 digest from server. Aborting Linux update.");
                _lastUpdateFailure = DateTimeOffset.Now;
                return;
            }

            await _updateDownloader.DownloadFile(
                   $"{normalizedHost}/API/ClientDownloads/{platform}/{connectionInfo.OrganizationID}",
                   installerPath,
                   connectionInfo.ServerVerificationToken);

            await _updateDownloader.DownloadFile(
               $"{normalizedHost}/API/AgentUpdate/DownloadPackage/linux",
               zipPath,
               connectionInfo.ServerVerificationToken);

            using (var fs = File.OpenRead(installerPath))
            {
                var actualScriptHash = Convert.ToHexString(await SHA256.HashDataAsync(fs)).ToLowerInvariant();
                if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(actualScriptHash),
                    Encoding.ASCII.GetBytes(expectedScriptSha256)))
                {
                    _logger.LogError("Service Updater: SHA-256 mismatch for Linux update script. Aborting.");
                    try { File.Delete(installerPath); } catch { }
                    try { File.Delete(zipPath); } catch { }
                    _lastUpdateFailure = DateTimeOffset.Now;
                    return;
                }
            }

            using (var fs = File.OpenRead(zipPath))
            {
                var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs)).ToLowerInvariant();
                if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(actualHash),
                    Encoding.ASCII.GetBytes(expectedSha256)))
                {
                    _logger.LogError("Service Updater: SHA-256 mismatch for Linux update package. Aborting.");
                    try { File.Delete(zipPath); } catch { }
                    try { File.Delete(installerPath); } catch { }
                    _lastUpdateFailure = DateTimeOffset.Now;
                    return;
                }
            }

            _logger.LogInformation("Launching installer to perform update.");

            if (!string.IsNullOrEmpty(etag))
            {
                await File.WriteAllTextAsync("etag.txt", etag);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(installerPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var psi = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(installerPath);
            psi.ArgumentList.Add("--path");
            psi.ArgumentList.Add(zipPath);
            Process.Start(psi);
        }
        catch (WebException ex) when (ex.Status == WebExceptionStatus.Timeout)
        {
            _logger.LogWarning("Timed out while waiting to download update.");
            _lastUpdateFailure = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while installing latest version.");
            _lastUpdateFailure = DateTimeOffset.Now;
        }
        finally
        {
            _installLatestVersionLock.Release();
        }
    }

    private async void UpdateTimer_Elapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        await CheckForUpdates();
    }

}
