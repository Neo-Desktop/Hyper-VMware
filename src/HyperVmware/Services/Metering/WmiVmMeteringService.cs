using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Metering;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Metering;

/// <summary>
/// Reads and controls Hyper-V resource metering through WMI (namespace root\virtualization\v2).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>On, off and reset use Msvm_MetricService.ControlMetrics with the Msvm_ComputerSystem of the virtual machine as
/// Subject and no Definition, so that the operation applies to all the metrics of the virtual machine.</item>
/// <item>The read uses four host-wide queries for all the virtual machines: Msvm_MetricDefForME (the on or off state),
/// Msvm_MetricForME (the element of each value), Msvm_BaseMetricValue (the values, with the
/// Msvm_AggregationMetricValue subclass) and Msvm_EthernetSwitchPortAclSettingData with Action = Meter (the remote
/// address of each network value). <see cref="MeteringReportBuilder"/> joins the rows.
/// A read for one virtual machine for each query would need four queries for each virtual machine.</item>
/// </list>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmMeteringService : VmMeteringServiceBase
{
    /// <summary>The Action value of a port rule that counts traffic (Meter).</summary>
    private const int AclMeter = 3;

    private readonly HostConnection _connection;
    private readonly object _scopeLock = new();
    private ManagementScope? _scope;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmMeteringService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task<IReadOnlyDictionary<string, VmMeteringReport>> GetReportsCoreAsync(string[] vmIds, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            var states = new List<MeteringStateRow>();
            foreach (ManagementObject link in WmiSession.Query(scope, "SELECT Antecedent, MetricCollectionEnabled FROM Msvm_MetricDefForME"))
            {
                using (link)
                {
                    states.Add(new MeteringStateRow(link["Antecedent"] as string ?? string.Empty, WmiSession.ToUInt16(link["MetricCollectionEnabled"])));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            var elementOfValue = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ManagementObject link in WmiSession.Query(scope, "SELECT Antecedent, Dependent FROM Msvm_MetricForME"))
            {
                using (link)
                {
                    if (link["Dependent"] is string value && WmiText.ReadPathKey(value, "InstanceID") is { } id && link["Antecedent"] is string element)
                    {
                        elementOfValue[id] = element;
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            var values = new List<MeteringValueRow>();
            foreach (ManagementObject value in WmiSession.Query(scope, "SELECT * FROM Msvm_BaseMetricValue"))
            {
                using (value)
                {
                    if (value["InstanceID"] is string id && elementOfValue.TryGetValue(id, out string? element))
                    {
                        values.Add(new MeteringValueRow(
                            element,
                            value["ElementName"] as string,
                            value["MetricValue"] as string,
                            HasProperty(value, "AggregationDuration") ? value["AggregationDuration"] as string : null));
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            var acls = new List<MeteringAclRow>();
            string aclQuery = "SELECT InstanceID, RemoteIPAddress, RemoteIPAddressPrefixLength FROM Msvm_EthernetSwitchPortAclSettingData WHERE Action = " + AclMeter;
            foreach (ManagementObject acl in WmiSession.Query(scope, aclQuery))
            {
                using (acl)
                {
                    if (acl["InstanceID"] is string id && acl["RemoteIPAddress"] is string address)
                    {
                        acls.Add(new MeteringAclRow(id, address, Convert.ToInt32(acl["RemoteIPAddressPrefixLength"] ?? 0)));
                    }
                }
            }

            return MeteringReportBuilder.Build(vmIds, states, values, acls);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task ControlCoreAsync(string vmId, ushort operation, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject system = WmiSession.First(scope, $"SELECT * FROM Msvm_ComputerSystem WHERE Name = '{vmId}'")
                ?? throw new HyperVServiceException("The virtual machine does not exist. Another user or program possibly deleted it.");
            using ManagementObject service = WmiSession.First(scope, "SELECT * FROM Msvm_MetricService")
                ?? throw new HyperVServiceException("The host does not have the Hyper-V service Msvm_MetricService.");

            WmiMethodRunner.Invoke(
                service,
                "ControlMetrics",
                new Dictionary<string, object?>
                {
                    ["Subject"] = system.Path.Path,
                    ["Definition"] = null,
                    ["MetricCollectionEnabled"] = operation,
                },
                "Resource metering",
                null,
                0,
                100,
                cancellationToken).Dispose();
        }, cancellationToken);

    /// <summary>
    /// Tells if a WMI object has a property. A query of a base class gives objects of its subclasses with more properties.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>True when the object has the property.</returns>
    private static bool HasProperty(ManagementBaseObject value, string name)
    {
        foreach (PropertyData property in value.Properties)
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the connected scope. Connects the first time.
    /// </summary>
    /// <returns>The connected scope.</returns>
    private ManagementScope Scope()
    {
        lock (_scopeLock)
        {
            return _scope ??= WmiConnector.Connect(_connection, WmiConnector.VirtualizationNamespace);
        }
    }
}
