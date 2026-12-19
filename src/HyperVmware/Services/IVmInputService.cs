namespace HyperVmware.Services;

/// <summary>
/// The pointer buttons, as bits. The values are the same as the RFB (VNC) button mask.
/// </summary>
[Flags]
public enum PointerButtons
{
    /// <summary>No button.</summary>
    None = 0,

    /// <summary>The left button.</summary>
    Left = 1,

    /// <summary>The middle button.</summary>
    Middle = 2,

    /// <summary>The right button.</summary>
    Right = 4,

    /// <summary>One step of the wheel up.</summary>
    WheelUp = 8,

    /// <summary>One step of the wheel down.</summary>
    WheelDown = 16,
}

/// <summary>
/// Sends keyboard and pointer input to a virtual machine, and reads the size of its display.
/// The VNC server uses this service.
/// </summary>
public interface IVmInputService : IDisposable
{
    /// <summary>
    /// Reads the current display resolution of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The width and the height in pixels, or null when the host does not give them.</returns>
    Task<(int Width, int Height)?> GetDisplaySizeAsync(string vmId);

    /// <summary>
    /// Pushes or releases one key.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="virtualKey">The Windows virtual-key code.</param>
    /// <param name="down">True to push, false to release.</param>
    /// <returns>A task that completes when the host accepts the key.</returns>
    Task SendKeyAsync(string vmId, int virtualKey, bool down);

    /// <summary>
    /// Moves the pointer and changes the button state.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="x">The horizontal position in display pixels.</param>
    /// <param name="y">The vertical position in display pixels.</param>
    /// <param name="previous">The buttons that were down before this event.</param>
    /// <param name="current">The buttons that are down now. The wheel bits are one wheel step each.</param>
    /// <returns>A task that completes when the host accepts the input.</returns>
    Task SendPointerAsync(string vmId, int x, int y, PointerButtons previous, PointerButtons current);

    /// <summary>
    /// Moves the pointer of the emulated PS/2 mouse by an offset and changes its button state.
    /// Use this for a guest that has no Hyper-V mouse driver (no integration services), for example Windows 2000.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="input">The movement, the wheel steps and the buttons. The vertical movement is as on the screen: positive moves down.</param>
    /// <returns>A task that completes when the host accepts the input.</returns>
    Task SendRelativePointerAsync(string vmId, RelativePointerInput input);

    /// <summary>
    /// Types text on the keyboard of a virtual machine, one step after the other.
    /// The guest gets the keys as if a person typed them.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="text">The steps to type, from <see cref="GuestKeyboardText.Plan"/>.</param>
    /// <param name="cancellationToken">Token to stop before the next step.</param>
    /// <returns>True when the host typed all the steps. False when the virtual machine has no keyboard or the host refused a step.</returns>
    /// <exception cref="OperationCanceledException">The token stopped the typing.</exception>
    Task<bool> TypeTextAsync(string vmId, GuestKeyboardText text, CancellationToken cancellationToken = default);

    /// <summary>
    /// Types a key combination on the keyboard of a virtual machine, for example Ctrl+Alt+F1.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="combo">The key combination.</param>
    /// <returns>True when the host typed the keys. False when the virtual machine has no keyboard or the host refused the keys.</returns>
    Task<bool> SendKeyComboAsync(string vmId, GuestKeyCombo combo);
}

/// <summary>
/// An input service for the demo mode. It ignores all input and gives a fixed display size.
/// </summary>
public sealed class DemoVmInputService : IVmInputService
{
    /// <inheritdoc />
    public Task<(int Width, int Height)?> GetDisplaySizeAsync(string vmId)
        => Task.FromResult<(int Width, int Height)?>((1024, 768));

    /// <inheritdoc />
    public Task SendKeyAsync(string vmId, int virtualKey, bool down) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SendPointerAsync(string vmId, int x, int y, PointerButtons previous, PointerButtons current)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task SendRelativePointerAsync(string vmId, RelativePointerInput input) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool> TypeTextAsync(string vmId, GuestKeyboardText text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<bool> SendKeyComboAsync(string vmId, GuestKeyCombo combo) => Task.FromResult(true);

    /// <summary>
    /// Does nothing. The demo service has no resources.
    /// </summary>
    public void Dispose()
    {
    }
}
