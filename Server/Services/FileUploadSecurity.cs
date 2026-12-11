using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Zepwire.Server.Services;

public static class FileUploadSecurity
{
    public static string SanitizePathSegment(string? segment, string fallback = "global")
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            return fallback;
        }

        // Discard any directory separators and prefixes across both Windows and Unix conventions
        var normalized = segment.Trim().Replace('\\', '/').TrimEnd('/');
        var lastSlash = normalized.LastIndexOf('/');
        var name = lastSlash >= 0 ? normalized.Substring(lastSlash + 1) : normalized;

        // Strip any remaining characters that are not alphanumeric, hyphen, or underscore
        var cleaned = Regex.Replace(name, @"[^a-zA-Z0-9_\-]", "");
        return string.IsNullOrEmpty(cleaned) ? fallback : cleaned;
    }

    public static bool ValidateInstallerSignature(Stream stream, string extension)
    {
        if (stream == null || !stream.CanRead)
        {
            return false;
        }

        var ext = extension.ToLowerInvariant();
        var buffer = new byte[16];
        var originalPosition = stream.CanSeek ? stream.Position : 0;

        try
        {
            var bytesRead = stream.Read(buffer, 0, buffer.Length);
            if (bytesRead < 2)
            {
                return false;
            }

            switch (ext)
            {
                case ".exe":
                    // DOS MZ header: 'M' (0x4D), 'Z' (0x5A)
                    return buffer[0] == 0x4D && buffer[1] == 0x5A;

                case ".msi":
                    // OLE Compound File header: D0 CF 11 E0 A1 B1 1A E1
                    if (bytesRead >= 8)
                    {
                        return buffer[0] == 0xD0 && buffer[1] == 0xCF &&
                               buffer[2] == 0x11 && buffer[3] == 0xE0 &&
                               buffer[4] == 0xA1 && buffer[5] == 0xB1 &&
                               buffer[6] == 0x1A && buffer[7] == 0xE1;
                    }
                    return false;

                case ".zip":
                    // PKZIP headers: 'P' 'K' (0x50, 0x4B) followed by 0x03 0x04 or 0x05 0x06 or 0x07 0x08
                    return buffer[0] == 0x50 && buffer[1] == 0x4B &&
                           (buffer[2] == 0x03 || buffer[2] == 0x05 || buffer[2] == 0x07);

                case ".gz":
                case ".tar.gz":
                    // GZIP header: 0x1F, 0x8B
                    return buffer[0] == 0x1F && buffer[1] == 0x8B;

                case ".xz":
                case ".tar.xz":
                    // XZ header: FD 37 7A 58 5A 00
                    if (bytesRead >= 6)
                    {
                        return buffer[0] == 0xFD && buffer[1] == 0x37 && buffer[2] == 0x7A &&
                               buffer[3] == 0x58 && buffer[4] == 0x5A && buffer[5] == 0x00;
                    }
                    return false;

                case ".appimage":
                    // Linux ELF executable header: 0x7F 'E' 'L' 'F'
                    if (bytesRead >= 4)
                    {
                        return buffer[0] == 0x7F && buffer[1] == 0x45 && buffer[2] == 0x4C && buffer[3] == 0x46;
                    }
                    return false;

                case ".deb":
                    // Debian binary package is an ar archive starting with '!<arch>\n'
                    if (bytesRead >= 8)
                    {
                        return buffer[0] == 0x21 && buffer[1] == 0x3C && buffer[2] == 0x61 && buffer[3] == 0x72 &&
                               buffer[4] == 0x63 && buffer[5] == 0x68 && buffer[6] == 0x3E && buffer[7] == 0x0A;
                    }
                    return false;

                case ".rpm":
                    // RPM header: 0xED, 0xAB, 0xEE, 0xDB
                    if (bytesRead >= 4)
                    {
                        return buffer[0] == 0xED && buffer[1] == 0xAB && buffer[2] == 0xEE && buffer[3] == 0xDB;
                    }
                    return false;

                case ".pkg":
                    // macOS XAR archive: magic bytes 'xar!' (0x78 0x61 0x72 0x21)
                    if (bytesRead >= 4)
                    {
                        return buffer[0] == 0x78 && buffer[1] == 0x61 &&
                               buffer[2] == 0x72 && buffer[3] == 0x21;
                    }
                    return false;

                case ".dmg":
                    // Apple Disk Image (UDIF): 'koly' trailer at the last 512 bytes.
                    // Validating the trailer requires seekable stream + reading end-of-file.
                    // Minimum check: file must be non-empty and first bytes must not be plain text.
                    // Full koly-trailer validation is performed in DmgHasKolyTrailer() if stream is seekable.
                    if (bytesRead < 4) return false;
                    return DmgHasValidSignature(stream, buffer, bytesRead, originalPosition);

                case ".sh":
                    // Shell scripts must not contain binary null bytes
                    for (int i = 0; i < bytesRead; i++)
                    {
                        if (buffer[i] == 0x00) return false;
                    }
                    return true;

                default:
                    return true;
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    /// <summary>
    /// Validates a .dmg file by checking for the Apple UDIF 'koly' trailer
    /// at the end of the file when the stream is seekable, or by verifying
    /// the file is non-empty and binary when not seekable.
    /// </summary>
    private static bool DmgHasValidSignature(Stream stream, byte[] headerBuffer, int bytesRead, long originalPosition)
    {
        if (stream.CanSeek && stream.Length >= 512)
        {
            try
            {
                // UDIF koly trailer: last 512 bytes start with 'koly' (0x6B 0x6F 0x6C 0x79)
                stream.Seek(-512, SeekOrigin.End);
                var trailer = new byte[4];
                stream.ReadExactly(trailer, 0, 4);
                return trailer[0] == 0x6B && trailer[1] == 0x6F &&
                       trailer[2] == 0x6C && trailer[3] == 0x79;
            }
            catch (EndOfStreamException)
            {
                return false;
            }
            finally
            {
                stream.Position = originalPosition;
            }
        }

        // Non-seekable: ensure file is not plain text (must have at least one byte > 0x7E)
        for (int i = 0; i < bytesRead; i++)
        {
            if (headerBuffer[i] > 0x7E) return true;
        }
        return false;
    }

    public static bool ValidateImageSignature(Stream stream, string extension)
    {
        if (stream == null || !stream.CanRead)
        {
            return false;
        }

        var ext = extension.ToLowerInvariant();
        var buffer = new byte[16];
        var originalPosition = stream.CanSeek ? stream.Position : 0;

        try
        {
            var bytesRead = stream.Read(buffer, 0, buffer.Length);
            if (bytesRead < 4)
            {
                return false;
            }

            // PNG: 0x89, 'P', 'N', 'G'
            if (buffer[0] == 0x89 && buffer[1] == 0x50 && buffer[2] == 0x4E && buffer[3] == 0x47)
            {
                return true;
            }

            // JPEG: 0xFF, 0xD8, 0xFF
            if (buffer[0] == 0xFF && buffer[1] == 0xD8 && buffer[2] == 0xFF)
            {
                return true;
            }

            // ICO: 0x00, 0x00, 0x01, 0x00
            if (buffer[0] == 0x00 && buffer[1] == 0x00 && buffer[2] == 0x01 && buffer[3] == 0x00)
            {
                return true;
            }

            // GIF: 'G', 'I', 'F', '8'
            if (buffer[0] == 0x47 && buffer[1] == 0x49 && buffer[2] == 0x46 && buffer[3] == 0x38)
            {
                return true;
            }

            // WEBP: RIFF....WEBP
            if (bytesRead >= 12 && buffer[0] == 0x52 && buffer[1] == 0x49 && buffer[2] == 0x46 && buffer[3] == 0x46 &&
                buffer[8] == 0x57 && buffer[9] == 0x45 && buffer[10] == 0x42 && buffer[11] == 0x50)
            {
                return true;
            }

            // SVG is intentionally REJECTED: SVG files can embed <script> tags and
            // onload/onerror event handlers that execute JavaScript when rendered in a browser,
            // causing stored XSS. Only raster image formats (PNG, JPEG, ICO, GIF, WEBP) are accepted.
            // If SVG support is needed in the future, all SVG content must be passed through
            // a dedicated SVG sanitiser (e.g. strip all <script>, event handlers, and <use> hrefs)
            // before storage — a simple '<svg' check is NOT sufficient.
            if (ext == ".svg")
            {
                return false;
            }

            return false;
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }
}
