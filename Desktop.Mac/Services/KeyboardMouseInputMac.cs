#if MACOS
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Zepwire.Desktop.Native.MacOS;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Enums;
using Zepwire.Desktop.Shared.Services;
using Microsoft.Extensions.Logging;

namespace Zepwire.Desktop.Mac.Services;

/// <summary>
/// High-performance, 100% native macOS input simulation using CoreGraphics C APIs.
/// Provides reliable keyboard, mouse, multi-click and scroll synchronization for
/// Windows-to-Mac remote control on both lockscreen/loginwindow and active user desktop sessions.
/// </summary>
public class KeyboardMouseInputMac : IKeyboardMouseInput, IDisposable
{
    private readonly ILogger<KeyboardMouseInputMac> _logger;
    private readonly object _stateLock = new();
    private readonly object _lifecycleLock = new();
    private bool _initialized;
    private bool _disposed;

    private IntPtr _eventSource = IntPtr.Zero;

    // Track mouse button held state for drag events
    private bool _leftMouseDown;
    private bool _rightMouseDown;
    private bool _middleMouseDown;
    private CGPoint? _lastMousePoint;

    // CoreGraphics kCGMouseEventClickState field. Values 1, 2 and 3 represent
    // single-, double- and triple-click respectively. Since the current shared
    // input contract does not carry an explicit click count, we infer it from
    // successive down/up pairs within the standard multi-click threshold.
    private const uint MouseEventClickStateField = 1;
    private const double MultiClickIntervalSeconds = 0.5;
    private const double MultiClickDistancePoints = 4.0;

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics",
        EntryPoint = "CGEventSetIntegerValueField",
        CallingConvention = CallingConvention.Cdecl)]
    private static extern void CGEventSetIntegerValueFieldNative(
        IntPtr eventRef, uint field, long value);

    private sealed class MouseClickTrackingState
    {
        public long LastUpTimestamp;
        public CGPoint LastUpPoint;
        public int LastClickCount;
        public int CurrentClickCount = 1;
        public CGPoint DownPoint;
        public bool IsButtonDown;
        public bool Dragged;
    }

    private readonly Dictionary<CGMouseButton, MouseClickTrackingState> _mouseClickTracking = new();

    // Track active modifier flags
    private CGEventFlags _currentFlags = CGEventFlags.None;
    private readonly ConcurrentDictionary<string, bool> _heldKeys = new(StringComparer.OrdinalIgnoreCase);

    // Passive local input monitor (zero-overhead arbitration)
    private readonly CancellationTokenSource _monitorCts = new();
    private Thread? _monitorThread;
    private IntPtr _eventTapPort = IntPtr.Zero;
    private IntPtr _runLoopSource = IntPtr.Zero;
    private IntPtr _monitorRunLoop = IntPtr.Zero;
    private long _lastLocalUserInputTimestamp = 0;
    private CGEventTapCallBack? _eventTapCallbackDelegate; // Pinned reference to prevent GC collection

    public bool RespectLocalUserForKeyboard { get; set; } = true;
    public bool IsBlockInputSupported => false;

    public KeyboardMouseInputMac(ILogger<KeyboardMouseInputMac> logger)
    {
        _logger = logger;
    }

    public void Init()
    {
        lock (_lifecycleLock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(KeyboardMouseInputMac));
            if (_initialized) return;
            _initialized = true;
        }

        _logger.LogInformation("Initializing native macOS input simulation (CoreGraphics).");

        try
        {
            // Disable macOS local event suppression interval (default 0.25s).
            // Setting this to 0 ensures macOS never suppresses local physical/VMware hardware mouse events.
            CoreGraphics.CGSetLocalEventsSuppressionInterval(0.0);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to set local events suppression interval.");
        }

        try
        {
            _eventSource = CoreGraphics.CGEventSourceCreate(CGEventSourceStateID.CombinedSessionState);
            if (_eventSource == IntPtr.Zero)
            {
                _eventSource = CoreGraphics.CGEventSourceCreate(CGEventSourceStateID.HIDSystemState);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to create CGEventSource; defaulting to system source.");
        }

        try
        {
            var isTrusted = CoreGraphics.AXIsProcessTrusted();
            if (!isTrusted)
            {
                _logger.LogWarning(
                    "Accessibility permission is NOT yet granted for Zepwire. " +
                    "Remote keyboard & mouse input will be blocked by macOS until granted in: " +
                    "System Settings → Privacy & Security → Accessibility.");
            }
            else
            {
                _logger.LogInformation("Accessibility permission confirmed — native input simulation ready.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not check AXIsProcessTrusted.");
        }

        // Start background passive event tap monitor for instant local user priority
        StartLocalInputMonitor();
    }

    private void StartLocalInputMonitor()
    {
        try
        {
            if (_monitorThread != null && _monitorThread.IsAlive) return;

            _monitorThread = new Thread(RunLocalInputMonitor)
            {
                Name = "Zepwire-LocalInputMonitor",
                IsBackground = true
            };
            _monitorThread.Start();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to start local input monitor thread.");
        }
    }

    private void RunLocalInputMonitor()
    {
        var cancellationToken = _monitorCts.Token;

        int instantExits = 0;
        const int maxInstantExits = 5;
        while (!cancellationToken.IsCancellationRequested)
        {
            var runStartUtc = DateTime.UtcNow;
            try
            {
                _eventTapCallbackDelegate = OnLocalInputEvent;

                // Monitor all physical hardware input types including KeyUp
                ulong mask = (1UL << (int)CGEventType.MouseMoved)
                           | (1UL << (int)CGEventType.LeftMouseDown)
                           | (1UL << (int)CGEventType.LeftMouseUp)
                           | (1UL << (int)CGEventType.RightMouseDown)
                           | (1UL << (int)CGEventType.RightMouseUp)
                           | (1UL << (int)CGEventType.LeftMouseDragged)
                           | (1UL << (int)CGEventType.RightMouseDragged)
                           | (1UL << (int)CGEventType.OtherMouseDown)
                           | (1UL << (int)CGEventType.OtherMouseUp)
                           | (1UL << (int)CGEventType.OtherMouseDragged)
                           | (1UL << (int)CGEventType.ScrollWheel)
                           | (1UL << (int)CGEventType.KeyDown)
                           | (1UL << (int)CGEventType.KeyUp);

                _eventTapPort = CoreGraphics.CGEventTapCreate(
                    CGEventTapLocation.SessionEventTap,
                    CGEventTapPlacement.HeadInsertEventTap,
                    CGEventTapOptions.ListenOnly,
                    mask,
                    _eventTapCallbackDelegate,
                    IntPtr.Zero);

                if (_eventTapPort == IntPtr.Zero)
                {
                    _logger.LogWarning("CGEventTapCreate returned NULL (Accessibility permission may be missing).");
                }
                else
                {
                    _runLoopSource = CoreGraphics.CFMachPortCreateRunLoopSource(IntPtr.Zero, _eventTapPort, 0);
                    _monitorRunLoop = CoreGraphics.CFRunLoopGetCurrent();
                    var mode = CoreGraphics.GetCommonRunLoopModes();
                    CoreGraphics.CFRunLoopAddSource(_monitorRunLoop, _runLoopSource, mode);
                    CoreGraphics.CGEventTapEnable(_eventTapPort, true);

                    _logger.LogInformation("Passive local input monitor started successfully.");
                    CoreGraphics.CFRunLoopRun();
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error in RunLocalInputMonitor.");
            }

            if (_runLoopSource != IntPtr.Zero)
            {
                CoreGraphics.CFRelease(_runLoopSource);
                _runLoopSource = IntPtr.Zero;
            }
            if (_eventTapPort != IntPtr.Zero)
            {
                CoreGraphics.CFRelease(_eventTapPort);
                _eventTapPort = IntPtr.Zero;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var ranMs = (DateTime.UtcNow - runStartUtc).TotalMilliseconds;
            if (ranMs < 1000)
            {
                instantExits++;
                if (instantExits >= maxInstantExits)
                {
                    _logger.LogWarning("Local input monitor run loop exited immediately {Count} times; disabling retry loop to avoid WindowServer churn.", instantExits);
                    break;
                }
            }
            else
            {
                instantExits = 0;
            }

            var backoffMs = instantExits switch
            {
                <= 1 => 200,
                2 => 1000,
                3 => 2500,
                _ => 5000
            };

            _logger.LogInformation("Local input monitor run loop exited. Restarting in {DelayMs}ms...", backoffMs);
            try
            {
                Thread.Sleep(backoffMs);
            }
            catch (ThreadInterruptedException)
            {
                break;
            }
        }
    }

    private IntPtr OnLocalInputEvent(IntPtr proxy, CGEventType type, IntPtr @event, IntPtr refcon)
    {
        // Auto-recover if event tap is disabled by macOS timeout
        if ((uint)type == CoreGraphics.kCGEventTapDisabledByTimeout ||
            (uint)type == CoreGraphics.kCGEventTapDisabledByUserInput)
        {
            if (_eventTapPort != IntPtr.Zero)
            {
                CoreGraphics.CGEventTapEnable(_eventTapPort, true);
            }
            return @event;
        }

        try
        {
            if (@event != IntPtr.Zero)
            {
                long pid = CoreGraphics.CGEventGetIntegerValueField(@event, CoreGraphics.kCGEventSourceUnixProcessID);
                // Physical user / VMware host tablet has PID 0 or WindowServer PID.
                // Remote events injected by Zepwire carry Environment.ProcessId.
                if (pid != Environment.ProcessId)
                {
                    Interlocked.Exchange(ref _lastLocalUserInputTimestamp, Stopwatch.GetTimestamp());
                }
            }
        }
        catch { }

        return @event;
    }

    public void SendKeyDown(string key)
    {
        lock (_stateLock) { SendKeyDownCore(key); }
    }

    private void SendKeyDownCore(string key)
    {
        try
        {
            if (RespectLocalUserForKeyboard && IsLocalUserInputActive())
            {
                ReleaseRemoteStateIfNeeded();
                return;
            }

            UpdateModifierFlags(key, isDown: true);
            _heldKeys[key] = true;

            var vk = MapKeyToVirtualKey(key);
            var eventFlags = ComputeFlagsForKey(key);

            // Proper macOS modifier dispatch via FlagsChanged
            if (IsModifierKey(key))
            {
                var modEvent = CoreGraphics.CGEventCreateKeyboardEvent(IntPtr.Zero, vk ?? 0, keyDown: true);
                if (modEvent != IntPtr.Zero)
                {
                    CoreGraphics.CGEventSetType(modEvent, CGEventType.FlagsChanged);
                    CoreGraphics.CGEventSetFlags(modEvent, _currentFlags);
                    CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, modEvent);
                    CoreGraphics.CFRelease(modEvent);
                }
                return;
            }

            // For non-letter printable characters, keycode 0 avoids layout conflicts
            ushort vkCode = vk ?? 0;
            if (key.Length == 1 && !char.IsLetter(key[0]))
            {
                vkCode = 0;
            }

            var keyEvent = CoreGraphics.CGEventCreateKeyboardEvent(IntPtr.Zero, vkCode, keyDown: true);
            if (keyEvent != IntPtr.Zero)
            {
                if (eventFlags != CGEventFlags.None)
                {
                    CoreGraphics.CGEventSetFlags(keyEvent, eventFlags);
                }

                if (key.Length == 1 || (key.Length > 1 && !vk.HasValue))
                {
                    CoreGraphics.CGEventKeyboardSetUnicodeString(keyEvent, (ulong)key.Length, key);
                }

                CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, keyEvent);
                CoreGraphics.CFRelease(keyEvent);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendKeyDown for key {key}.", key);
        }
    }

    public void SendKeyUp(string key)
    {
        lock (_stateLock) { SendKeyUpCore(key); }
    }

    private void SendKeyUpCore(string key)
    {
        try
        {
            // Never drop key-up for a key this instance pressed remotely
            if (RespectLocalUserForKeyboard && IsLocalUserInputActive() && !_heldKeys.ContainsKey(key))
            {
                return;
            }

            UpdateModifierFlags(key, isDown: false);
            _heldKeys.TryRemove(key, out _);

            var vk = MapKeyToVirtualKey(key);
            var eventFlags = ComputeFlagsForKey(key);

            if (IsModifierKey(key))
            {
                var modEvent = CoreGraphics.CGEventCreateKeyboardEvent(IntPtr.Zero, vk ?? 0, keyDown: false);
                if (modEvent != IntPtr.Zero)
                {
                    CoreGraphics.CGEventSetType(modEvent, CGEventType.FlagsChanged);
                    CoreGraphics.CGEventSetFlags(modEvent, _currentFlags);
                    CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, modEvent);
                    CoreGraphics.CFRelease(modEvent);
                }
                return;
            }

            ushort vkCode = vk ?? 0;
            if (key.Length == 1 && !char.IsLetter(key[0]))
            {
                vkCode = 0;
            }

            var keyEvent = CoreGraphics.CGEventCreateKeyboardEvent(IntPtr.Zero, vkCode, keyDown: false);
            if (keyEvent != IntPtr.Zero)
            {
                if (eventFlags != CGEventFlags.None)
                {
                    CoreGraphics.CGEventSetFlags(keyEvent, eventFlags);
                }

                // Never attach Unicode payload on KeyUp (avoids duplicate characters)
                CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, keyEvent);
                CoreGraphics.CFRelease(keyEvent);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendKeyUp for key {key}.", key);
        }
    }

    public void SendMouseButtonAction(int button, ButtonAction buttonAction, double percentX, double percentY, IViewer viewer)
    {
        lock (_stateLock) { SendMouseButtonActionCore(button, buttonAction, percentX, percentY, viewer); }
    }

    private void SendMouseButtonActionCore(int button, ButtonAction buttonAction, double percentX, double percentY, IViewer viewer)
    {
        try
        {
            if (IsLocalUserInputActive())
            {
                ReleaseRemoteStateIfNeeded();
                _logger.LogDebug("Yielding SendMouseButtonAction due to active local physical input.");
                return;
            }

            var point = GetScreenPoint(percentX, percentY, viewer);
            _lastMousePoint = point;

            CGMouseButton mouseButton;
            CGEventType type;
            switch (button)
            {
                case 2:
                    mouseButton = CGMouseButton.Right;
                    type = buttonAction == ButtonAction.Down ? CGEventType.RightMouseDown : CGEventType.RightMouseUp;
                    break;
                case 1:
                    mouseButton = CGMouseButton.Center;
                    type = buttonAction == ButtonAction.Down ? CGEventType.OtherMouseDown : CGEventType.OtherMouseUp;
                    break;
                default:
                    mouseButton = CGMouseButton.Left;
                    type = buttonAction == ButtonAction.Down ? CGEventType.LeftMouseDown : CGEventType.LeftMouseUp;
                    break;
            }

            var trackingBeforeEvent = GetMouseClickTrackingState(mouseButton);
            bool hadTrackedDown = trackingBeforeEvent.IsButtonDown;
            int clickState = buttonAction == ButtonAction.Down
                ? BeginMouseClick(mouseButton, point)
                : PrepareMouseButtonUp(mouseButton, point);

            if (!PostMouseEvent(type, point, mouseButton, clickState))
            {
                _logger.LogWarning("Could not create native mouse event for button {button}, action {action}.", button, buttonAction);
                return;
            }

            // Update state only after the event has actually been created and posted
            SetMouseButtonHeldState(mouseButton, buttonAction == ButtonAction.Down);
            var clickTracking = GetMouseClickTrackingState(mouseButton);
            if (buttonAction == ButtonAction.Down)
            {
                clickTracking.IsButtonDown = true;
            }
            else if (hadTrackedDown)
            {
                CompleteMouseClick(mouseButton, point);
            }
            else
            {
                // An unmatched up event must not count as a click in the next sequence
                clickTracking.IsButtonDown = false;
                clickTracking.Dragged = false;
                clickTracking.LastUpTimestamp = 0;
                clickTracking.LastClickCount = 0;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendMouseButtonAction: button={button} action={action}", button, buttonAction);
        }
    }

    public void SendMouseMove(double percentX, double percentY, IViewer viewer)
    {
        lock (_stateLock) { SendMouseMoveCore(percentX, percentY, viewer); }
    }

    private void SendMouseMoveCore(double percentX, double percentY, IViewer viewer)
    {
        try
        {
            if (IsLocalUserInputActive())
            {
                ReleaseRemoteStateIfNeeded();
                _lastMousePoint = null;
                return;
            }

            var point = GetScreenPoint(percentX, percentY, viewer);
            MarkHeldMouseButtonsAsDragged(point);
            _lastMousePoint = point;

            bool emittedDrag = false;
            if (_leftMouseDown)
            {
                PostMouseEvent(CGEventType.LeftMouseDragged, point, CGMouseButton.Left, GetCurrentMouseClickCount(CGMouseButton.Left));
                emittedDrag = true;
            }
            if (_rightMouseDown)
            {
                PostMouseEvent(CGEventType.RightMouseDragged, point, CGMouseButton.Right, GetCurrentMouseClickCount(CGMouseButton.Right));
                emittedDrag = true;
            }
            if (_middleMouseDown)
            {
                PostMouseEvent(CGEventType.OtherMouseDragged, point, CGMouseButton.Center, GetCurrentMouseClickCount(CGMouseButton.Center));
                emittedDrag = true;
            }
            if (!emittedDrag)
            {
                PostMouseEvent(CGEventType.MouseMoved, point, CGMouseButton.Left);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendMouseMove.");
        }
    }

    public void SendMouseWheel(int deltaY)
    {
        SendMouseWheel(deltaY, 0);
    }

    public void SendMouseWheel(int deltaY, int deltaX)
    {
        lock (_stateLock) { SendMouseWheelCore(deltaY, deltaX); }
    }

    public void SendHorizontalMouseWheel(int deltaX)
    {
        SendMouseWheel(0, deltaX);
    }

    private void SendMouseWheelCore(int deltaY, int deltaX)
    {
        try
        {
            if (deltaY == 0 && deltaX == 0) return;

            if (IsLocalUserInputActive())
            {
                ReleaseRemoteStateIfNeeded();
                return;
            }

            if (_eventSource == IntPtr.Zero)
            {
                _logger.LogWarning("Cannot send mouse wheel event because CGEventSource initialization failed.");
                return;
            }

            var scrollEvent = deltaX == 0
                ? CoreGraphics.CGEventCreateScrollWheelEvent2(
                    _eventSource, CGScrollEventUnit.Line, 1, deltaY, 0, 0)
                : CoreGraphics.CGEventCreateScrollWheelEvent2(
                    _eventSource, CGScrollEventUnit.Line, 2, deltaY, deltaX, 0);

            if (scrollEvent != IntPtr.Zero)
            {
                CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, scrollEvent);
                CoreGraphics.CFRelease(scrollEvent);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendMouseWheel: deltaY={deltaY}, deltaX={deltaX}", deltaY, deltaX);
        }
    }

    public void SendText(string text)
    {
        lock (_stateLock) { SendTextCore(text); }
    }

    private void SendTextCore(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        try
        {
            if (RespectLocalUserForKeyboard && IsLocalUserInputActive())
            {
                ReleaseRemoteStateIfNeeded();
                return;
            }

            for (var i = 0; i < text.Length; i++)
            {
                string charStr = text[i].ToString();
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length)
                {
                    charStr = text.Substring(i, 2);
                    i++;
                }

                ushort? vk = MapKeyToVirtualKey(charStr);
                CGEventFlags flags = IsShiftedChar(charStr) ? CGEventFlags.Shift : CGEventFlags.None;

                ushort vkCode = vk ?? 0;
                if (charStr.Length == 1 && !char.IsLetter(charStr[0]))
                {
                    vkCode = 0;
                }

                var down = CoreGraphics.CGEventCreateKeyboardEvent(IntPtr.Zero, vkCode, keyDown: true);
                if (down != IntPtr.Zero)
                {
                    if (flags != CGEventFlags.None)
                    {
                        CoreGraphics.CGEventSetFlags(down, flags);
                    }
                    CoreGraphics.CGEventKeyboardSetUnicodeString(down, (ulong)charStr.Length, charStr);
                    CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, down);
                    CoreGraphics.CFRelease(down);
                }

                var up = CoreGraphics.CGEventCreateKeyboardEvent(IntPtr.Zero, vkCode, keyDown: false);
                if (up != IntPtr.Zero)
                {
                    if (flags != CGEventFlags.None)
                    {
                        CoreGraphics.CGEventSetFlags(up, flags);
                    }
                    CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, up);
                    CoreGraphics.CFRelease(up);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendText: {text}", text);
        }
    }

    public void ToggleBlockInput(bool toggleOn)
    {
        _logger.LogDebug("ToggleBlockInput is a no-op on macOS: {toggleOn}", toggleOn);
    }

    private static void PostMouseButtonUp(CGEventType type, CGPoint point, CGMouseButton button)
    {
        var ev = CoreGraphics.CGEventCreateMouseEvent(IntPtr.Zero, type, point, button);
        if (ev == IntPtr.Zero) return;
        try { CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, ev); }
        finally { CoreGraphics.CFRelease(ev); }
    }

    public void SetKeyStatesUp()
    {
        lock (_stateLock)
        {
            // Send real key-up events before clearing bookkeeping; clearing alone leaves keys stuck.
            foreach (var key in _heldKeys.Keys.ToArray())
            {
                try { SendKeyUpCore(key); }
                catch (Exception ex) { _logger.LogDebug(ex, "Failed to release held key {key}.", key); }
            }

            _heldKeys.Clear();
            _currentFlags = CGEventFlags.None;

            try
            {
                var point = GetCurrentCursorLocation();
                if (_leftMouseDown) PostMouseButtonUp(CGEventType.LeftMouseUp, point, CGMouseButton.Left);
                if (_rightMouseDown) PostMouseButtonUp(CGEventType.RightMouseUp, point, CGMouseButton.Right);
                if (_middleMouseDown) PostMouseButtonUp(CGEventType.OtherMouseUp, point, CGMouseButton.Center);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error releasing held mouse buttons in SetKeyStatesUp.");
            }
            finally
            {
                _leftMouseDown = false;
                _rightMouseDown = false;
                _middleMouseDown = false;
                foreach (var state in _mouseClickTracking.Values)
                {
                    state.IsButtonDown = false;
                    state.Dragged = true;
                    state.LastUpTimestamp = 0;
                    state.LastClickCount = 0;
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        try { SetKeyStatesUp(); }
        catch (Exception ex) { _logger.LogDebug(ex, "Failed to release input state during disposal."); }

        try { _monitorCts.Cancel(); } catch (ObjectDisposedException) { }
        var runLoop = _monitorRunLoop;
        if (runLoop != IntPtr.Zero)
        {
            try { CoreGraphics.CFRunLoopStop(runLoop); }
            catch (Exception ex) { _logger.LogDebug(ex, "Failed to stop local-input monitor run loop."); }
        }

        var monitor = _monitorThread;
        if (monitor != null && monitor != Thread.CurrentThread)
        {
            try { monitor.Join(TimeSpan.FromSeconds(2)); }
            catch (ThreadStateException) { }
        }

        lock (_stateLock)
        {
            if (_eventSource != IntPtr.Zero)
            {
                CoreGraphics.CFRelease(_eventSource);
                _eventSource = IntPtr.Zero;
            }
        }

        if (monitor == null || !monitor.IsAlive)
            _monitorCts.Dispose();
        else
            _logger.LogWarning("Local input monitor did not stop within the timeout; leaving its cancellation source alive to avoid a shutdown race.");
        GC.SuppressFinalize(this);
    }

    #region Helpers

    private static CGPoint GetScreenPoint(double percentX, double percentY, IViewer viewer)
    {
        double clampedX = Math.Clamp(percentX, 0.0, 1.0);
        double clampedY = Math.Clamp(percentY, 0.0, 1.0);

        var screenBounds = viewer?.Capturer?.CurrentScreenBounds;
        if (screenBounds.HasValue && screenBounds.Value.Width > 0 && screenBounds.Value.Height > 0)
        {
            double screenX = screenBounds.Value.X + (clampedX * Math.Max(0, screenBounds.Value.Width - 1));
            double screenY = screenBounds.Value.Y + (clampedY * Math.Max(0, screenBounds.Value.Height - 1));
            return new CGPoint(screenX, screenY);
        }

        var mainDisplay = CoreGraphics.CGMainDisplayID();
        var bounds = CoreGraphics.CGDisplayBounds(mainDisplay);

        double screenWidth = bounds.Size.Width > 0 ? bounds.Size.Width : 1920;
        double screenHeight = bounds.Size.Height > 0 ? bounds.Size.Height : 1080;

        double originX = bounds.Origin.X;
        double originY = bounds.Origin.Y;

        return new CGPoint(originX + (clampedX * Math.Max(0, screenWidth - 1)), originY + (clampedY * Math.Max(0, screenHeight - 1)));
    }

    private MouseClickTrackingState GetMouseClickTrackingState(CGMouseButton button)
    {
        if (!_mouseClickTracking.TryGetValue(button, out var state))
        {
            state = new MouseClickTrackingState();
            _mouseClickTracking[button] = state;
        }
        return state;
    }

    private int BeginMouseClick(CGMouseButton button, CGPoint point)
    {
        var state = GetMouseClickTrackingState(button);
        long now = Stopwatch.GetTimestamp();
        bool isMultiClick = state.LastUpTimestamp > 0
            && Stopwatch.GetElapsedTime(state.LastUpTimestamp, now).TotalSeconds <= MultiClickIntervalSeconds
            && DistanceSquared(state.LastUpPoint, point) <= MultiClickDistancePoints * MultiClickDistancePoints;

        state.CurrentClickCount = isMultiClick
            ? (state.LastClickCount >= 3 ? 1 : state.LastClickCount + 1)
            : 1;
        state.DownPoint = point;
        state.Dragged = false;
        state.IsButtonDown = false;
        return state.CurrentClickCount;
    }

    private int PrepareMouseButtonUp(CGMouseButton button, CGPoint point)
    {
        var state = GetMouseClickTrackingState(button);
        if (state.IsButtonDown && DistanceSquared(state.DownPoint, point) > MultiClickDistancePoints * MultiClickDistancePoints)
            state.Dragged = true;
        return state.CurrentClickCount <= 0 ? 1 : state.CurrentClickCount;
    }

    private void CompleteMouseClick(CGMouseButton button, CGPoint point)
    {
        var state = GetMouseClickTrackingState(button);
        state.IsButtonDown = false;
        if (state.Dragged)
        {
            state.LastUpTimestamp = 0;
            state.LastClickCount = 0;
        }
        else
        {
            state.LastUpTimestamp = Stopwatch.GetTimestamp();
            state.LastUpPoint = point;
            state.LastClickCount = Math.Clamp(state.CurrentClickCount, 1, 3);
        }
        state.Dragged = false;
    }

    private void MarkHeldMouseButtonsAsDragged(CGPoint point)
    {
        if (_leftMouseDown) MarkMouseButtonAsDragged(CGMouseButton.Left, point);
        if (_rightMouseDown) MarkMouseButtonAsDragged(CGMouseButton.Right, point);
        if (_middleMouseDown) MarkMouseButtonAsDragged(CGMouseButton.Center, point);
    }

    private void MarkMouseButtonAsDragged(CGMouseButton button, CGPoint point)
    {
        var state = GetMouseClickTrackingState(button);
        if (state.IsButtonDown && DistanceSquared(state.DownPoint, point) > MultiClickDistancePoints * MultiClickDistancePoints)
            state.Dragged = true;
    }

    private int GetCurrentMouseClickCount(CGMouseButton button)
    {
        var state = GetMouseClickTrackingState(button);
        return state.CurrentClickCount <= 0 ? 1 : state.CurrentClickCount;
    }

    private void SetMouseButtonHeldState(CGMouseButton button, bool isDown)
    {
        switch (button)
        {
            case CGMouseButton.Right: _rightMouseDown = isDown; break;
            case CGMouseButton.Center: _middleMouseDown = isDown; break;
            default: _leftMouseDown = isDown; break;
        }
    }

    private bool PostMouseEvent(CGEventType type, CGPoint point, CGMouseButton button, int? clickState = null)
    {
        var mouseEvent = CoreGraphics.CGEventCreateMouseEvent(IntPtr.Zero, type, point, button);
        if (mouseEvent == IntPtr.Zero) return false;
        try
        {
            if (_currentFlags != CGEventFlags.None)
                CoreGraphics.CGEventSetFlags(mouseEvent, _currentFlags);
            if (clickState.HasValue && IsClickRelatedMouseEvent(type))
                CGEventSetIntegerValueFieldNative(mouseEvent, MouseEventClickStateField, clickState.Value);
            CoreGraphics.CGEventPost(CGEventTapLocation.HIDEventTap, mouseEvent);
            return true;
        }
        finally
        {
            CoreGraphics.CFRelease(mouseEvent);
        }
    }

    private static bool IsClickRelatedMouseEvent(CGEventType type) => type switch
    {
        CGEventType.LeftMouseDown or CGEventType.LeftMouseUp
            or CGEventType.RightMouseDown or CGEventType.RightMouseUp
            or CGEventType.OtherMouseDown or CGEventType.OtherMouseUp
            or CGEventType.LeftMouseDragged or CGEventType.RightMouseDragged
            or CGEventType.OtherMouseDragged => true,
        _ => false
    };

    private static double DistanceSquared(CGPoint a, CGPoint b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return (dx * dx) + (dy * dy);
    }

    private void UpdateModifierFlags(string key, bool isDown)
    {
        var flag = key.ToLowerInvariant() switch
        {
            "shift" or "lshift" or "rshift" => CGEventFlags.Shift,
            "control" or "lcontrol" or "rcontrol" => CGEventFlags.Control,
            "alt" or "lalt" or "ralt" or "option" => CGEventFlags.Alternate,
            "meta" or "lwin" or "rwin" or "command" or "cmd" => CGEventFlags.Command,
            "capslock" => CGEventFlags.AlphaShift,
            _ => CGEventFlags.None
        };

        if (flag != CGEventFlags.None)
        {
            if (isDown)
            {
                _currentFlags |= flag;
            }
            else
            {
                _currentFlags &= ~flag;
            }
        }
    }

    private CGEventFlags ComputeFlagsForKey(string key)
    {
        var flags = _currentFlags;

        if (IsShiftedChar(key))
        {
            flags |= CGEventFlags.Shift;
        }
        else if (key.Length == 1 && (char.IsLower(key[0]) || char.IsDigit(key[0])))
        {
            bool shiftHeld = _heldKeys.ContainsKey("shift") || _heldKeys.ContainsKey("lshift") || _heldKeys.ContainsKey("rshift");
            if (!shiftHeld)
            {
                flags &= ~CGEventFlags.Shift;
            }
        }

        if (key.Length == 1)
        {
            bool altHeld = _heldKeys.ContainsKey("alt") || _heldKeys.ContainsKey("option") ||
                           _heldKeys.ContainsKey("lalt") || _heldKeys.ContainsKey("ralt");
            if (!altHeld)
            {
                flags &= ~CGEventFlags.Alternate;
            }

            if ((flags & CGEventFlags.Control) != 0 && (flags & CGEventFlags.Command) == 0)
            {
                char lower = char.ToLowerInvariant(key[0]);
                if (lower is 'c' or 'v' or 'a' or 'z' or 'x' or 'f' or 's' or 'w' or 't' or 'q')
                {
                    flags |= CGEventFlags.Command;
                    flags &= ~CGEventFlags.Control;
                }
            }
        }

        return flags;
    }

    private static bool IsShiftedChar(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;

        if (key.Length == 1 && char.IsUpper(key[0]))
        {
            return true;
        }

        return key switch
        {
            "!" or "@" or "#" or "$" or "%" or "^" or "&" or "*" or "(" or ")" or
            "_" or "+" or "{" or "}" or "|" or ":" or "\"" or "<" or ">" or "?" or "~" => true,
            _ => false
        };
    }

    private static ushort? MapKeyToVirtualKey(string key) => key.ToLowerInvariant() switch
    {
        "a" => 0x00, "s" => 0x01, "d" => 0x02, "f" => 0x03, "h" => 0x04, "g" => 0x05,
        "z" => 0x06, "x" => 0x07, "c" => 0x08, "v" => 0x09, "b" => 0x0B, "q" => 0x0C,
        "w" => 0x0D, "e" => 0x0E, "r" => 0x0F, "y" => 0x10, "t" => 0x11,
        "1" or "!" => 0x12, "2" or "@" => 0x13, "3" or "#" => 0x14, "4" or "$" => 0x15,
        "6" or "^" => 0x16, "5" or "%" => 0x17, "=" or "+" or "equals" => 0x18,
        "9" or "(" => 0x19, "7" or "&" => 0x1A, "-" or "_" or "minus" => 0x1B,
        "8" or "*" => 0x1C, "0" or ")" => 0x1D, "]" or "}" => 0x1E, "o" => 0x1F,
        "u" => 0x20, "[" or "{" => 0x21, "i" => 0x22, "p" => 0x23, "l" => 0x25,
        "j" => 0x26, "'" or "\"" or "quote" => 0x27, "k" => 0x28, ";" or ":" or "semicolon" => 0x29,
        "\\" or "|" or "backslash" => 0x2A, "," or "<" or "comma" => 0x2B, "/" or "?" or "slash" => 0x2C,
        "n" => 0x2D, "m" => 0x2E, "." or ">" or "period" => 0x2F, "`" or "~" or "grave" => 0x32,

        "enter" or "return" => 0x24,
        "tab" => 0x30,
        " " or "space" => 0x31,
        "backspace" => 0x33,
        "escape" or "esc" => 0x35,
        "command" or "cmd" or "meta" or "lwin" or "rwin" => 0x37,
        "shift" or "lshift" => 0x38,
        "capslock" => 0x39,
        "alt" or "option" or "lalt" => 0x3A,
        "control" or "ctrl" or "lcontrol" => 0x3B,
        "rshift" => 0x3C,
        "roption" or "ralt" => 0x3D,
        "rcontrol" => 0x3E,

        // Function keys
        "f1" => 0x7A, "f2" => 0x78, "f3" => 0x63, "f4" => 0x76,
        "f5" => 0x60, "f6" => 0x61, "f7" => 0x62, "f8" => 0x64,
        "f9" => 0x65, "f10" => 0x6D, "f11" => 0x67, "f12" => 0x6F,

        // Navigation & Editing
        "help" or "insert" => 0x72, "home" => 0x73, "pageup" => 0x74,
        "delete" => 0x75, "end" => 0x77, "pagedown" => 0x79,
        "arrowleft" or "left" => 0x7B, "arrowright" or "right" => 0x7C,
        "arrowdown" or "down" => 0x7D, "arrowup" or "up" => 0x7E,

        // Numpad
        "numpad0" or "num0" => 0x52, "numpad1" or "num1" => 0x53,
        "numpad2" or "num2" => 0x54, "numpad3" or "num3" => 0x55,
        "numpad4" or "num4" => 0x56, "numpad5" or "num5" => 0x57,
        "numpad6" or "num6" => 0x58, "numpad7" or "num7" => 0x59,
        "numpad8" or "num8" => 0x5B, "numpad9" or "num9" => 0x5C,
        "numpaddecimal" or "numdecimal" or "decimal" => 0x41,
        "numpadmultiply" or "nummultiply" or "multiply" => 0x43,
        "numpadadd" or "numadd" or "add" => 0x45,
        "numpadclear" or "numclear" or "clear" => 0x47,
        "numpaddivide" or "numdivide" or "divide" => 0x4B,
        "numpadenter" or "numenter" => 0x4C,
        "numpadequals" or "numequals" => 0x51,
        "numpadsubtract" or "numsubtract" or "subtract" => 0x4E,

        _ => null
    };

    private static bool IsModifierKey(string key) => key.ToLowerInvariant() switch
    {
        "shift" or "lshift" or "rshift" => true,
        "control" or "ctrl" or "lcontrol" or "rcontrol" => true,
        "alt" or "option" or "lalt" or "ralt" or "roption" => true,
        "command" or "cmd" or "meta" or "lwin" or "rwin" => true,
        "capslock" => true,
        _ => false
    };

    private DateTime _lastLoginWindowCheck = DateTime.MinValue;
    private bool _cachedIsLoginWindow = false;

    private bool IsLoginWindow()
    {
        if ((DateTime.UtcNow - _lastLoginWindowCheck).TotalSeconds < 2)
        {
            return _cachedIsLoginWindow;
        }

        try
        {
            _lastLoginWindowCheck = DateTime.UtcNow;
            _cachedIsLoginWindow = LibSystem.IsConsoleAtLoginWindow();
            return _cachedIsLoginWindow;
        }
        catch
        {
            _cachedIsLoginWindow = false;
            return false;
        }
    }

    private CGEventTapLocation GetMouseTapLocation()
    {
        return CGEventTapLocation.HIDEventTap;
    }

    private void ReleaseRemoteStateIfNeeded()
    {
        if (_heldKeys.Count > 0 || _leftMouseDown || _rightMouseDown || _middleMouseDown || _currentFlags != CGEventFlags.None)
            SetKeyStatesUp();
    }

    private bool IsLocalUserInputActive()
    {
        try
        {
            // Zero-IPC check via passive event tap
            long lastInput = Interlocked.Read(ref _lastLocalUserInputTimestamp);
            if (lastInput > 0)
            {
                if (Stopwatch.GetElapsedTime(lastInput).TotalMilliseconds < 400)
                {
                    return true;
                }
            }

            // Fallback when event tap is unavailable (Accessibility permission missing)
            double secClick = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.LeftMouseDown);
            double secKey = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.KeyDown);
            double secRightClick = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.RightMouseDown);
            double secScroll = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.ScrollWheel);
            double secMove = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.MouseMoved);
            double secLeftDrag = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.LeftMouseDragged);
            double secRightDrag = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.RightMouseDragged);
            double secOtherDrag = CoreGraphics.CGEventSourceSecondsSinceLastEventType(
                CGEventSourceStateID.HIDSystemState, CGEventType.OtherMouseDragged);

            return secClick < 0.3 || secKey < 0.3 || secRightClick < 0.3 || secScroll < 0.3
                || secMove < 0.3 || secLeftDrag < 0.3 || secRightDrag < 0.3 || secOtherDrag < 0.3;
        }
        catch
        {
            return false;
        }
    }

    private CGPoint GetCurrentCursorLocation()
    {
        try
        {
            var ev = CoreGraphics.CGEventCreate(IntPtr.Zero);
            if (ev != IntPtr.Zero)
            {
                var loc = CoreGraphics.CGEventGetLocation(ev);
                CoreGraphics.CFRelease(ev);
                return loc;
            }
        }
        catch { }

        if (_lastMousePoint.HasValue)
        {
            return _lastMousePoint.Value;
        }

        return new CGPoint(-1, -1);
    }

    #endregion
}
#endif
