namespace HyperVmware.Services;

/// <summary>
/// An error that a <see cref="IHyperVService"/> gives when it cannot do an operation.
/// </summary>
public sealed class HyperVServiceException : Exception
{
    /// <summary>
    /// Makes a new exception with a message and an optional cause.
    /// </summary>
    /// <param name="message">The text that tells the user what failed.</param>
    /// <param name="inner">The exception that caused this error, if known.</param>
    public HyperVServiceException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
