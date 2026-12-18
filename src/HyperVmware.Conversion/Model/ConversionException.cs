namespace HyperVmware.Conversion.Model;

/// <summary>
/// An error during the read or the conversion of a VMware or OVF virtual machine. The message is for the user.
/// </summary>
public sealed class ConversionException : Exception
{
    /// <summary>
    /// Makes a new exception.
    /// </summary>
    /// <param name="message">The text for the user.</param>
    /// <param name="inner">The cause, if known.</param>
    public ConversionException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
