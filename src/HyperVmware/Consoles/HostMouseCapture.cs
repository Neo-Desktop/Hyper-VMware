using System.ComponentModel;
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
/// When <see cref="Enabled"/> is true, a low-level mouse hook watches for a left click in the console. The hook sees the click
/// before the Remote Desktop control, also when the control reads the mouse with raw input or on its own thread. The click
/// captures the mouse, as in VMware: the pointer is hidden and held at the center of the console, and the hook takes each
/// movement, button and wheel step before the control gets it. Push Ctrl+Alt, or switch to another window, to release the mouse.
/// </para>
/// <para>
/// The hook runs on the UI thread. It only adds the input to a <see cref="RelativePointerQueue"/>. One send at a time takes the
/// queue to the host, so that the movements that arrive during a slow WMI call go in one call.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class HostMouseCapture : IDisposable
{
    private const int WhMouseLl = 14, WhKeyboardLl = 13;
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
    private readonly HookProc _mouseProc;
    private readonly HookProc _keyboardProc;
    private IntPtr _mouseHook;
    private IntPtr _keyboardHook;
    private Point _center;
    private int _wheel;
    private bool _enabled;
    private bool _captured;
    private bool _swallowLeftUp;
    private bool _cursorHidden;
    private bool _sending;
    private bool _disposed;

    /// <summary>
    /// Makes the capture for one console. The capture does nothing until <see cref="Enabled"/> is true.
    /// </summary>
    /// <param name="target">The control that shows the console. A click in it, or in one of its child windows, captures the mouse.</param>
    /// <param name="input">The service that sends the input to the host.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    public HostMouseCapture(System.Windows.Forms.Control target, IVmInputService input, string vmId)
    {
        _target = target;
        _input = input;
        _vmId = vmId;
        _mouseProc = OnMouseHook;
        _keyboardProc = OnKeyboardHook;
    }

    /// <summary>Occurs when <see cref="IsCaptured"/> changes.</summary>
    public event EventHandler? CaptureChanged;

    /// <summary>True while the capture holds the mouse.</summary>
    public bool IsCaptured => _captured;

    /// <summary>
    /// True to capture the mouse at the next click in the console. False releases the mouse and stops watching for clicks.
    /// </summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_disposed || value == _enabled)
            {
                return;
            }

            if (value)
            {
                _mouseHook = SetWindowsHookExW(WhMouseLl, _mouseProc, GetModuleHandleW(null), 0);
                _enabled = _mouseHook != IntPtr.Zero;
            }
            else
            {
                Release();
                UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
                _enabled = false;
            }
        }
    }

    /// <summary>
    /// Releases the mouse: the pointer shows again and can leave the console. The guest gets a release of each button that is down.
    /// </summary>
    public void Release()
    {
        if (!IsCaptured)
        {
            return;
        }

        _captured = false;
        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }

        if (_cursorHidden)
        {
            ShowCursor(true);
            _cursorHidden = false;
        }

        _queue.SetButtons(PointerButtons.None);
        Pump();
        CaptureChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Releases the mouse and stops watching for clicks.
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
    /// Gives true when the window under a screen point is the console control or one of its child windows,
    /// and the window of the console is in front.
    /// </summary>
    /// <param name="x">The horizontal screen position.</param>
    /// <param name="y">The vertical screen position.</param>
    /// <returns>True for a point in the console.</returns>
    private bool IsInTarget(int x, int y)
    {
        if (!_target.IsHandleCreated)
        {
            return false;
        }

        IntPtr root = _target.Handle;
        IntPtr hwnd = WindowFromPoint(new Point(x, y));
        return (hwnd == root || IsChild(root, hwnd)) && GetForegroundWindow() == GetAncestor(root, GaRoot);
    }

    /// <summary>
    /// Starts the capture from the mouse hook. The hook must return fast, so the hook marks the capture, and the rest
    /// (focus, pointer, keyboard hook) runs after the hook returns.
    /// </summary>
    private void Capture()
    {
        System.Drawing.Rectangle area = _target.RectangleToScreen(_target.ClientRectangle);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        _captured = true;
        _center = new Point(area.Left + (area.Width / 2), area.Top + (area.Height / 2));
        _wheel = 0;
        _target.BeginInvoke((Action)(() =>
        {
            if (!_captured)
            {
                return;
            }

            _keyboardHook = SetWindowsHookExW(WhKeyboardLl, _keyboardProc, GetModuleHandleW(null), 0);
            _target.Focus();
            SetCursorPos(_center.X, _center.Y);
            ShowCursor(false);
            _cursorHidden = true;
            CaptureChanged?.Invoke(this, EventArgs.Empty);
        }));
    }

    /// <summary>
    /// Takes each mouse event while the mouse is captured. The event does not move the local pointer and does not go to
    /// the Remote Desktop control. When another window is in front, the capture stops and the event goes on as usual.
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

        var info = Marshal.PtrToStructure<MouseHookInfo>(data);
        if (!_captured)
        {
            // A left click in the console starts the capture. The click does not go to the guest or the control.
            if (((int)message == WmLButtonDown) && IsInTarget(info.X, info.Y))
            {
                Capture();
                if (_captured)
                {
                    _swallowLeftUp = true;
                    return (IntPtr)1;
                }
            }

            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        if (!_target.IsHandleCreated || GetForegroundWindow() != GetAncestor(_target.Handle, GaRoot))
        {
            _target.BeginInvoke((Action)Release);
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        if ((int)message == WmLButtonUp && _swallowLeftUp)
        {
            // The release of the click that started the capture.
            _swallowLeftUp = false;
            return (IntPtr)1;
        }

        PointerButtons buttons = _queue.Buttons;
        switch ((int)message)
        {
            case WmMouseMove:
                // The event gives the position that the pointer would go to. The hook stops the event, so the pointer stays.
                // When Windows skipped the hook (for example, the UI thread was busy), the pointer moved: put it back at the center.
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

        Pump();
        return (IntPtr)1;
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
        if (code >= 0 && IsCaptured && ((int)message == WmKeyDown || (int)message == WmSysKeyDown))
        {
            int key = Marshal.ReadInt32(data);
            bool ctrl = key is 0xA2 or 0xA3 || (GetAsyncKeyState(VkControl) & 0x8000) != 0;
            bool alt = key is 0xA4 or 0xA5 || (GetAsyncKeyState(VkMenu) & 0x8000) != 0;
            if (ctrl && alt)
            {
                // Release after the hook returns: a hook must return fast.
                _target.BeginInvoke((Action)Release);
            }
        }

        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    /// <summary>
    /// Sends the waiting events to the host, one at a time and in order. A call during a send does nothing: the running send
    /// takes the new events when it completes.
    /// </summary>
    private async void Pump()
    {
        if (_sending)
        {
            return;
        }

        _sending = true;
        try
        {
            while (_queue.TryTake(out RelativePointerInput input))
            {
                await _input.SendRelativePointerAsync(_vmId, input);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or COMException or InvalidOperationException)
        {
            // The service drops failed input. A new event starts again.
        }
        finally
        {
            _sending = false;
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

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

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
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool show);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern short GetAsyncKeyState(int key);
}
