namespace HyperVmware.Usb;

/// <summary>
/// An error that a USB passthrough operation gives. The message tells the user the cause.
/// </summary>
public sealed class UsbPassthroughException : Exception
{
    /// <summary>
    /// Makes a new exception with a message and an optional cause.
    /// </summary>
    /// <param name="message">The text that tells the user what failed.</param>
    /// <param name="inner">The exception that caused this error, if known.</param>
    public UsbPassthroughException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
