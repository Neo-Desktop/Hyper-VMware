namespace HyperVmware.Services;

/// <summary>
/// The data that is necessary to connect to a Hyper-V host.
/// </summary>
/// <param name="Host">The computer name. Use "localhost" or "." for this computer.</param>
/// <param name="UserName">The user name for a remote host. Null to use the current user.</param>
/// <param name="Password">The password for <paramref name="UserName"/>. Null to use the current user.</param>
public sealed record HostConnection(string Host, string? UserName = null, string? Password = null)
{
    /// <summary>The key of this computer in a host list.</summary>
    public const string LocalKey = ".";

    /// <summary>A connection to this computer, with the current user.</summary>
    public static HostConnection Local { get; } = new("localhost");

    /// <summary>
    /// Gives true when <see cref="Host"/> is this computer.
    /// </summary>
    public bool IsLocal => IsLocalName(Host);

    /// <summary>
    /// The identity of the host in a host list. Two connections with the same key go to the same host.
    /// The key is <see cref="LocalKey"/> for this computer. For a remote host, it is the trimmed name in lower case.
    /// </summary>
    public string Key => KeyOf(Host);

    /// <summary>
    /// The name to show for the host: the computer name for this computer, otherwise the trimmed host name.
    /// </summary>
    public string DisplayName => IsLocal ? Environment.MachineName : Host.Trim();

    /// <summary>
    /// Gives the host list key of a host name. See <see cref="Key"/>.
    /// </summary>
    /// <param name="host">The host name, as the user typed it.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(string? host)
        => IsLocalName(host) ? LocalKey : host!.Trim().ToLowerInvariant();

    /// <summary>
    /// Gives true when a host name is this computer: empty, ".", "localhost", a loopback address or the computer name.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>True for this computer.</returns>
    public static bool IsLocalName(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        string name = host.Trim();
        return name == "."
            || name == "127.0.0.1"
            || name == "::1"
            || name.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gives the text of the record without the password, so that the password does not go into logs.
    /// </summary>
    /// <returns>The host and the user name.</returns>
    public override string ToString() => UserName is null ? Host : $"{UserName}@{Host}";
}
