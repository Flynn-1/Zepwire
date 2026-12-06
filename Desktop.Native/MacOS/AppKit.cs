using System;
using System.Runtime.InteropServices;

namespace Zepwire.Desktop.Native.MacOS;

public enum NSApplicationActivationPolicy : int
{
    Regular = 0,    // Standard app with Dock icon and menu bar
    Accessory = 1,  // Status item / tray app, runs in background without Dock icon
    Prohibited = 2  // Headless background process without GUI
}

public static class AppKit
{
    private const string ObjCLib = "/usr/lib/libobjc.dylib";

    [DllImport(ObjCLib)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjCLib)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr msgSend(IntPtr receiver, IntPtr selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern bool msgSend_bool(IntPtr receiver, IntPtr selector, nint arg);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern void msgSend_void_bool(IntPtr receiver, IntPtr selector, bool arg);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr msgSend_ptr(IntPtr receiver, IntPtr selector, IntPtr arg);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr msgSend_ptr_nint(IntPtr receiver, IntPtr selector, IntPtr arg1, nint arg2);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern nint msgSend_nint(IntPtr receiver, IntPtr selector);

    /// <summary>
    /// Sets the macOS process display name (used by menu bar next to Apple logo).
    /// </summary>
    public static void SetProcessName(string name)
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrEmpty(name)) return;

        try
        {
            var processInfoClass = objc_getClass("NSProcessInfo");
            if (processInfoClass == IntPtr.Zero) return;

            var processInfoSel = sel_registerName("processInfo");
            var processInfo = msgSend(processInfoClass, processInfoSel);
            if (processInfo == IntPtr.Zero) return;

            var nsStringClass = objc_getClass("NSString");
            var stringWithUtf8Sel = sel_registerName("stringWithUTF8String:");
            var strPtr = Marshal.StringToHGlobalAnsi(name);
            var nsStr = msgSend_ptr(nsStringClass, stringWithUtf8Sel, strPtr);

            var setProcessNameSel = sel_registerName("setProcessName:");
            msgSend_ptr(processInfo, setProcessNameSel, nsStr);
            Marshal.FreeHGlobal(strPtr);
        }
        catch { }
    }

    /// <summary>
    /// Updates the running macOS application Dock / Cmd+Tab icon from raw image bytes (PNG/JPEG/ICO).
    /// </summary>
    public static void SetApplicationIconImage(byte[]? iconBytes)
    {
        if (!OperatingSystem.IsMacOS() || iconBytes is not { Length: > 0 }) return;

        IntPtr pinned = IntPtr.Zero;
        try
        {
            var nsDataClass = objc_getClass("NSData");
            var nsImageClass = objc_getClass("NSImage");
            var nsAppClass = objc_getClass("NSApplication");
            if (nsDataClass == IntPtr.Zero || nsImageClass == IntPtr.Zero || nsAppClass == IntPtr.Zero) return;

            pinned = Marshal.AllocHGlobal(iconBytes.Length);
            Marshal.Copy(iconBytes, 0, pinned, iconBytes.Length);

            var dataWithBytesSel = sel_registerName("dataWithBytes:length:");
            var nsData = msgSend_ptr_nint(nsDataClass, dataWithBytesSel, pinned, (nint)iconBytes.Length);
            if (nsData == IntPtr.Zero) return;

            var nsImageAlloc = msgSend(nsImageClass, sel_registerName("alloc"));
            var nsImage = msgSend_ptr(nsImageAlloc, sel_registerName("initWithData:"), nsData);
            if (nsImage == IntPtr.Zero) return;

            var nsApp = msgSend(nsAppClass, sel_registerName("sharedApplication"));
            if (nsApp != IntPtr.Zero)
            {
                msgSend_ptr(nsApp, sel_registerName("setApplicationIconImage:"), nsImage);
            }
        }
        catch { }
        finally
        {
            if (pinned != IntPtr.Zero) Marshal.FreeHGlobal(pinned);
        }
    }

    /// <summary>
    /// Sets the macOS application activation policy.
    /// Use <see cref="NSApplicationActivationPolicy.Accessory"/> to run strictly in the menu bar / tray without a Dock icon.
    /// Use <see cref="NSApplicationActivationPolicy.Regular"/> when a UI window is shown so the app appears in the Dock.
    /// </summary>
    public static bool SetActivationPolicy(NSApplicationActivationPolicy policy)
    {
        if (!OperatingSystem.IsMacOS()) return false;

        try
        {
            var nsAppClass = objc_getClass("NSApplication");
            if (nsAppClass == IntPtr.Zero) return false;

            var sharedAppSel = sel_registerName("sharedApplication");
            var nsApp = msgSend(nsAppClass, sharedAppSel);
            if (nsApp == IntPtr.Zero) return false;

            var setPolicySel = sel_registerName("setActivationPolicy:");
            return msgSend_bool(nsApp, setPolicySel, (nint)policy);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Brings the application to the foreground and makes its window key.
    /// </summary>
    public static void ActivateApp(bool ignoringOtherApps = true)
    {
        if (!OperatingSystem.IsMacOS()) return;

        try
        {
            var nsAppClass = objc_getClass("NSApplication");
            if (nsAppClass == IntPtr.Zero) return;

            var sharedAppSel = sel_registerName("sharedApplication");
            var nsApp = msgSend(nsAppClass, sharedAppSel);
            if (nsApp == IntPtr.Zero) return;

            var activateSel = sel_registerName("activateIgnoringOtherApps:");
            msgSend_void_bool(nsApp, activateSel, ignoringOtherApps);
        }
        catch { }
    }

    /// <summary>
    /// Gets the current changeCount of the general pasteboard.
    /// Polling this integer does NOT request pasteboard data via Mach IPC,
    /// completely preventing NSPasteboard console log spam and IPC overhead.
    /// </summary>
    public static nint GetPasteboardChangeCount()
    {
        if (!OperatingSystem.IsMacOS()) return -1;

        try
        {
            var pboardClass = objc_getClass("NSPasteboard");
            if (pboardClass == IntPtr.Zero) return -1;

            var generalPasteboardSel = sel_registerName("generalPasteboard");
            var pboard = msgSend(pboardClass, generalPasteboardSel);
            if (pboard == IntPtr.Zero) return -1;

            var changeCountSel = sel_registerName("changeCount");
            return msgSend_nint(pboard, changeCountSel);
        }
        catch
        {
            return -1;
        }
    }
}

