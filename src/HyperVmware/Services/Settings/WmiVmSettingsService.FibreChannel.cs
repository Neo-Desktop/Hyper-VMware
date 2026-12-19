using System.Management;
using HyperVmware.Models.Settings;
using HyperVmware.Networking.FibreChannel;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// This part of the class reads and changes the virtual Fibre Channel adapters. Each adapter is a port object with a
/// connection object to a virtual SAN, as a network adapter has a port object and a connection to a switch.
/// </summary>
public sealed partial class WmiVmSettingsService
{
    /// <summary>
    /// Makes the Fibre Channel adapter records of a virtual machine.
    /// </summary>
    /// <param name="ports">The Msvm_SyntheticFcPortSettingData objects.</param>
    /// <param name="connections">The connections, keyed by the relative path of their adapter.</param>
    /// <returns>The adapters.</returns>
    private static List<FibreChannelAdapterSettings> BuildFibreChannelAdapters(
        IEnumerable<ManagementObject> ports, IReadOnlyDictionary<string, ManagementObject> connections) =>
        ports.Select(port =>
        {
            connections.TryGetValue(port.Path.RelativePath, out ManagementObject? connection);
            return new FibreChannelAdapterSettings(
                port.Path.Path,
                connection?.Path.Path,
                connection is null ? string.Empty : ReadString(connection, "PoolID"),
                WmiFibreChannel.ReadAddresses(port));
        }).ToList();

    /// <summary>
    /// Reads the virtual SANs, the world wide name range and the used port names of the host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The values. <see cref="HostFibreChannel.None"/> when the host does not support virtual Fibre Channel.</returns>
    private static HostFibreChannel ReadHostFibreChannel(ManagementScope scope)
    {
        try
        {
            List<string> sans = WmiFibreChannel.ReadSanNames(scope);
            return sans.Count == 0
                ? HostFibreChannel.None
                : new HostFibreChannel(sans, WmiFibreChannel.ReadAddressRange(scope), WmiFibreChannel.ReadUsedPortNames(scope));
        }
        catch (ManagementException)
        {
            // An older host or a client edition can have no Fibre Channel classes. The dialog then has no Fibre Channel adapter.
            return HostFibreChannel.None;
        }
    }

    /// <summary>
    /// This part of the apply run adds, changes and removes the virtual Fibre Channel adapters.
    /// </summary>
    private sealed partial class ApplyRun
    {
        /// <summary>
        /// Removes the Fibre Channel adapters that the user removed: first the SAN connections, then the adapters.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void RemoveFibreChannel(ManagementObject service)
        {
            Remove(service, _plan.RemovedFibreChannelAdapters.Where(a => a.ConnectionId is not null).Select(a => a.ConnectionId!), "Disconnect the Fibre Channel adapters");
            Remove(service, _plan.RemovedFibreChannelAdapters.Select(a => a.Id), "Remove the Fibre Channel adapters");
        }

        /// <summary>
        /// Adds the new Fibre Channel adapters and changes the adapters that exist: the addresses and the SAN connection.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ApplyFibreChannel(ManagementObject service)
        {
            foreach (FibreChannelAdapterSettings adapter in _plan.AddedFibreChannelAdapters)
            {
                using ManagementObject template = WmiFibreChannel.GetPoolDefault(
                    _scope, $"SELECT * FROM Msvm_ResourcePool WHERE ResourceSubType = '{WmiFibreChannel.PortSubType}' AND Primordial = TRUE", "Fibre Channel adapter pool");
                Write(template, "ElementName", "Fibre Channel Adapter");
                WmiFibreChannel.WriteAddresses(template, AddressesFor(service, adapter.Addresses));
                string portPath = AddResource(service, template, "Add the Fibre Channel adapter");
                if (adapter.SanName.Length > 0)
                {
                    ConnectToSan(service, portPath, adapter.SanName);
                }
            }

            foreach ((FibreChannelAdapterSettings old, FibreChannelAdapterSettings now) in _plan.ChangedFibreChannelAdapters)
            {
                if (old.Addresses != now.Addresses)
                {
                    using ManagementObject port = Get(_scope, now.Id);
                    WmiFibreChannel.WriteAddresses(port, AddressesFor(service, now.Addresses));
                    Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = new[] { Text(port) }, "Change the Fibre Channel addresses", _token);
                }

                if (!string.Equals(old.SanName, now.SanName, StringComparison.Ordinal))
                {
                    if (old.ConnectionId is not null)
                    {
                        Remove(service, new[] { old.ConnectionId }, "Disconnect the Fibre Channel adapter");
                    }

                    if (now.SanName.Length > 0)
                    {
                        ConnectToSan(service, now.Id, now.SanName);
                    }
                }
            }
        }

        /// <summary>
        /// Connects a Fibre Channel adapter to a virtual SAN.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="portPath">The WMI path of the adapter.</param>
        /// <param name="sanName">The SAN name.</param>
        private void ConnectToSan(ManagementObject service, string portPath, string sanName)
        {
            using ManagementObject connection = WmiFibreChannel.GetPoolDefault(_scope, WmiFibreChannel.PoolQuery(sanName), $"virtual SAN \"{sanName}\"");
            Write(connection, "PoolID", sanName);
            Write(connection, "Parent", portPath);
            AddResource(service, connection, $"Connect the Fibre Channel adapter to \"{sanName}\"");
        }

        /// <summary>
        /// Gives the addresses to write. For an automatic set, the host makes two new port names with GenerateWwpn,
        /// and both sets use the WWNN of the host.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="addresses">The addresses of the page.</param>
        /// <returns>The addresses with four names.</returns>
        private FcAddressSet AddressesFor(ManagementObject service, FcAddressSet addresses)
        {
            if (!addresses.IsAutomatic)
            {
                return addresses;
            }

            FcAddressRange range = WmiFibreChannel.ReadAddressRange(_scope)
                ?? throw new HyperVServiceException("The host has no world wide name settings.");
            using ManagementBaseObject output = Invoke(_scope, service, "GenerateWwpn", p => p["NumberOfWwpns"] = 2u, "Make the Fibre Channel port names", _token);
            return output["GeneratedWwpn"] is string[] { Length: >= 2 } names
                ? new FcAddressSet(range.Node, names[0], range.Node, names[1])
                : throw new HyperVServiceException("Make the Fibre Channel port names failed: the host did not give two names.");
        }
    }
}
