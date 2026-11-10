using System;
using System.Runtime.InteropServices;

namespace Zepwire.Desktop.Native.MacOS;

public enum CGEventType : uint
{
    Null = 0,
    LeftMouseDown = 1,
    LeftMouseUp = 2,
    RightMouseDown = 3,
    RightMouseUp = 4,
    MouseMoved = 5,
    LeftMouseDragged = 6,
    RightMouseDragged = 7,
    KeyDown = 10,
    KeyUp = 11,
    FlagsChanged = 12,
    ScrollWheel = 22,
    OtherMouseDown = 25,
    OtherMouseUp = 26,
    OtherMouseDragged = 27,
    AnyInputEventType = uint.MaxValue,
}

public enum CGMouseButton : uint
{
    Left = 0,
    Right = 1,
    Center = 2,
}

public enum CGScrollEventUnit : uint
{
    Pixel = 0,
    Line = 1,
}

public enum CGEventSourceStateID : int
{
    Private = -1,
    CombinedSessionState = 0,
    HIDSystemState = 1,
}

public enum CGEventTapLocation : uint
{
    HIDEventTap = 0,
    SessionEventTap = 1,
    AnnotatedSessionEventTap = 2,
}

public enum CGEventTapPlacement : uint
{
    HeadInsertEventTap = 0,
    TailAppendEventTap = 1,
}

public enum CGEventTapOptions : uint
{
    Default = 0x00000000,
    ListenOnly = 0x00000001,
}

public delegate IntPtr CGEventTapCallBack(IntPtr proxy, CGEventType type, IntPtr @event, IntPtr refcon);


[Flags]
public enum CGEventFlags : ulong
{
    None = 0,
    NonCoalesced = 0x00000100,
    AlphaShift = 0x00010000, // Caps Lock
    Shift = 0x00020000,
    Control = 0x00040000,
    Alternate = 0x00080000, // Option / Alt
    Command = 0x00100000,
    NumericPad = 0x00200000,
    Help = 0x00400000,
    SecondaryFn = 0x00800000,
}

[StructLayout(LayoutKind.Sequential)]
public struct CGPoint
{
    public double X;
    public double Y;

