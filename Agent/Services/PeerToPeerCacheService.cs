using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IPeerToPeerCacheService : IHostedService
{
    Task<string?> QueryAndDownload(string fileUrl, string destinationPath, CancellationToken cancellationToken);
    Task StoreInCache(string fileUrl, string sourcePath);
}

public class PeerToPeerCacheService : BackgroundService, IPeerToPeerCacheService
{
    private const int Port = 53489;
    private readonly ILogger<PeerToPeerCacheService> _logger;
    private readonly string _cacheDir;
    private UdpClient? _udpListener;

    public PeerToPeerCacheService(ILogger<PeerToPeerCacheService> logger)
    {
        _logger = logger;
        _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZepwireAgent",
            "LocalCache"
        );
        Directory.CreateDirectory(_cacheDir);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Starting Peer-to-Peer Cache UDP listener on port {Port}.", Port);
        try
        {
            _udpListener = new UdpClient(Port);
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "Failed to bind to P2P port {Port}. Peer-to-Peer cache will be disabled.", Port);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var result = await _udpListener.ReceiveAsync(stoppingToken);
                var message = Encoding.UTF8.GetString(result.Buffer);

                // Format: QUERY:<fileHash>:<hmacSignature>
                if (message.StartsWith("QUERY:"))
                {
                    var payload = message["QUERY:".Length..];
                    var parts = payload.Split(':');

                    string fileHash;
                    if (parts.Length >= 2)
                    {
                        fileHash = parts[0];
                        var sig = parts[1];
                        if (!VerifyHmacSignature(fileHash, sig))
                        {
                            _logger.LogWarning("P2P query rejected: invalid HMAC signature from {endpoint}", result.RemoteEndPoint);
                            continue;
                        }
                    }
                    else
                    {
                        // Unsigned legacy query — log warning and accept during grace period
                        fileHash = payload;
                        _logger.LogDebug("P2P query received without HMAC signature from legacy peer {endpoint}", result.RemoteEndPoint);
                    }

                    var cacheFilePath = Path.Combine(_cacheDir, fileHash);

                    if (File.Exists(cacheFilePath))
                    {
                        _logger.LogInformation("P2P Query Match! Found cached file for hash {hash}. Starting TCP server.", fileHash);
                        var tcpListener = new TcpListener(IPAddress.Any, 0);
                        tcpListener.Start();
                        var servePort = ((IPEndPoint)tcpListener.LocalEndpoint).Port;

                        var sig = ComputeHmacSignature($"{servePort}:{fileHash}");
                        var responseBytes = Encoding.UTF8.GetBytes($"RESPONSE:{servePort}:{fileHash}:{sig}");
                        await _udpListener.SendAsync(responseBytes, responseBytes.Length, result.RemoteEndPoint);

                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                                using var client = await tcpListener.AcceptTcpClientAsync(cts.Token);
                                using var stream = client.GetStream();
                                using var fileStream = File.OpenRead(cacheFilePath);
                                await fileStream.CopyToAsync(stream, cts.Token);
                                _logger.LogInformation("Successfully served file hash {hash} via TCP port {port} to peer.", fileHash, servePort);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error while serving cached file via TCP.");
                            }
                            finally
                            {
                                tcpListener.Stop();
                            }
                        });
                    }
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

    public async Task<string?> QueryAndDownload(string fileUrl, string destinationPath, CancellationToken cancellationToken)
    {
        try
        {
            var hash = GetStringHash(fileUrl);
            var sig = ComputeHmacSignature(hash);
            _logger.LogInformation("Broadcasting P2P query for hash {hash} of URL {url}.", hash, fileUrl);

            using var udpSender = new UdpClient();
            udpSender.EnableBroadcast = true;
            var queryBytes = Encoding.UTF8.GetBytes($"QUERY:{hash}:{sig}");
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
                    if (response.StartsWith("RESPONSE:"))
                    {
                        var parts = response.Split(':');
                        // Format: RESPONSE:<servePort>:<fileHash>:<hmacSignature>
                        if (parts.Length >= 4 && int.TryParse(parts[1], out var servePort) && parts[2] == hash)
                        {
                            var respSig = parts[3];
                            if (!VerifyHmacSignature($"{servePort}:{parts[2]}", respSig))
                            {
                                _logger.LogWarning("P2P response rejected: invalid HMAC signature from {endpoint}", targetEndpoint);
                                continue;
                            }

                            _logger.LogInformation("P2P response received from peer {ip}:{port} for file hash {hash}!", targetEndpoint.Address, servePort, hash);

                            using var tcpClient = new TcpClient();
                            await tcpClient.ConnectAsync(targetEndpoint.Address, servePort, cancellationToken);
                            using var stream = tcpClient.GetStream();
                            using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                            await stream.CopyToAsync(fileStream, cancellationToken);

                            _logger.LogInformation("P2P cache download completed successfully for file hash {hash}!", hash);
                            await StoreInCache(fileUrl, destinationPath);
                            return destinationPath;
                        }
                        else if (parts.Length == 3 && int.TryParse(parts[1], out var legacyPort) && parts[2] == hash)
                        {
                            _logger.LogInformation("P2P response (legacy) received from peer {ip}:{port} for file hash {hash}!", targetEndpoint.Address, legacyPort, hash);

                            using var tcpClient = new TcpClient();
                            await tcpClient.ConnectAsync(targetEndpoint.Address, legacyPort, cancellationToken);
                            using var stream = tcpClient.GetStream();
                            using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                            await stream.CopyToAsync(fileStream, cancellationToken);

                            _logger.LogInformation("P2P cache download completed successfully for file hash {hash}!", hash);
                            await StoreInCache(fileUrl, destinationPath);
                            return destinationPath;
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

    private static string ComputeHmacSignature(string data)
    {
        var secret = Encoding.UTF8.GetBytes("Zepwire_P2P_Cache_SecretKey_v1");
        using var hmac = new System.Security.Cryptography.HMACSHA256(secret);
        var bytes = Encoding.UTF8.GetBytes(data);
        var hashBytes = hmac.ComputeHash(bytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static bool VerifyHmacSignature(string data, string signature)
    {
        var expected = ComputeHmacSignature(data);
        return string.Equals(expected, signature, StringComparison.OrdinalIgnoreCase);
    }

    public async Task StoreInCache(string fileUrl, string sourcePath)
    {
        try
        {
            var hash = GetStringHash(fileUrl);
            var cacheFilePath = Path.Combine(_cacheDir, hash);
            if (!File.Exists(cacheFilePath))
            {
                using var sourceStream = File.OpenRead(sourcePath);
                using var destStream = File.Create(cacheFilePath);
                await sourceStream.CopyToAsync(destStream);
                _logger.LogInformation("Stored file {path} in P2P cache under hash {hash}.", sourcePath, hash);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Failed to store file in P2P cache: {message}.", ex.Message);
        }
    }

    private static string GetStringHash(string input)
    {
        var inputBytes = Encoding.UTF8.GetBytes(input);
        var hashBytes = SHA256.HashData(inputBytes);
        var sb = new StringBuilder();
        foreach (var b in hashBytes)
        {
            sb.Append(b.ToString("x2"));
        }
        return sb.ToString();
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _udpListener?.Dispose();
        return base.StopAsync(cancellationToken);
    }
}
