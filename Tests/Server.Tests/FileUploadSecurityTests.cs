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

    [TestMethod]
    public void ValidateInstallerSignature_ShouldVerifyMacAndLinuxPackages()
    {
        // macOS .pkg (XAR header: 'xar!')
        using var validPkg = new MemoryStream(new byte[] { 0x78, 0x61, 0x72, 0x21, 0x00, 0x1C });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validPkg, ".pkg"));

        // macOS .dmg (UDIF 'koly' trailer at -512)
        var dmgBytes = new byte[1024];
        dmgBytes[1024 - 512 + 0] = 0x6B; // k
        dmgBytes[1024 - 512 + 1] = 0x6F; // o
        dmgBytes[1024 - 512 + 2] = 0x6C; // l
        dmgBytes[1024 - 512 + 3] = 0x79; // y
        using var validDmg = new MemoryStream(dmgBytes);
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validDmg, ".dmg"));

        // Linux .deb (!<arch>\n)
        using var validDeb = new MemoryStream(Encoding.ASCII.GetBytes("!<arch>\ndebian-binary"));
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validDeb, ".deb"));

        // Linux .rpm (ED AB EE DB)
        using var validRpm = new MemoryStream(new byte[] { 0xED, 0xAB, 0xEE, 0xDB, 0x03, 0x00 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validRpm, ".rpm"));

        // Linux .appimage (ELF header: 7F E L F)
        using var validAppImage = new MemoryStream(new byte[] { 0x7F, 0x45, 0x4C, 0x46, 0x02, 0x01 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validAppImage, ".appimage"));

        // Linux .tar.xz (FD 37 7A 58 5A 00)
        using var validXz = new MemoryStream(new byte[] { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 });
        Assert.IsTrue(FileUploadSecurity.ValidateInstallerSignature(validXz, ".tar.xz"));
    }
}
