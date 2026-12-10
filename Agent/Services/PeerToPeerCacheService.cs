using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IPeerToPeerCacheService : IHostedService
{
    Task<string?> QueryAndDownload(string expectedSha256Hash, string destinationPath, CancellationToken cancellationToken);
    Task StoreInCache(string expectedSha256Hash, string sourcePath);
}

public class PeerToPeerCacheService : BackgroundService, IPeerToPeerCacheService
{
    private const int Port = 53489;
    private static readonly Regex Sha256HexRegex = new("^[a-fA-F0-9]{64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly IConfigService _configService;
    private readonly ILogger<PeerToPeerCacheService> _logger;
    private readonly string _cacheDir;
    private UdpClient? _udpListener;

    [ActivatorUtilitiesConstructor]
    public PeerToPeerCacheService(IConfigService configService, ILogger<PeerToPeerCacheService> logger)
    {
        _configService = configService;
        _logger = logger;
        _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZepwireAgent",
            "LocalCache"
        );
        Directory.CreateDirectory(_cacheDir);
    }

    public static bool IsValidSha256Hex(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Sha256HexRegex.IsMatch(value);

    private bool TryGetSafeCacheFilePath(string? fileHash, out string fullCacheFilePath)
    {
        fullCacheFilePath = string.Empty;
        if (!IsValidSha256Hex(fileHash))
        {
            return false;
        }

        var normalizedHash = fileHash!.ToLowerInvariant();
        var cacheRoot = Path.GetFullPath(_cacheDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(_cacheDir, normalizedHash));

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!candidate.StartsWith(cacheRoot, comparison))
        {
            return false;
        }

        fullCacheFilePath = candidate;
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        bool loggedDisabled = false;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connInfo = _configService.GetConnectionInfo();
                if (!connInfo.EnableP2PCache || string.IsNullOrWhiteSpace(connInfo.P2PHmacKey))
                {
                    if (_udpListener != null)
                    {
                        _logger.LogInformation("Peer-to-Peer Cache disabled; closing UDP listener on port {Port}.", Port);
                        _udpListener.Dispose();
                        _udpListener = null;
                    }
                    else if (!loggedDisabled)
                    {
                        _logger.LogInformation("Peer-to-Peer Cache is disabled by default; UDP port {Port} will not be bound.", Port);
                        loggedDisabled = true;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                    continue;
                }

                if (_udpListener == null)
                {
                    _logger.LogInformation("Starting Peer-to-Peer Cache UDP listener on port {Port}.", Port);
                    try
                    {
                        _udpListener = new UdpClient(Port);
                        loggedDisabled = false;
                    }
                    catch (SocketException ex)
                    {
                        _logger.LogWarning(ex, "Failed to bind to P2P port {Port}. Peer-to-Peer cache will remain inactive.", Port);
                        return;
                    }
                }

                var result = await _udpListener.ReceiveAsync(stoppingToken);
                connInfo = _configService.GetConnectionInfo();
                if (!connInfo.EnableP2PCache || string.IsNullOrWhiteSpace(connInfo.P2PHmacKey))
                {
                    continue;
                }

                var message = Encoding.UTF8.GetString(result.Buffer);

                // Strict authenticated format ONLY: QUERY:<64-hex-sha256>:<64-hex-hmac>
                if (!message.StartsWith("QUERY:", StringComparison.Ordinal))
                {
                    continue;
                }

                var payload = message["QUERY:".Length..];
                var parts = payload.Split(':');
                if (parts.Length != 2)
                {
                    _logger.LogWarning("P2P query rejected: missing or malformed HMAC fields from {endpoint}", result.RemoteEndPoint);
                    continue;
                }

                var fileHash = parts[0];
                var sig = parts[1];

                if (!IsValidSha256Hex(fileHash))
                {
                    _logger.LogWarning("P2P query rejected: invalid SHA-256 hash format from {endpoint}", result.RemoteEndPoint);
                    continue;
                }

                if (!VerifyHmacSignature(fileHash.ToLowerInvariant(), sig, connInfo.P2PHmacKey) &&
                    !VerifyHmacSignature(fileHash, sig, connInfo.P2PHmacKey))
                {
                    _logger.LogWarning("P2P query rejected: invalid HMAC signature from {endpoint}", result.RemoteEndPoint);
                    continue;
                }

                if (!TryGetSafeCacheFilePath(fileHash, out var cacheFilePath))
                {
                    _logger.LogWarning("P2P query rejected: path containment check failed from {endpoint}", result.RemoteEndPoint);
                    continue;
                }

                if (File.Exists(cacheFilePath))
                {
                    var normalizedHash = fileHash.ToLowerInvariant();
                    _logger.LogInformation("P2P Query Match! Found cached file for SHA-256 {hash}. Starting TCP server.", normalizedHash);
                    var tcpListener = new TcpListener(IPAddress.Any, 0);
                    tcpListener.Start();
                    var servePort = ((IPEndPoint)tcpListener.LocalEndpoint).Port;

                    var respSig = ComputeHmacSignature($"{servePort}:{normalizedHash}", connInfo.P2PHmacKey);
                    var responseBytes = Encoding.UTF8.GetBytes($"RESPONSE:{servePort}:{normalizedHash}:{respSig}");
                    await _udpListener.SendAsync(responseBytes, responseBytes.Length, result.RemoteEndPoint);

                    var safePathToServe = cacheFilePath;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var cacheRoot = Path.GetFullPath(_cacheDir)
                                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                            var comparison = OperatingSystem.IsWindows()
                                ? StringComparison.OrdinalIgnoreCase
                                : StringComparison.Ordinal;
                            if (!Path.GetFullPath(safePathToServe).StartsWith(cacheRoot, comparison))
                            {
                                return;
                            }

                            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                            using var client = await tcpListener.AcceptTcpClientAsync(cts.Token);
                            using var stream = client.GetStream();
                            using var fileStream = File.OpenRead(safePathToServe);
                            await fileStream.CopyToAsync(stream, cts.Token);
                            _logger.LogInformation("Successfully served file SHA-256 {hash} via TCP port {port} to peer.", normalizedHash, servePort);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Error while serving cached file via TCP.");
                        }
                        finally
                        {
                            tcpListener.Stop();
                        }
                    }, CancellationToken.None);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in P2P cache UDP listener loop.");
                await Task.Delay(1000, stoppingToken);
            }
        }
    }

    public async Task<string?> QueryAndDownload(string expectedSha256Hash, string destinationPath, CancellationToken cancellationToken)
    {
        var connInfo = _configService.GetConnectionInfo();
        if (!connInfo.EnableP2PCache || string.IsNullOrWhiteSpace(connInfo.P2PHmacKey))
        {
            return null;
        }

        if (!IsValidSha256Hex(expectedSha256Hash))
        {
            return null;
        }

        var normalizedHash = expectedSha256Hash.ToLowerInvariant();
        var hmacKey = connInfo.P2PHmacKey;

        // Serve directly from local cache if already present and valid
        if (TryGetSafeCacheFilePath(normalizedHash, out var localCached) && File.Exists(localCached))
        {
            if (await VerifyFileSha256Async(localCached, normalizedHash, cancellationToken))
            {
                File.Copy(localCached, destinationPath, overwrite: true);
                return destinationPath;
            }
            try { File.Delete(localCached); } catch { }
        }

        try
        {
            var sig = ComputeHmacSignature(normalizedHash, hmacKey);
            _logger.LogInformation("Broadcasting P2P query for content SHA-256 {hash}.", normalizedHash);

            using var udpSender = new UdpClient();
            udpSender.EnableBroadcast = true;
            var queryBytes = Encoding.UTF8.GetBytes($"QUERY:{normalizedHash}:{sig}");
            await udpSender.SendAsync(queryBytes, queryBytes.Length, new IPEndPoint(IPAddress.Broadcast, Port));

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(2));

            var targetEndpoint = new IPEndPoint(IPAddress.Any, 0);
            while (!cts.IsCancellationRequested)
            {
                if (udpSender.Available > 0)
                {
                    var result = udpSender.Receive(ref targetEndpoint);
                    var response = Encoding.UTF8.GetString(result);
                    if (response.StartsWith("RESPONSE:", StringComparison.Ordinal))
                    {
                        var parts = response.Split(':');
                        // Strict authenticated format ONLY: RESPONSE:<servePort>:<fileHash>:<hmacSignature>
                        if (parts.Length == 4 &&
                            int.TryParse(parts[1], out var servePort) &&
                            servePort > 0 && servePort <= 65535 &&
                            IsValidSha256Hex(parts[2]) &&
                            string.Equals(parts[2], normalizedHash, StringComparison.OrdinalIgnoreCase))
                        {
                            var respSig = parts[3];
                            if (!VerifyHmacSignature($"{servePort}:{parts[2]}", respSig, hmacKey))
                            {
                                _logger.LogWarning("P2P response rejected: invalid HMAC signature from {endpoint}", targetEndpoint);
                                continue;
                            }

                            _logger.LogInformation("Authenticated P2P response received from peer {ip}:{port} for SHA-256 {hash}.", targetEndpoint.Address, servePort, normalizedHash);

                            var tempDownloadPath = $"{destinationPath}.p2p.{Guid.NewGuid():N}.tmp";
                            try
                            {
                                using (var tcpClient = new TcpClient())
                                {
                                    await tcpClient.ConnectAsync(targetEndpoint.Address, servePort, cancellationToken);
                                    using var stream = tcpClient.GetStream();
                                    using var fileStream = new FileStream(tempDownloadPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                                    await stream.CopyToAsync(fileStream, cancellationToken);
                                }

                                if (!await VerifyFileSha256Async(tempDownloadPath, normalizedHash, cancellationToken))
                                {
                                    _logger.LogWarning("P2P payload from peer {ip}:{port} failed SHA-256 verification (expected {hash}). Discarding.", targetEndpoint.Address, servePort, normalizedHash);
                                    try { File.Delete(tempDownloadPath); } catch { }
                                    continue;
                                }

                                File.Move(tempDownloadPath, destinationPath, overwrite: true);
                                _logger.LogInformation("P2P cache download verified and completed for SHA-256 {hash}.", normalizedHash);
                                await StoreInCache(normalizedHash, destinationPath);
                                return destinationPath;
                            }
                            finally
                            {
                                if (File.Exists(tempDownloadPath))
                                {
                                    try { File.Delete(tempDownloadPath); } catch { }
                                }
                            }
                        }
                    }
                }
                await Task.Delay(50, cts.Token);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("P2P download failed or timed out: {message}. Falling back to WAN.", ex.Message);
        }

        return null;
    }

    public async Task StoreInCache(string expectedSha256Hash, string sourcePath)
    {
        try
        {
            var connInfo = _configService.GetConnectionInfo();
            if (!connInfo.EnableP2PCache || string.IsNullOrWhiteSpace(connInfo.P2PHmacKey))
            {
                return;
            }

            if (!TryGetSafeCacheFilePath(expectedSha256Hash, out var cacheFilePath) || !File.Exists(sourcePath))
            {
                return;
            }

            var normalizedHash = expectedSha256Hash.ToLowerInvariant();
            if (!await VerifyFileSha256Async(sourcePath, normalizedHash, CancellationToken.None))
            {
                _logger.LogWarning("Refusing to store file {path} in P2P cache: content SHA-256 does not match {hash}.", sourcePath, normalizedHash);
                return;
            }

            if (!File.Exists(cacheFilePath))
            {
                var tempCacheFile = $"{cacheFilePath}.{Guid.NewGuid():N}.tmp";
                try
                {
                    using (var sourceStream = File.OpenRead(sourcePath))
                    using (var destStream = new FileStream(tempCacheFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true))
                    {
                        await sourceStream.CopyToAsync(destStream);
                    }
                    File.Move(tempCacheFile, cacheFilePath, overwrite: false);
                    _logger.LogInformation("Stored verified file in P2P cache under SHA-256 {hash}.", normalizedHash);
                }
                finally
                {
                    if (File.Exists(tempCacheFile))
                    {
                        try { File.Delete(tempCacheFile); } catch { }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Failed to store file in P2P cache: {message}.", ex.Message);
        }
    }

    private static async Task<bool> VerifyFileSha256Async(string filePath, string expectedHexHash, CancellationToken cancellationToken)
    {
        if (!IsValidSha256Hex(expectedHexHash) || !File.Exists(filePath))
        {
            return false;
        }

        var expectedBytes = Convert.FromHexString(expectedHexHash);
        using var fs = File.OpenRead(filePath);
        var actualBytes = await SHA256.HashDataAsync(fs, cancellationToken);
        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    private static string ComputeHmacSignature(string data, string p2pHmacKey)
    {
        var keyBytes = Encoding.UTF8.GetBytes(p2pHmacKey);
        var dataBytes = Encoding.UTF8.GetBytes(data);
        var digest = HMACSHA256.HashData(keyBytes, dataBytes);
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    private static bool VerifyHmacSignature(string data, string hexSignature, string? p2pHmacKey)
    {
        if (string.IsNullOrWhiteSpace(p2pHmacKey) || !IsValidSha256Hex(hexSignature))
        {
            return false;
        }

        byte[] providedBytes;
        try
        {
            providedBytes = Convert.FromHexString(hexSignature);
        }
        catch
        {
            return false;
        }

        var keyBytes = Encoding.UTF8.GetBytes(p2pHmacKey);
        var dataBytes = Encoding.UTF8.GetBytes(data);
        var expectedBytes = HMACSHA256.HashData(keyBytes, dataBytes);

        return CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _udpListener?.Dispose();
        _udpListener = null;
        return base.StopAsync(cancellationToken);
    }
}