    public CGPoint(double x, double y)
    {
        X = x;
        Y = y;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct CGSize
{
    public double Width;
    public double Height;

    public CGSize(double width, double height)
    {
        Width = width;
        Height = height;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct CGRect
{
    public CGPoint Origin;
    public CGSize Size;

    public CGRect(double x, double y, double width, double height)
    {
        Origin = new CGPoint(x, y);
        Size = new CGSize(width, height);
    }
}

public static class CoreGraphics
{
    private const string CoreGraphicsLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string AppServicesLib = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventSourceCreate(CGEventSourceStateID sourceState);

    [DllImport(CoreGraphicsLib)]
    public static extern int CGPostMouseEvent(
        CGPoint mouseCursorPosition,
        bool updateMouseCursorPosition,
        uint buttonCount,
        bool mouseButton1Down,
        bool mouseButton2Down = false,
        bool mouseButton3Down = false);

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventCreateMouseEvent(
        IntPtr source,
        CGEventType mouseType,
        CGPoint mouseCursorPosition,
        CGMouseButton mouseButton);

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventCreateKeyboardEvent(
        IntPtr source,
        ushort virtualKey,
        bool keyDown);

    /// <summary>
    /// Sets the Unicode string payload for a keyboard event.
    /// <paramref name="stringLength"/> is the count of UTF-16 code units,
    /// NOT Unicode codepoints. Surrogate pairs (e.g. emoji) must be passed
    /// as a 2-char string with stringLength=2.
    /// IMPORTANT: Only attach a payload on KeyDown events. Setting Unicode on
    /// KeyUp causes Cocoa text clients to duplicate the character.
    /// </summary>
    [DllImport(CoreGraphicsLib)]
    public static extern void CGEventKeyboardSetUnicodeString(
        IntPtr @event,
        ulong stringLength,
        [MarshalAs(UnmanagedType.LPWStr)] string unicodeString);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGEventSetFlags(IntPtr @event, CGEventFlags flags);

    [DllImport(CoreGraphicsLib)]
    public static extern CGEventFlags CGEventGetFlags(IntPtr @event);

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventCreateScrollWheelEvent(
        IntPtr source,
        CGScrollEventUnit units,
        uint wheelCount,
        int wheel1);

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventCreateScrollWheelEvent2(
        IntPtr source,
        CGScrollEventUnit units,
        uint wheelCount,
        int wheel1,
        int wheel2,
        int wheel3);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGEventPost(CGEventTapLocation tap, IntPtr @event);

    [DllImport(CoreGraphicsLib)]
    public static extern uint CGMainDisplayID();

    [DllImport(CoreGraphicsLib)]
    public static extern CGRect CGDisplayBounds(uint display);

    [DllImport(CoreFoundationLib)]
    public static extern void CFRelease(IntPtr cf);

    public const int kCGMouseEventDeltaX = 4;
    public const int kCGMouseEventDeltaY = 5;
    public const int kCGEventSourceUnixProcessID = 41;
    public const uint kCGEventTapDisabledByTimeout = 0xFFFFFFFE;
    public const uint kCGEventTapDisabledByUserInput = 0xFFFFFFFF;

    [DllImport(CoreGraphicsLib)]
    public static extern int CGSetLocalEventsSuppressionInterval(double seconds);

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventTapCreate(
        CGEventTapLocation tap,
        CGEventTapPlacement place,
        CGEventTapOptions options,
        ulong eventsOfInterest,
        CGEventTapCallBack callback,
        IntPtr refcon);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGEventTapEnable(IntPtr tap, bool enable);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGEventSetType(IntPtr @event, CGEventType type);

    [DllImport(CoreGraphicsLib)]
    public static extern CGEventType CGEventGetType(IntPtr @event);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGEventSetIntegerValueField(IntPtr @event, int field, long value);

    [DllImport(CoreGraphicsLib)]
    public static extern long CGEventGetIntegerValueField(IntPtr @event, int field);

    [DllImport(CoreGraphicsLib)]
    public static extern IntPtr CGEventCreate(IntPtr source);

    [DllImport(CoreGraphicsLib)]
    public static extern CGPoint CGEventGetLocation(IntPtr @event);

    [DllImport(CoreGraphicsLib)]
    public static extern double CGEventSourceSecondsSinceLastEventType(CGEventSourceStateID sourceState, CGEventType eventType);

    [DllImport(AppServicesLib)]
    public static extern bool AXIsProcessTrusted();

    [DllImport(CoreFoundationLib)]
    public static extern IntPtr CFMachPortCreateRunLoopSource(IntPtr allocator, IntPtr machPort, nint order);

    [DllImport(CoreFoundationLib)]
    public static extern IntPtr CFRunLoopGetCurrent();

    [DllImport(CoreFoundationLib)]
    public static extern void CFRunLoopAddSource(IntPtr rl, IntPtr source, IntPtr mode);

    [DllImport(CoreFoundationLib)]
    public static extern void CFRunLoopRun();

    [DllImport(CoreFoundationLib)]
    public static extern void CFRunLoopStop(IntPtr rl);

    [DllImport(CoreFoundationLib)]
    public static extern IntPtr CFStringCreateWithCharacters(IntPtr alloc, [MarshalAs(UnmanagedType.LPWStr)] string chars, nint numChars);

    private static IntPtr _commonModes = IntPtr.Zero;
    public static IntPtr GetCommonRunLoopModes()
    {
        if (_commonModes == IntPtr.Zero)
        {
            const string str = "kCFRunLoopCommonModes";
            _commonModes = CFStringCreateWithCharacters(IntPtr.Zero, str, str.Length);
        }
        return _commonModes;
    }
}
