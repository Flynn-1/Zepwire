using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Zepwire.Server.Models;

namespace Zepwire.Server.Services;

/// <summary>
/// Service responsible for securely encrypting, storing, and decrypting remote control session recordings.
/// </summary>
public interface ISessionRecordingSink
{
    Task SinkWebmStream(
        IAsyncEnumerable<byte[]> webmStream,
        RemoteControlSession session);

    Stream GetDecryptedStream(string fullPath, string orgId);
    string GetOrgRecordingsDirectory(string orgId);
}

public class SessionRecordingSink : ISessionRecordingSink
{
    private readonly ILogger<SessionRecordingSink> _logger;
    private static readonly byte[] MasterSalt = Encoding.UTF8.GetBytes("Zepwire-Recording-Encryption-Master-Salt-v1");

    public SessionRecordingSink(ILogger<SessionRecordingSink> logger)
    {
        _logger = logger;
    }

    public static string RecordingsDirectory
    {
        get
        {
            return Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "AppData",
                "recordings");
        }
    }

    public string GetOrgRecordingsDirectory(string orgId)
    {
        var safeOrg = SanitizeFileName(!string.IsNullOrWhiteSpace(orgId) ? orgId : "default");
        return Path.Combine(RecordingsDirectory, safeOrg);
    }

    public async Task SinkWebmStream(IAsyncEnumerable<byte[]> webmStream, RemoteControlSession session)
    {
        try
        {
            var orgId = !string.IsNullOrWhiteSpace(session.OrganizationId) ? session.OrganizationId : "default";
            var orgDir = GetOrgRecordingsDirectory(orgId);
            var dateFolder = $"{DateTime.Now:yyyy-MM-dd}";
            var targetDir = Path.Combine(orgDir, dateFolder);
            _ = Directory.CreateDirectory(targetDir);

            // Format: {yyyy-MM-dd_HH-mm-ss}_{HostnameOrSerial}_{TechnicianName}.webm.enc
            var timeStamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            var deviceIdentifier = !string.IsNullOrWhiteSpace(session.MachineName)
                ? session.MachineName
                : (!string.IsNullOrWhiteSpace(session.SerialNumber) ? session.SerialNumber : (!string.IsNullOrWhiteSpace(session.DeviceId) ? session.DeviceId : "UnknownDevice"));
            
            var technician = !string.IsNullOrWhiteSpace(session.RequesterUserName)
                ? session.RequesterUserName
                : (!string.IsNullOrWhiteSpace(session.RequesterName) ? session.RequesterName : "Technician");

            var safeDevice = SanitizeFileName(deviceIdentifier);
            var safeTechnician = SanitizeFileName(technician);
            var fileName = $"{timeStamp}_{safeDevice}_{safeTechnician}.webm.enc";
            var filePath = Path.Combine(targetDir, fileName);

            // Derive organization-scoped AES-256 key
            var key = DeriveOrgKey(orgId);

            // Generate cryptographically secure random 16-byte IV
            var iv = RandomNumberGenerator.GetBytes(16);

            await using var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            // Write 16-byte IV at file header
            await fileStream.WriteAsync(iv.AsMemory(0, iv.Length));

            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            await using (var cryptoStream = new CryptoStream(fileStream, aes.CreateEncryptor(), CryptoStreamMode.Write, leaveOpen: false))
            {
                await foreach (var chunk in webmStream)
                {
                    if (chunk != null && chunk.Length > 0)
                    {
                        await cryptoStream.WriteAsync(chunk.AsMemory(0, chunk.Length));
                    }
                }
                await cryptoStream.FlushFinalBlockAsync();
            }

            _logger.LogInformation("Successfully saved encrypted session recording: {fileName} for org {orgId}", fileName, orgId);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Session recording stream ended for session {sessionId}.", session?.UnattendedSessionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while sinking and encrypting webm stream for session {sessionId}.", session?.UnattendedSessionId);
        }
    }

    public Stream GetDecryptedStream(string fullPath, string orgId)
    {
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Recording file not found.", fullPath);
        }

        // If file is legacy unencrypted .webm (not .webm.enc), open raw
        if (fullPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            return new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        }

        var key = DeriveOrgKey(orgId);
        var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);

        try
        {
            // Read 16-byte IV from header
            var iv = new byte[16];
            int read = fileStream.Read(iv, 0, 16);
            if (read < 16)
            {
                fileStream.Dispose();
                throw new InvalidDataException("Invalid encrypted recording file header.");
            }

            var aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            // CryptoStream with CryptoStreamMode.Read allows streaming playback without reading entire file into memory
            return new CryptoStream(fileStream, aes.CreateDecryptor(), CryptoStreamMode.Read, leaveOpen: false);
        }
        catch
        {
            fileStream.Dispose();
            throw;
        }
    }

    private static byte[] DeriveOrgKey(string orgId)
    {
        var rawKeyBytes = Encoding.UTF8.GetBytes($"Zepwire-Org-Recording-AES256-Secret-{orgId}");
        using var hmac = new HMACSHA256(MasterSalt);
        return hmac.ComputeHash(rawKeyBytes); // 32 bytes (256-bit AES key)
    }

    private static string SanitizeFileName(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "Unknown";
        var invalid = new string(Path.GetInvalidFileNameChars()) + new string(Path.GetInvalidPathChars());
        var sanitized = Regex.Replace(input, "[" + Regex.Escape(invalid) + "]", "_");
        return sanitized.Trim();
    }
}
