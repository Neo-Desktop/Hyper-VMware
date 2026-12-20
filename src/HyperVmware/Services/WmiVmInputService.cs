using System.Collections.Concurrent;
using System.Management;
using System.Runtime.Versioning;
using static HyperVmware.Services.WmiHost;

namespace HyperVmware.Services;

/// <summary>
/// Sends input to virtual machines through the Hyper-V WMI devices Msvm_Keyboard and Msvm_SyntheticMouse
/// (or Msvm_Ps2Mouse when there is no synthetic mouse, and always for relative movements), and reads the display size from Msvm_VideoHead.
/// The service keeps the device objects of each virtual machine, so that each input needs one WMI call only.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiVmInputService : IVmInputService
{
    /// <summary>The 1-based Hyper-V mouse button index for each RFB button.</summary>
    private static readonly (PointerButtons Button, uint Index)[] ButtonMap =
    {
        (PointerButtons.Left, 1),
        (PointerButtons.Right, 2),
        (PointerButtons.Middle, 3),
    };

    /// <summary>The scroll amount of one wheel step, as in Windows (WHEEL_DELTA).</summary>
    private const int WheelDelta = 120;

    private readonly HostConnection _connection;
    private readonly ConcurrentDictionary<string, Devices> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ManagementScope? _scope;

    /// <summary>
    /// Makes the service. The service connects at the first call.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmInputService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    public Task<(int Width, int Height)?> GetDisplaySizeAsync(string vmId)
    {
        return RunAsync<(int Width, int Height)?>(vmId, devices =>
        {
            if (devices.Video is null)
            {
                return null;
            }

            devices.Video.Get();
            int w = (int)ToUInt64(devices.Video["CurrentHorizontalResolution"]);
            int h = (int)ToUInt64(devices.Video["CurrentVerticalResolution"]);
            return w > 0 && h > 0 ? (w, h) : null;
        });
    }

    /// <inheritdoc />
    public Task SendKeyAsync(string vmId, int virtualKey, bool down)
    {
        return RunAsync<object?>(vmId, devices =>
        {
            devices.Keyboard?.InvokeMethod(down ? "PressKey" : "ReleaseKey", new object[] { (uint)virtualKey });
            return null;
        });
    }

    /// <inheritdoc />
    public Task SendPointerAsync(string vmId, int x, int y, PointerButtons previous, PointerButtons current)
    {
        return RunAsync<object?>(vmId, devices =>
        {
            ManagementObject? mouse = devices.Mouse;
            if (mouse is null)
            {
                return null;
            }

            mouse.InvokeMethod("SetAbsolutePosition", new object[] { x, y });
            SetButtons(mouse, previous, current);

            // RFB sends a wheel step as a press and a release of button 4 or 5. Act on the press only.
            if (current.HasFlag(PointerButtons.WheelUp) && !previous.HasFlag(PointerButtons.WheelUp))
            {
                Scroll(mouse, 1);
            }
            else if (current.HasFlag(PointerButtons.WheelDown) && !previous.HasFlag(PointerButtons.WheelDown))
            {
                Scroll(mouse, -1);
            }

            return null;
        });
    }

    /// <inheritdoc />
    /// <remarks>
    /// Msvm_Ps2Mouse.SetRelativePosition gives the offset to the guest as PS/2 mouse data, where a positive vertical
    /// offset moves the pointer up. Thus the service negates the vertical movement. The host takes at most 127 pixels in
    /// each call, so a larger movement uses more than one call.
    /// </remarks>
    public Task SendRelativePointerAsync(string vmId, RelativePointerInput input)
    {
        if (input.IsEmpty)
        {
            return Task.CompletedTask;
        }

        return RunAsync<object?>(vmId, devices =>
        {
            ManagementObject? mouse = devices.Ps2Mouse;
            if (mouse is null)
            {
                return null;
            }

            foreach ((sbyte dx, sbyte dy) in input.SplitMovement())
            {
                mouse.InvokeMethod("SetRelativePosition", new object[] { dx, (sbyte)-dy });
            }

            SetButtons(mouse, input.Previous, input.Current);
            Scroll(mouse, input.WheelSteps);
            return null;
        });
    }

    /// <summary>
    /// Pushes or releases each mouse button whose state changes.
    /// </summary>
    /// <param name="mouse">The synthetic or PS/2 mouse.</param>
    /// <param name="previous">The buttons that were down.</param>
    /// <param name="current">The buttons that are down now.</param>
    private static void SetButtons(ManagementObject mouse, PointerButtons previous, PointerButtons current)
    {
        foreach ((PointerButtons button, uint index) in ButtonMap)
        {
            bool was = previous.HasFlag(button), now = current.HasFlag(button);
            if (was != now)
            {
                mouse.InvokeMethod("SetButtonState", new object[] { index, now });
            }
        }
    }

    /// <summary>
    /// Turns the mouse wheel.
    /// </summary>
    /// <param name="mouse">The synthetic or PS/2 mouse.</param>
    /// <param name="steps">The wheel steps. Positive scrolls up. Zero does nothing.</param>
    private static void Scroll(ManagementObject mouse, int steps)
    {
        if (steps != 0)
        {
            mouse.InvokeMethod("SetScrollPosition", new object[] { steps * WheelDelta });
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Text steps use Msvm_Keyboard.TypeText and key steps use Msvm_Keyboard.TypeKey. The steps run in one background
    /// action, so that other input (for example from a VNC client) does not go between them.
    /// </remarks>
    public async Task<bool> TypeTextAsync(string vmId, GuestKeyboardText text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        if (text.IsEmpty)
        {
            return true;
        }

        return await RunAsync(vmId, devices =>
        {
            if (devices.Keyboard is not { } keyboard)
            {
                return false;
            }

            foreach (TypedTextStep step in text.Steps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                object result = step.IsKey
                    ? keyboard.InvokeMethod("TypeKey", new object[] { (uint)step.VirtualKey })
                    : keyboard.InvokeMethod("TypeText", new object[] { step.Text! });
                if (ToUInt64(result) != 0)
                {
                    return false;
                }
            }

            return true;
        }).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>The keys go to Msvm_Keyboard.TypeScancodes in one call.</remarks>
    public async Task<bool> SendKeyComboAsync(string vmId, GuestKeyCombo combo)
    {
        ArgumentNullException.ThrowIfNull(combo);
        byte[] codes = combo.ToScancodes();
        return await RunAsync(vmId, devices =>
            devices.Keyboard is { } keyboard
            && ToUInt64(keyboard.InvokeMethod("TypeScancodes", new object[] { codes })) == 0).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases the cached device objects.
    /// </summary>
    public void Dispose()
    {
        foreach (Devices devices in _devices.Values)
        {
            devices.Dispose();
        }

        _devices.Clear();
        _gate.Dispose();
    }

    /// <summary>
    /// Runs one device action on a background thread. Actions run one at a time, in order.
    /// When an action fails, the cached devices of the virtual machine are released, so that the next call finds them again.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="action">The action.</param>
    /// <returns>The result of the action, or the default value when it failed.</returns>
    private async Task<T?> RunAsync<T>(string vmId, Func<Devices, T?> action)
    {
        string? id = SafeGuid(vmId);
        if (id is null)
        {
            return default;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                try
                {
                    _scope ??= Connect(_connection, _connection.Host);
                    Devices devices = _devices.GetOrAdd(id, key => Devices.Find(_scope, key));
                    return action(devices);
                }
                catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException
                    or HyperVServiceException)
                {
                    if (_devices.TryRemove(id, out Devices? stale))
                    {
                        stale.Dispose();
                    }

                    return default;
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The WMI device objects of one virtual machine.
    /// </summary>
    /// <param name="Keyboard">The keyboard, or null.</param>
    /// <param name="Mouse">The synthetic mouse, or the PS/2 mouse when there is no synthetic mouse, or null.</param>
    /// <param name="Ps2Mouse">The emulated PS/2 mouse, or null.</param>
    /// <param name="Video">The first video head, or null.</param>
    private sealed record Devices(ManagementObject? Keyboard, ManagementObject? Mouse, ManagementObject? Ps2Mouse, ManagementObject? Video)
        : IDisposable
    {
        /// <summary>
        /// Finds the devices of a virtual machine.
        /// </summary>
        /// <param name="scope">The connected WMI scope.</param>
        /// <param name="id">The virtual machine GUID, checked with <see cref="WmiHost.SafeGuid"/>.</param>
        /// <returns>The devices.</returns>
        public static Devices Find(ManagementScope scope, string id)
        {
            string where = $"WHERE SystemName = '{id}'";
            ManagementObject? ps2 = WmiSession.First(scope, $"SELECT * FROM Msvm_Ps2Mouse {where}");
            return new Devices(
                WmiSession.First(scope, $"SELECT * FROM Msvm_Keyboard {where}"),
                WmiSession.First(scope, $"SELECT * FROM Msvm_SyntheticMouse {where}") ?? ps2,
                ps2,
                WmiSession.First(scope, $"SELECT * FROM Msvm_VideoHead {where}"));
        }

        /// <summary>
        /// Releases the device objects.
        /// </summary>
        public void Dispose()
        {
            Keyboard?.Dispose();
            if (!ReferenceEquals(Mouse, Ps2Mouse))
            {
                Mouse?.Dispose();
            }

            Ps2Mouse?.Dispose();
            Video?.Dispose();
        }
    }
}
