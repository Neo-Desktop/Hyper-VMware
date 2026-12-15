namespace HyperVmware.Services;

/// <summary>
/// The data that is necessary to connect to a Hyper-V host.
/// </summary>
/// <param name="Host">The computer name. Use "localhost" or "." for this computer.</param>
/// <param name="UserName">The user name for a remote host. Null to use the current user.</param>
/// <param name="Password">The password for <paramref name="UserName"/>. Null to use the current user.</param>
public sealed record HostConnection(string Host, string? UserName = null, string? Password = null)
{
    /// <summary>A connection to this computer, with the current user.</summary>
    public static HostConnection Local { get; } = new("localhost");

    /// <summary>
    /// Gives true when <see cref="Host"/> is this computer.
    /// </summary>
    public bool IsLocal =>
        string.IsNullOrWhiteSpace(Host)
        || Host == "."
        || Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || Host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
}
