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
            int uidOffset = 16;
            try
            {
                res = stat64("/dev/console", buf);
            }
            catch (EntryPointNotFoundException)
            {
                res = stat_standard("/dev/console", buf);
                if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
                {
                    uidOffset = 12;
                }
            }

            if (res == 0)
            {
                uint uid = BitConverter.ToUInt32(buf, uidOffset);
                return uid < 500;
            }
        }
        catch { }

        return false;
    }
}

