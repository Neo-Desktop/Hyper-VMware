namespace HyperVmware.Models;

/// <summary>
/// The connection state of one Hyper-V host in the library.
/// </summary>
public enum HostState
{
    /// <summary>The user disconnected the host. The application does not try to connect.</summary>
    Disconnected,

    /// <summary>The application connects to the host.</summary>
    Connecting,

    /// <summary>The host is connected. The list refreshes.</summary>
    Connected,

    /// <summary>The last connection or read failed. The application tries again after a wait.</summary>
    Error,
}
