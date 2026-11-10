using System;
using System.Runtime.InteropServices;

namespace Zepwire.Desktop.Native.MacOS;

public static class LibSystem
{
    private const string LibSystemPath = "/usr/lib/libSystem.B.dylib";

    [DllImport(LibSystemPath, EntryPoint = "stat$INODE64", SetLastError = true)]
    private static extern int stat64(string path, byte[] buf);

    [DllImport(LibSystemPath, EntryPoint = "stat", SetLastError = true)]
    private static extern int stat_standard(string path, byte[] buf);

    /// <summary>
    /// Performs an ultra-fast (~1-4 microsecond) POSIX stat query on /dev/console
    /// to determine if the macOS session is currently at the loginwindow/lockscreen
    /// without spawning expensive external processes (/usr/bin/stat).
    /// </summary>
    public static bool IsConsoleAtLoginWindow()
    {
        try
        {
            byte[] buf = new byte[256];
            int res;
            try
            {
                res = stat64("/dev/console", buf);
            }
            catch (EntryPointNotFoundException)
            {
                res = stat_standard("/dev/console", buf);
            }

            if (res == 0)
            {
                // In macOS 64-bit Darwin stat struct, st_uid is a 32-bit uint at offset 12.
                uint uid = BitConverter.ToUInt32(buf, 12);
                // When at loginwindow/lockscreen, /dev/console is owned by root (UID 0) or system accounts (UID < 500)
                return uid == 0 || uid < 500;
            }
        }
        catch { }

        return false;
    }
}

