using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace HyperVmware.Startup;

/// <summary>
/// Makes sure that only one instance of the application runs in the Windows session.
/// A named event marks the running instance. A second instance sets the event, and the first instance then shows its window.
/// </summary>
/// <remarks>
/// The event has an explicit security descriptor: the user and SYSTEM get full access, and the integrity label is medium.
/// Thus a process without administrator rights can find and set the event of an elevated instance. With the default security
/// descriptor of an elevated process, Windows refuses this access, and two instances can run.
/// </remarks>
public sealed class SessionInstance : IDisposable
{
    private const int ErrorAlreadyExists = 183;
    private const uint SddlRevision1 = 1;

    private readonly EventWaitHandle _showEvent;
    private RegisteredWaitHandle? _wait;

    /// <summary>
    /// Makes the object for the instance that owns the event.
    /// </summary>
    /// <param name="showEvent">The event that a second instance sets.</param>
    private SessionInstance(EventWaitHandle showEvent)
    {
        _showEvent = showEvent;
    }

    /// <summary>
    /// Sets the event of the running instance, so that it shows its window.
    /// </summary>
    /// <param name="name">The name of the instance objects, without the "Local\" prefix.</param>
    /// <returns>True when an instance runs and got the signal. False when no instance runs, or when the event cannot be set.</returns>
    public static bool SignalExisting(string name)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(EventName(name), out EventWaitHandle? existing))
            {
                return false;
            }

            using (existing)
            {
                return existing.Set();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes this process the instance of the Windows session.
    /// When another instance runs, the method sets its event, so that it shows its window.
    /// </summary>
    /// <param name="name">The name of the instance objects, without the "Local\" prefix.</param>
    /// <param name="instance">The instance object when this process is the only instance; otherwise null.</param>
    /// <returns>
    /// True when this process can continue. False when another instance runs; then this process must close.
    /// When the event cannot be made for another reason, the method returns true with a null instance, so that the application can start.
    /// </returns>
    public static bool TryClaim(string name, out SessionInstance? instance)
    {
        instance = null;
        string eventName = EventName(name);
        IntPtr handle = CreateSharedEvent(eventName, out bool createdNew);
        if (handle == IntPtr.Zero)
        {
            return true;
        }

        try
        {
            if (!createdNew)
            {
                SetEvent(handle);
                return false;
            }

            // The managed handle keeps the event open after the native handle closes.
            instance = new SessionInstance(EventWaitHandle.OpenExisting(eventName));
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            return true;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>
    /// Calls an action each time a second instance starts.
    /// </summary>
    /// <param name="onShow">The action. It runs on a thread pool thread.</param>
    public void ListenForShow(Action onShow)
    {
        _wait?.Unregister(null);
        _wait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => onShow(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>
    /// Stops the listener and closes the event, so that a new instance can start.
    /// </summary>
    public void Dispose()
    {
        _wait?.Unregister(null);
        _wait = null;
        _showEvent.Dispose();
    }

    /// <summary>
    /// Gives the name of the event in the namespace of the Windows session.
    /// </summary>
    /// <param name="name">The name of the instance objects.</param>
    /// <returns>The full event name.</returns>
    private static string EventName(string name) => $@"Local\{name}-show";

    /// <summary>
    /// Makes or opens the auto-reset event with a security descriptor that lets the user set it at all integrity levels.
    /// </summary>
    /// <param name="eventName">The full event name.</param>
    /// <param name="createdNew">True when this call made the event.</param>
    /// <returns>The native handle, or zero when the event cannot be made or opened.</returns>
    private static IntPtr CreateSharedEvent(string eventName, out bool createdNew)
    {
        createdNew = false;
        string userSid;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            userSid = identity.User?.Value ?? string.Empty;
        }

        if (userSid.Length == 0)
        {
            return IntPtr.Zero;
        }

        // GA: full access for the user and for SYSTEM. ML;;NW;;;ME: medium integrity, so that a medium process can write.
        string sddl = $"D:(A;;GA;;;{userSid})(A;;GA;;;SY)S:(ML;;NW;;;ME)";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, SddlRevision1, out IntPtr descriptor, IntPtr.Zero))
        {
            return IntPtr.Zero;
        }

        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = descriptor,
                InheritHandle = false,
            };
            IntPtr handle = CreateEventW(ref attributes, manualReset: false, initialState: false, eventName);
            int error = Marshal.GetLastWin32Error();
            createdNew = handle != IntPtr.Zero && error != ErrorAlreadyExists;
            return handle;
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    /// <summary>The SECURITY_ATTRIBUTES structure of Windows.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)]
        public bool InheritHandle;
    }

    /// <summary>Makes a security descriptor from SDDL text. Free the result with <see cref="LocalFree"/>.</summary>
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor, uint revision, out IntPtr securityDescriptor, IntPtr securityDescriptorSize);

    /// <summary>Makes or opens a named event.</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr CreateEventW(
        ref SecurityAttributes attributes,
        [MarshalAs(UnmanagedType.Bool)] bool manualReset,
        [MarshalAs(UnmanagedType.Bool)] bool initialState,
        string name);

    /// <summary>Sets an event.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetEvent(IntPtr handle);

    /// <summary>Closes a native handle.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Frees memory that Windows allocated with LocalAlloc.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
