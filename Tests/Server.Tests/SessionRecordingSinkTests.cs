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

// Legacy v1 recordings (AES-CBC, key derived from the public org ID with
// a fixed salt, no MAC) are no longer supported: the legacy decryption /
// migration path was removed entirely. Only v2 (master-secret-derived
// AES-GCM) recordings can be written and played back.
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
        try { Directory.Delete(Path.Combine(SessionRecordingSink.RecordingsDirectory, "org-test-legacy"), recursive: true); } catch { }
    }

    private static SessionRecordingSink CreateSink()
    {
        var dp = DataProtectionProvider.Create("Zepwire.RecordingTests");
        var secretProtection = new SecretProtectionService(dp);
        return new SessionRecordingSink(Mock.Of<ILogger<SessionRecordingSink>>(), secretProtection);
    }

    private string WriteNonV2File(byte[] contents)
    {
        // Write inside the recordings directory (production layout) so the
        // path-containment check in GetDecryptedStream passes and the
        // legacy-format refusal is what gets exercised.
        var dir = Path.Combine(SessionRecordingSink.RecordingsDirectory, "org-test-legacy");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "legacy.webm.enc");
        File.WriteAllBytes(path, contents);
        return path;
    }

    private static async System.Collections.Generic.IAsyncEnumerable<byte[]> StreamOf(byte[] payload)
    {
        await Task.Yield();
        yield return payload;
    }

    private async Task<string> SinkV2Recording(SessionRecordingSink sink, string orgId, byte[] plaintext)
    {
        var orgDir = sink.GetOrgRecordingsDirectory(orgId);
        if (Directory.Exists(orgDir))
        {
            Directory.Delete(orgDir, recursive: true);
        }

        var session = new Zepwire.Server.Models.RemoteControlSession
        {
            OrganizationId = orgId,
            MachineName = "test-device",
            RequesterUserName = "tester",
            UnattendedSessionId = Guid.NewGuid(),
        };
        await sink.SinkWebmStream(StreamOf(plaintext), session);

        var files = Directory.GetFiles(orgDir, "*.webm.enc", SearchOption.AllDirectories);
        Assert.AreEqual(1, files.Length, "Expected exactly one v2 recording file to be written.");
        return files[0];
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    [TestMethod]
    public void Classify_PlainWebm_IsPlayableByExtension()
    {
        var path = Path.Combine(_tempDir, "plain.webm");
        File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(64));

        Assert.AreEqual(RecordingFormat.PlainWebm, SessionRecordingSink.ClassifyRecordingFile(path));
    }

    [TestMethod]
    public async Task Classify_V2File_IsV2()
    {
        var sink = CreateSink();
        var path = await SinkV2Recording(sink, "org-classify", Encoding.UTF8.GetBytes("payload"));

        Assert.AreEqual(RecordingFormat.V2, SessionRecordingSink.ClassifyRecordingFile(path));
    }

    [TestMethod]
    public void Classify_LegacyEncWithoutMagic_IsLegacyOrUnknown()
    {
        var path = WriteNonV2File(RandomNumberGenerator.GetBytes(64));

        Assert.AreEqual(RecordingFormat.LegacyOrUnknown, SessionRecordingSink.ClassifyRecordingFile(path));
    }

    [TestMethod]
    public void Classify_ShortEncFile_IsLegacyOrUnknown()
    {
        var path = WriteNonV2File(new byte[] { 1, 2, 3 });

        Assert.AreEqual(RecordingFormat.LegacyOrUnknown, SessionRecordingSink.ClassifyRecordingFile(path));
    }

    [TestMethod]
    public void Classify_MissingFile_IsLegacyOrUnknown()
    {
        var path = Path.Combine(_tempDir, "missing.webm.enc");

        Assert.AreEqual(RecordingFormat.LegacyOrUnknown, SessionRecordingSink.ClassifyRecordingFile(path));
    }

    [TestMethod]
    public void GetDecryptedStream_PathOutsideRecordingsDirectory_IsRefused()
    {
        var sink = CreateSink();
        // A traversal path escaping the recordings directory must be
        // refused (defense in depth against path traversal).
        var traversalPath = Path.Combine(
            SessionRecordingSink.RecordingsDirectory, "org-1", "..", "..", "outside.webm");

        Assert.ThrowsExactly<InvalidDataException>(() => sink.GetDecryptedStream(traversalPath, "org-test-11"));
    }

    [TestMethod]
    public void LegacyRecording_IsRefused()
    {
        var sink = CreateSink();
        var orgId = "org-test-11";
        // A non-v2 file (e.g. a legacy v1 recording) must be refused outright;
        // there is no legacy CBC decryption/migration path anymore.
        var path = WriteNonV2File(RandomNumberGenerator.GetBytes(64));

        Assert.ThrowsExactly<InvalidDataException>(() => sink.GetDecryptedStream(path, orgId));
    }

    [TestMethod]
    public async Task V2Recording_RoundTrips()
    {
        var sink = CreateSink();
        var orgId = "org-test-11";
        var plaintext = Encoding.UTF8.GetBytes("fake-webm-payload-for-recording-test-0123456789");
        var path = await SinkV2Recording(sink, orgId, plaintext);

        using var stream = sink.GetDecryptedStream(path, orgId);
        var roundTripped = ReadAll(stream);
        CollectionAssert.AreEqual(plaintext, roundTripped);
    }

    [TestMethod]
    public async Task V2Recording_WrongOrg_DoesNotProduceValidPlayback()
    {
        var sink = CreateSink();
        var plaintext = Encoding.UTF8.GetBytes("payload-bound-to-org-a-recording");
        var path = await SinkV2Recording(sink, "org-a", plaintext);

        // Playback as org-b: the v2 key differs, so GCM authentication must
        // fail rather than return plaintext.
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
