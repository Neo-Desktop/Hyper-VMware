using HyperVmware.Metering;
using Xunit;

namespace HyperVmware.Metering.Tests;

/// <summary>
/// Tests of <see cref="MeteringReportBuilder"/> with rows in the form that the WMI queries give.
/// </summary>
public sealed class MeteringReportBuilderTests
{
    private const string Vm = "9B6C5A3E-1F2D-4C5B-8A7E-0D1C2B3A4F5E";
    private const string Other = "11111111-2222-3333-4444-555555555555";

    /// <summary>
    /// Makes the WMI path of a computer system.
    /// </summary>
    /// <param name="id">The GUID.</param>
    /// <returns>The path.</returns>
    internal static string SystemPath(string id) =>
        $"\\\\HV\\root\\virtualization\\v2:Msvm_ComputerSystem.CreationClassName=\"Msvm_ComputerSystem\",Name=\"{id}\"";

    /// <summary>
    /// Makes the WMI path of a port rule of a virtual machine.
    /// </summary>
    /// <param name="id">The virtual machine GUID.</param>
    /// <param name="rule">The rule number.</param>
    /// <returns>The path.</returns>
    internal static string AclPath(string id, int rule) =>
        $"\\\\HV\\root\\virtualization\\v2:Msvm_EthernetSwitchPortAclSettingData.InstanceID=\"{AclId(id, rule)}\"";

    /// <summary>
    /// Makes the InstanceID of a port rule. WMI paths double the backslash.
    /// </summary>
    /// <param name="id">The virtual machine GUID.</param>
    /// <param name="rule">The rule number.</param>
    /// <returns>The InstanceID as it is in a path.</returns>
    private static string AclId(string id, int rule) => $"Microsoft:{id}\\\\C3D2\\\\{rule}";

    /// <summary>The value names give the value types, with and without the "Aggregated" prefix.</summary>
    [Theory]
    [InlineData("Aggregated Average CPU Utilization", MeteringMetric.AverageCpu)]
    [InlineData("Average CPU Utilization", MeteringMetric.AverageCpu)]
    [InlineData("Aggregated Average Memory Utilization", MeteringMetric.AverageMemory)]
    [InlineData("Aggregated Minimum Memory Utilization", MeteringMetric.MinimumMemory)]
    [InlineData("Aggregated Maximum Memory Utilization", MeteringMetric.MaximumMemory)]
    [InlineData("Maximum Disk Allocation", MeteringMetric.DiskAllocation)]
    [InlineData("Aggregated Disk Data Read", MeteringMetric.DiskRead)]
    [InlineData("Aggregated Disk Data Written", MeteringMetric.DiskWritten)]
    [InlineData("Aggregated Normalized I/O Count", MeteringMetric.NormalizedIo)]
    [InlineData("Filtered Incoming Network Traffic", MeteringMetric.NetworkIn)]
    [InlineData("Filtered Outgoing Network Traffic", MeteringMetric.NetworkOut)]
    [InlineData("Average Disk Latency", MeteringMetric.Unknown)]
    [InlineData(null, MeteringMetric.Unknown)]
    public void ClassifyFindsTheType(string? name, MeteringMetric expected) =>
        Assert.Equal(expected, MeteringReportBuilder.Classify(name));

    /// <summary>The paths give the virtual machine of the system and of its devices.</summary>
    [Fact]
    public void VmIdOfReadsSystemsAndDevices()
    {
        Assert.Equal(Vm, MeteringReportBuilder.VmIdOf(SystemPath(Vm.ToLowerInvariant()), out bool system));
        Assert.True(system);
        Assert.Equal(Vm, MeteringReportBuilder.VmIdOf(AclPath(Vm, 1), out system));
        Assert.False(system);
        Assert.Null(MeteringReportBuilder.VmIdOf("\\\\HV\\root\\virtualization\\v2:Msvm_ComputerSystem.Name=\"HV\"", out _));
        Assert.Null(MeteringReportBuilder.VmIdOf(null, out _));
    }

    /// <summary>A CIM interval gives a time span; a bad text gives false.</summary>
    [Fact]
    public void IntervalParses()
    {
        Assert.True(MeteringReportBuilder.TryParseInterval("00000001030405.500000:000", out TimeSpan span));
        Assert.Equal(new TimeSpan(1, 3, 4, 5, 500), span);
        Assert.False(MeteringReportBuilder.TryParseInterval("20261219120000.000000+000", out _));
        Assert.False(MeteringReportBuilder.TryParseInterval("short", out _));
    }

