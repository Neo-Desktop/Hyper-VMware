using HyperVmware.Services.Snapshots;

namespace HyperVmware.Tests.Snapshots;

/// <summary>
/// Tests for <see cref="SnapshotWmiText"/>.
/// </summary>
public class SnapshotWmiTextTests
{
    private const string Id = "5D3B0E5E-1F2A-4C3D-9E8F-0A1B2C3D4E5F";

    /// <summary>
    /// Makes sure that the GUID comes from the Parent object path of a Msvm_VirtualSystemSettingData.
    /// </summary>
    [Fact]
    public void FromObjectPath_ReadsInstanceId()
    {
        string path = $"\\\\HOST\\root\\virtualization\\v2:Msvm_VirtualSystemSettingData.InstanceID=\"Microsoft:{Id.ToLowerInvariant()}\"";

        Assert.Equal(Id, SnapshotWmiText.FromObjectPath(path));
    }

    /// <summary>
    /// Makes sure that values without a checkpoint InstanceID give null.
    /// </summary>
    /// <param name="path">The value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Msvm_ComputerSystem.Name=\"x\"")]
    [InlineData("Msvm_VirtualSystemSettingData.InstanceID=\"Microsoft:not-a-guid\"")]
    [InlineData("Msvm_VirtualSystemSettingData.InstanceID=\"Microsoft:5D3B0E5E")]
    public void FromObjectPath_GivesNullForOtherValues(string? path)
    {
        Assert.Null(SnapshotWmiText.FromObjectPath(path));
    }

    /// <summary>
    /// Makes sure that an InstanceID goes to a GUID and back.
    /// </summary>
    [Fact]
    public void InstanceId_RoundTrips()
    {
        string instanceId = SnapshotWmiText.ToInstanceId(Guid.Parse(Id));

        Assert.Equal("Microsoft:" + Id, instanceId);
        Assert.Equal(Id, SnapshotWmiText.FromInstanceId(instanceId));
        Assert.Null(SnapshotWmiText.FromInstanceId("Other:" + Id));
    }
}
