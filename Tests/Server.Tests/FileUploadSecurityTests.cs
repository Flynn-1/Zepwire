using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Server.Services;

namespace Zepwire.Server.Tests;

[TestClass]
public class FileUploadSecurityTests
{
    [TestMethod]
    public void SanitizePathSegment_ShouldStripTraversalAndInvalidCharacters()
    {
        Assert.AreEqual("etc", FileUploadSecurity.SanitizePathSegment("../../etc"));
        Assert.AreEqual("System32", FileUploadSecurity.SanitizePathSegment(@"..\..\Windows\System32"));
        Assert.AreEqual("global", FileUploadSecurity.SanitizePathSegment(null));
        Assert.AreEqual("global", FileUploadSecurity.SanitizePathSegment("   "));
        Assert.AreEqual("tenant-org_123", FileUploadSecurity.SanitizePathSegment("tenant-org_123"));
        Assert.AreEqual("evil", FileUploadSecurity.SanitizePathSegment("org/123/evil"));
    }

    [TestMethod]
    public void ValidateInstallerSignature_ShouldVerifyPeExecutable()
    {
        // Valid MZ header
        using var validExe = new MemoryStream(new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validExe, ".exe"));

        // Fake exe (plain text)
        using var fakeExe = new MemoryStream(Encoding.UTF8.GetBytes("echo hello world"));
        Assert.IsFalse(FileUploadSecurity.ValidateInstallerSignature(fakeExe, ".exe"));
    }

    [TestMethod]
    public void ValidateInstallerSignature_ShouldVerifyZipArchive()
    {
        // Valid PKZIP header: PK\x03\x04
        using var validZip = new MemoryStream(new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validZip, ".zip"));

        // Invalid zip
        using var invalidZip = new MemoryStream(new byte[] { 0x00, 0x00, 0x00, 0x00 });
        Assert.IsFalse(FileUploadSecurity.ValidateInstallerSignature(invalidZip, ".zip"));
    }

    [TestMethod]
    public void ValidateInstallerSignature_ShouldVerifyGzip()
    {
        // Valid gzip: 0x1F, 0x8B
        using var validGz = new MemoryStream(new byte[] { 0x1F, 0x8B, 0x08, 0x00 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validGz, ".gz"));
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validGz, ".tar.gz"));

        // Invalid gzip
        using var invalidGz = new MemoryStream(new byte[] { 0x1F, 0x00, 0x00, 0x00 });
        Assert.IsFalse(FileUploadSecurity.ValidateInstallerSignature(invalidGz, ".gz"));
    }

    [TestMethod]
    public void ValidateInstallerSignature_ShouldVerifyMsiCompoundFile()
    {
        // OLE Compound header: D0 CF 11 E0 A1 B1 1A E1
        using var validMsi = new MemoryStream(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validMsi, ".msi"));

        // Fake msi
        using var fakeMsi = new MemoryStream(Encoding.UTF8.GetBytes("fake installer"));
        Assert.IsFalse(FileUploadSecurity.ValidateInstallerSignature(fakeMsi, ".msi"));
    }

    [TestMethod]
    public void ValidateImageSignature_ShouldVerifyPngAndJpeg()
    {
        // PNG header: 89 50 4E 47
        using var png = new MemoryStream(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        Assert.IsTrue(FileUploadSecurity.ValidateImageSignature(png, ".png"));

        // JPEG header: FF D8 FF
        using var jpeg = new MemoryStream(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 });
        Assert.IsTrue(FileUploadSecurity.ValidateImageSignature(jpeg, ".jpg"));

        // Fake image containing script
        using var fakeImage = new MemoryStream(Encoding.UTF8.GetBytes("<script>alert('xss')</script>"));
        Assert.IsFalse(FileUploadSecurity.ValidateImageSignature(fakeImage, ".png"));
    }
}
