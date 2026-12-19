using HyperVmware.Networking.FibreChannel;

namespace HyperVmware.Models.Settings;

/// <summary>
/// A virtual Fibre Channel adapter of a virtual machine. The adapter connects to a virtual SAN of the host and has two sets
/// of world wide names. Hyper-V uses set A and set B in turn, so that a live migration keeps the SAN connection.
/// </summary>
/// <param name="Id">The WMI path of the Msvm_SyntheticFcPortSettingData object, or a temporary identifier for a new adapter.</param>
/// <param name="ConnectionId">The WMI path of the connection (Msvm_FcPortAllocationSettingData). Null when the adapter has no SAN.</param>
/// <param name="SanName">The name of the virtual SAN. Empty when the adapter has no SAN.</param>
/// <param name="Addresses">The world wide names. An automatic set makes the host give new names when it adds the adapter.</param>
public sealed record FibreChannelAdapterSettings(string Id, string? ConnectionId, string SanName, FcAddressSet Addresses);

/// <summary>
/// The Fibre Channel values of the host that the Fibre Channel adapter page needs.
/// </summary>
/// <param name="SanNames">The names of the virtual SANs, sorted.</param>
/// <param name="Range">The WWNN and the WWPN range of the host. Null when the host does not give them.</param>
/// <param name="UsedPortNames">The WWPN values that the adapters of all virtual machines on the host use.</param>
public sealed record HostFibreChannel(IReadOnlyList<string> SanNames, FcAddressRange? Range, IReadOnlyList<string> UsedPortNames)
{
    /// <summary>A host without virtual SANs.</summary>
    public static HostFibreChannel None { get; } = new(Array.Empty<string>(), null, Array.Empty<string>());
}
