using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Zepwire.Server.Services;

namespace Zepwire.Server.Tests;

// F-11: legacy v1 recordings (AES-CBC, key derived from the public org ID with
// a fixed salt) must no longer be decryptable in place; they must be migrated
// to v2 (master-secret-derived AES-GCM) first.
[TestClass]
public class SessionRecordingSinkTests
{
    private string _tempDir = null!;

    [TestInitialize]
    public void Setup()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"zepwire_recording_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [TestCleanup]
    public void Cleanup()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    private static SessionRecordingSink CreateSink()
    {
        var dp = DataProtectionProvider.Create("Zepwire.RecordingTests");
        var secretProtection = new SecretProtectionService(dp);
        return new SessionRecordingSink(Mock.Of<ILogger<SessionRecordingSink>>(), secretProtection);
    }

    private static byte[] DeriveLegacyOrgKey(string orgId)
    {
        var salt = Encoding.UTF8.GetBytes("Zepwire-Recording-Encryption-Master-Salt-v1");
        var raw = Encoding.UTF8.GetBytes($"Zepwire-Org-Recording-AES256-Secret-{orgId}");
        using var hmac = new HMACSHA256(salt);
        return hmac.ComputeHash(raw);
    }

    private string WriteLegacyFile(string orgId, byte[] plaintext)
    {
        var path = Path.Combine(_tempDir, "legacy.webm.enc");
        var iv = RandomNumberGenerator.GetBytes(16);
        using var aes = Aes.Create();
        aes.Key = DeriveLegacyOrgKey(orgId);
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        fs.Write(iv, 0, iv.Length);
        using var crypto = new CryptoStream(fs, aes.CreateEncryptor(), CryptoStreamMode.Write);
        crypto.Write(plaintext, 0, plaintext.Length);
        crypto.FlushFinalBlock();
        return path;
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    [TestMethod]
    public async Task LegacyRecording_RefusedUntilMigrated_ThenPlaysAsV2()
    {
        var sink = CreateSink();
        var orgId = "org-test-11";
        var plaintext = Encoding.UTF8.GetBytes("fake-webm-payload-for-recording-migration-test-0123456789");
        var path = WriteLegacyFile(orgId, plaintext);

        // Legacy format must be refused in place.
        Assert.ThrowsException<InvalidDataException>(() => sink.GetDecryptedStream(path, orgId));

        // Migrate (twice: second call must be a no-op returning false).
        Assert.IsTrue(await sink.MigrateLegacyRecordingAsync(path, orgId));
        Assert.IsFalse(await sink.MigrateLegacyRecordingAsync(path, orgId));

        // Playback now returns the original plaintext via the v2 path.
        using var stream = sink.GetDecryptedStream(path, orgId);
        var roundTripped = ReadAll(stream);
        CollectionAssert.AreEqual(plaintext, roundTripped);
    }

    [TestMethod]
    public async Task MigrateLegacyRecording_WrongOrg_DoesNotProduceValidPlayback()
    {
        var sink = CreateSink();
        var plaintext = Encoding.UTF8.GetBytes("payload-bound-to-org-a-recording");
        var path = WriteLegacyFile("org-a", plaintext);

        // Migrate correctly under org-a, then attempt playback as org-b:
        // the v2 key differs, so GCM authentication must fail rather than
        // return plaintext.
        Assert.IsTrue(await sink.MigrateLegacyRecordingAsync(path, "org-a"));

        var threw = false;
        try
        {
            using var stream = sink.GetDecryptedStream(path, "org-b");
            ReadAll(stream);
        }
        catch (CryptographicException)
        {
            // Includes AuthenticationTagMismatchException (GCM tag failure).
            threw = true;
        }

        Assert.IsTrue(threw, "Playback under the wrong org must fail GCM authentication.");
    }
}