    /// <summary>The builder joins the state, the values and the rules for each virtual machine.</summary>
    [Fact]
    public void BuildJoinsAllRows()
    {
        var states = new[]
        {
            new MeteringStateRow(SystemPath(Vm), 2),
            new MeteringStateRow(SystemPath(Other), 3),
        };
        var values = new[]
        {
            new MeteringValueRow(SystemPath(Vm), "Aggregated Average CPU Utilization", "850", "00000000020000.000000:000"),
            new MeteringValueRow(SystemPath(Vm), "Aggregated Average Memory Utilization", "2048", null),
            new MeteringValueRow(SystemPath(Vm), "Aggregated Minimum Memory Utilization", "1024", null),
            new MeteringValueRow(SystemPath(Vm), "Aggregated Maximum Memory Utilization", "4096", null),
            new MeteringValueRow(SystemPath(Vm), "Maximum Disk Allocation", "40960", null),
            new MeteringValueRow(AclPath(Vm, 1), "Filtered Incoming Network Traffic", "100", null),
            new MeteringValueRow(AclPath(Vm, 2), "Filtered Outgoing Network Traffic", "40", null),
            new MeteringValueRow(AclPath(Vm, 3), "Filtered Incoming Network Traffic", "5", null),
            new MeteringValueRow(SystemPath(Vm), "Aggregated Average CPU Utilization", "not a number", null),
            new MeteringValueRow(SystemPath(Other), "Aggregated Average CPU Utilization", "1", null),
        };
        var acls = new[]
        {
            new MeteringAclRow($"Microsoft:{Vm}\\C3D2\\1", "0.0.0.0", 0),
            new MeteringAclRow($"Microsoft:{Vm}\\C3D2\\2", "0.0.0.0", 0),
            new MeteringAclRow($"Microsoft:{Vm}\\C3D2\\3", "::", 0),
        };

        IReadOnlyDictionary<string, VmMeteringReport> reports = MeteringReportBuilder.Build(new[] { Vm, Other }, states, values, acls);

        VmMeteringReport report = reports[Vm];
        Assert.True(report.Enabled);
        Assert.Equal(TimeSpan.FromHours(2), report.Duration);
        Assert.Equal(850, report.AverageCpuMhz);
        Assert.Equal(2048, report.AverageMemoryMegabytes);
        Assert.Equal(1024, report.MinimumMemoryMegabytes);
        Assert.Equal(4096, report.MaximumMemoryMegabytes);
        Assert.Equal(40960, report.TotalDiskMegabytes);
        Assert.Null(report.DiskReadMegabytes);
        Assert.Equal(new[] { new MeteredTraffic("0.0.0.0/0", 100, 40), new MeteredTraffic("::/0", 5, 0) }, report.Network);
        Assert.Equal(105, report.TotalInboundMegabytes);

        Assert.False(reports[Other].Enabled);
    }

    /// <summary>Without a system value, the values of the devices are added. A system value has priority.</summary>
    [Fact]
    public void DeviceValuesAreAddedWhenTheSystemHasNone()
    {
        string disk1 = $"\\\\HV\\root\\virtualization\\v2:Msvm_StorageAllocationSettingData.InstanceID=\"Microsoft:{Vm}\\\\D1\"";
        string disk2 = $"\\\\HV\\root\\virtualization\\v2:Msvm_StorageAllocationSettingData.InstanceID=\"Microsoft:{Vm}\\\\D2\"";
        var values = new[]
        {
            new MeteringValueRow(disk1, "Aggregated Disk Data Read", "10", null),
            new MeteringValueRow(disk2, "Aggregated Disk Data Read", "15", null),
            new MeteringValueRow(disk1, "Maximum Disk Allocation", "100", null),
            new MeteringValueRow(SystemPath(Vm), "Maximum Disk Allocation", "300", null),
        };

        VmMeteringReport report = MeteringReportBuilder.Build(new[] { Vm }, Array.Empty<MeteringStateRow>(), values, Array.Empty<MeteringAclRow>())[Vm];

        Assert.Equal(25, report.DiskReadMegabytes);
        Assert.Equal(300, report.TotalDiskMegabytes);
    }
}
