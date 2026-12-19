namespace HyperVmware.Services;

/// <summary>
/// The network features that a host can do. The network editor reads the flags one time when it connects,
/// and disables a feature that the host cannot do, with the reason.
/// </summary>
/// <param name="EmbeddedTeaming">True when the host can make Switch Embedded Teaming (SET) switches: Windows Server 2016 and later.</param>
/// <param name="Extensions">True when the host shows the switch extensions.</param>
/// <param name="DhcpUnavailableReason">Null when the built-in DHCP service can run for this host; otherwise the reason, as text for the user.</param>
public sealed record NetworkCapabilities(bool EmbeddedTeaming, bool Extensions, string? DhcpUnavailableReason)
{
    /// <summary>All features. The demo service uses this value.</summary>
    public static NetworkCapabilities All { get; } = new(true, true, null);

    /// <summary>True when the built-in DHCP service can run for this host.</summary>
    public bool Dhcp => DhcpUnavailableReason is null;
}
