using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// Captures the mouse for a console and sends its movements to the emulated PS/2 mouse of the guest through the host
/// (Msvm_Ps2Mouse), not through the Remote Desktop control. A guest with no Hyper-V mouse driver (for example Windows 2000)
/// gets the Remote Desktop mouse movements with the vertical direction reversed. This path sends the correct direction.
/// </summary>
/// <remarks>
/// <para>
/// When <see cref="Enabled"/> is true, low-level mouse and keyboard hooks watch for a left click in the console. The hooks see the
/// click before the Remote Desktop control, also when the control reads the mouse with raw input. The click captures the
/// mouse, as in VMware: the pointer is hidden and held at the center of the console, and the mouse hook takes each movement,
/// button and wheel step before the control gets it. Push Ctrl+Alt, or switch to another window, to release the mouse.
/// When the console window is not in front, the click goes on and brings the window to the front, and the capture starts
/// at the next mouse event.
/// </para>
/// <para>
/// The hooks run on their own thread with its own message loop. Windows skips a low-level hook that does not return in time,
/// and removes it after some time-outs, so a busy UI thread must not run them. The hook thread only adds the input to a
/// <see cref="RelativePointerQueue"/>. One send at a time, on the thread pool, takes the queue to the host, so that the
/// movements that arrive during a slow WMI call go in one call.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class HostMouseCapture : IDisposable
{
    private const int WhMouseLl = 14, WhKeyboardLl = 13;
    private const int WmQuit = 0x0012;
    private const int WmMouseMove = 0x0200, WmLButtonDown = 0x0201, WmLButtonUp = 0x0202;
    private const int WmRButtonDown = 0x0204, WmRButtonUp = 0x0205, WmMButtonDown = 0x0207, WmMButtonUp = 0x0208;
    private const int WmMouseWheel = 0x020A, WmKeyDown = 0x0100, WmSysKeyDown = 0x0104;
    private const int VkControl = 0x11, VkMenu = 0x12;
    private const int GaRoot = 2;
    private const int WheelDelta = 120;

    private readonly System.Windows.Forms.Control _target;
    private readonly IVmInputService _input;
    private readonly string _vmId;
    private readonly RelativePointerQueue _queue = new();
    private readonly object _lock = new();
    private readonly HookProc _mouseProc;
    private readonly HookProc _keyboardProc;
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _targetWindow;
    private IntPtr _rootWindow;
    private Point _center;
    private int _wheel;
    private volatile bool _captured;
    private bool _captureOnActivate;
    private bool _swallowLeftUp;
    private bool _cursorHidden;
    private bool _sending;
    private bool _disposed;

    /// <summary>
    /// Makes the capture for one console. The capture does nothing until <see cref="Enabled"/> is true.
    /// </summary>
    /// <param name="target">The control that shows the console. A click in it, or in one of its child windows, captures the mouse.</param>
    /// <param name="input">The service that sends the input to the host. It must accept calls from any thread.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    public HostMouseCapture(System.Windows.Forms.Control target, IVmInputService input, string vmId)
    {
        _target = target;
        _input = input;
        _vmId = vmId;
        _mouseProc = OnMouseHook;
        _keyboardProc = OnKeyboardHook;
    }

    /// <summary>Occurs on the UI thread when <see cref="IsCaptured"/> changes.</summary>
    public event EventHandler? CaptureChanged;

    /// <summary>True while the capture holds the mouse.</summary>
    public bool IsCaptured => _captured;

    /// <summary>
    /// True to capture the mouse at the next click in the console. False releases the mouse and stops the hooks.
    /// Set it on the UI thread, when the control has a window handle.
    /// </summary>
    public bool Enabled
    {
        get => _thread is not null;
        set
        {
            if (_disposed || value == Enabled)
            {
                return;
            }

            if (value)
            {
                if (!_target.IsHandleCreated)
                {
                    return;
                }

                _targetWindow = _target.Handle;
                _rootWindow = GetAncestor(_targetWindow, GaRoot);
                _captureOnActivate = false;
                using var started = new ManualResetEventSlim();
                _thread = new Thread(() => RunHooks(started)) { IsBackground = true, Name = "PS/2 mouse hooks" };
                _thread.Start();
                started.Wait();
            }
            else
            {
                Release();
                PostThreadMessageW(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
                _thread!.Join(TimeSpan.FromSeconds(2));
                _thread = null;
            }
        }
    }

    /// <summary>
    /// Releases the mouse: the pointer shows again and can leave the console. The guest gets a release of each button that is down.
    /// Any thread can call it.
    /// </summary>
    public void Release()
    {
        if (!_captured)
        {
            return;
        }

        _captured = false;
        lock (_lock)
        {
            _queue.SetButtons(PointerButtons.None);
        }

        Pump();
        OnUiThread(() =>
        {
            if (_cursorHidden && !_captured)
            {
                ShowCursor(true);
                _cursorHidden = false;
            }

            CaptureChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <summary>
    /// Releases the mouse and stops the hooks.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Enabled = false;
        _disposed = true;
    }

    /// <summary>
    /// Installs the hooks and runs the message loop of the hook thread until <see cref="WmQuit"/> arrives.
    /// </summary>
    /// <param name="started">Set when the hooks are installed.</param>
    private void RunHooks(ManualResetEventSlim started)
    {
        _threadId = GetCurrentThreadId();
        IntPtr module = GetModuleHandleW(null);
        IntPtr mouseHook = SetWindowsHookExW(WhMouseLl, _mouseProc, module, 0);
        IntPtr keyboardHook = SetWindowsHookExW(WhKeyboardLl, _keyboardProc, module, 0);
        started.Set();
        try
        {
            while (GetMessageW(out Msg msg, IntPtr.Zero, 0, 0) > 0)
            {
                DispatchMessageW(ref msg);
            }
        }
        finally
        {
            UnhookWindowsHookEx(mouseHook);
            UnhookWindowsHookEx(keyboardHook);
        }
    }

    /// <summary>
    /// Runs an action on the UI thread, after the caller returns.
    /// </summary>
    /// <param name="action">The action.</param>
    private void OnUiThread(Action action)
    {
        if (_target.IsHandleCreated)
        {
            _target.BeginInvoke(action);
        }
    }

    /// <summary>
    /// Gives true when the window under a screen point is the console control or one of its child windows.
    /// </summary>
    /// <param name="x">The horizontal screen position.</param>
    /// <param name="y">The vertical screen position.</param>
    /// <returns>True for a point in the console.</returns>
    private bool IsInTarget(int x, int y)
    {
        IntPtr hwnd = WindowFromPoint(new Point(x, y));
        return hwnd == _targetWindow || IsChild(_targetWindow, hwnd);
    }

    /// <summary>
    /// Starts the capture on the hook thread. The focus and the hidden pointer are set on the UI thread.
    /// </summary>
    /// <returns>True when the capture started.</returns>
    private bool Capture()
    {
        if (!GetWindowRect(_targetWindow, out Rect area) || area.Right <= area.Left || area.Bottom <= area.Top)
        {
            return false;
        }

        _center = new Point((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2);
        _wheel = 0;
        _captured = true;
        SetCursorPos(_center.X, _center.Y);
        OnUiThread(() =>
        {
            if (!_captured)
            {
                return;
            }

            _target.Focus();
            if (!_cursorHidden)
            {
                ShowCursor(false);
                _cursorHidden = true;
            }

            CaptureChanged?.Invoke(this, EventArgs.Empty);
        });
        return true;
    }

    /// <summary>
    /// Takes each mouse event on the hook thread. Before the capture, a left click in the console starts it. During the capture,
    /// the event does not move the local pointer and does not go to the Remote Desktop control. When another window is in front,
    /// the capture stops and the event goes on as usual.
    /// </summary>
    /// <param name="code">The hook code. Less than zero: pass the event on.</param>
    /// <param name="message">The mouse message.</param>
    /// <param name="data">The MSLLHOOKSTRUCT of the event.</param>
    /// <returns>1 to stop the event, otherwise the result of the next hook.</returns>
    private IntPtr OnMouseHook(int code, IntPtr message, IntPtr data)
    {
        if (code < 0)
        {
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        int kind = (int)message;
        var info = Marshal.PtrToStructure<MouseHookInfo>(data);
        if (!_captured && !StartCapture(kind, info))
        {
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        if (GetForegroundWindow() != _rootWindow)
        {
            Release();
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        if (kind == WmLButtonUp && _swallowLeftUp)
        {
            // The release of the click that started the capture.
            _swallowLeftUp = false;
            return (IntPtr)1;
        }

        lock (_lock)
        {
            AddToQueue(kind, info);
        }

        Pump();
        return (IntPtr)1;
    }

    /// <summary>
    /// Decides on the hook thread whether a mouse event starts the capture.
    /// A left click in the console starts it when the console window is in front. When another window is in front, the click
    /// goes on and brings the console window to the front, and the first mouse event after that starts the capture.
    /// </summary>
    /// <param name="kind">The mouse message.</param>
    /// <param name="info">The event data.</param>
    /// <returns>True when the capture started and takes this event.</returns>
    private bool StartCapture(int kind, MouseHookInfo info)
    {
        bool front = GetForegroundWindow() == _rootWindow;
        if (kind == WmLButtonDown)
        {
            bool inTarget = IsInTarget(info.X, info.Y);
            if (inTarget && front)
            {
                _captureOnActivate = false;
                _swallowLeftUp = Capture();
                return _swallowLeftUp;
            }

            _captureOnActivate = inTarget;
            return false;
        }

        if (_captureOnActivate && front)
        {
            _captureOnActivate = false;

            // The release of the activating click went to the control before the capture. Stop it from the guest.
            _swallowLeftUp = kind == WmLButtonUp;
            return Capture();
        }

        return false;
    }

    /// <summary>
    /// Adds one mouse event to the queue. The caller holds the lock.
    /// </summary>
    /// <param name="kind">The mouse message.</param>
    /// <param name="info">The event data.</param>
    private void AddToQueue(int kind, MouseHookInfo info)
    {
        PointerButtons buttons = _queue.Buttons;
        switch (kind)
        {
            case WmMouseMove:
                // The event gives the position that the pointer would go to. The hook stops the event, so the pointer stays.
                // When Windows skipped the hook, the pointer moved: put it back at the center.
                GetCursorPos(out Point now);
                _queue.Move(info.X - now.X, info.Y - now.Y);
                if (now != _center)
                {
                    SetCursorPos(_center.X, _center.Y);
                }

                break;
            case WmLButtonDown:
                _swallowLeftUp = false;
                _queue.SetButtons(buttons | PointerButtons.Left);
                break;
            case WmLButtonUp:
                _queue.SetButtons(buttons & ~PointerButtons.Left);
                break;
            case WmRButtonDown:
                _queue.SetButtons(buttons | PointerButtons.Right);
                break;
            case WmRButtonUp:
                _queue.SetButtons(buttons & ~PointerButtons.Right);
                break;
            case WmMButtonDown:
                _queue.SetButtons(buttons | PointerButtons.Middle);
                break;
            case WmMButtonUp:
                _queue.SetButtons(buttons & ~PointerButtons.Middle);
                break;
            case WmMouseWheel:
                // A high-resolution wheel gives parts of a step. Keep the rest for the next event.
                _wheel += (short)(info.MouseData >> 16);
                int steps = _wheel / WheelDelta;
                _wheel -= steps * WheelDelta;
                _queue.Wheel(steps);
                break;
        }
    }

    /// <summary>
    /// Releases the mouse when the user pushes Ctrl+Alt, as in VMware. The keys still go on to the guest.
    /// </summary>
    /// <param name="code">The hook code. Less than zero: pass the event on.</param>
    /// <param name="message">The keyboard message.</param>
    /// <param name="data">The KBDLLHOOKSTRUCT of the event.</param>
    /// <returns>The result of the next hook.</returns>
    private IntPtr OnKeyboardHook(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && _captured && ((int)message == WmKeyDown || (int)message == WmSysKeyDown))
        {
            int key = Marshal.ReadInt32(data);
            bool ctrl = key is 0xA2 or 0xA3 || (GetAsyncKeyState(VkControl) & 0x8000) != 0;
            bool alt = key is 0xA4 or 0xA5 || (GetAsyncKeyState(VkMenu) & 0x8000) != 0;
            if (ctrl && alt)
            {
                Release();
            }
        }

        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    /// <summary>
    /// Starts a send of the waiting events on the thread pool, when no send runs. A call during a send does nothing:
    /// the running send takes the new events.
    /// </summary>
    private void Pump()
    {
        lock (_lock)
        {
            if (_sending || _queue.Count == 0)
            {
                return;
            }

            _sending = true;
        }

        _ = Task.Run(SendAsync);
    }

    /// <summary>
    /// Sends the waiting events to the host, one at a time and in order, until the queue is empty.
    /// </summary>
    /// <returns>A task that completes when the queue is empty.</returns>
    private async Task SendAsync()
    {
        while (true)
        {
            RelativePointerInput input;
            lock (_lock)
            {
                if (!_queue.TryTake(out input))
                {
                    _sending = false;
                    return;
                }
            }

            try
            {
                await _input.SendRelativePointerAsync(_vmId, input).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
            {
                // The service drops failed input. Go on with the next event.
            }
        }
    }

    /// <summary>The callback of a low-level hook.</summary>
    /// <param name="code">The hook code.</param>
    /// <param name="message">The message.</param>
    /// <param name="data">The hook data.</param>
    /// <returns>The hook result.</returns>
    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    /// <summary>A screen point, with the layout of the Win32 POINT structure.</summary>
    /// <param name="X">The horizontal position.</param>
    /// <param name="Y">The vertical position.</param>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Point(int X, int Y);

    /// <summary>The Win32 RECT structure.</summary>
    /// <param name="Left">The left edge.</param>
    /// <param name="Top">The top edge.</param>
    /// <param name="Right">The right edge, not included.</param>
    /// <param name="Bottom">The bottom edge, not included.</param>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Rect(int Left, int Top, int Right, int Bottom);

    /// <summary>The Win32 MSLLHOOKSTRUCT structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookInfo
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    /// <summary>The Win32 MSG structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Window;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public Point Point;
        public uint Private;
    }

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetMessageW(out Msg msg, IntPtr window, uint filterMin, uint filterMax);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr DispatchMessageW(ref Msg msg);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessageW(uint threadId, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr GetModuleHandleW(string? name);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsChild(IntPtr parent, IntPtr window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetAncestor(IntPtr window, int flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool show);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern short GetAsyncKeyState(int key);
}
