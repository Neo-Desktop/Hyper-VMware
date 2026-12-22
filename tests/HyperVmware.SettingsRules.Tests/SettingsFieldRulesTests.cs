using HyperVmware.SettingsRules;
using Xunit;

namespace HyperVmware.SettingsRules.Tests;

/// <summary>
/// Tests the validation rules of <see cref="SettingsFieldRules"/>.
/// </summary>
public class SettingsFieldRulesTests
{
    /// <summary>
    /// IOPS values from zero to the maximum are accepted, and the minimum must not be more than a maximum that is set.
    /// </summary>
    /// <param name="minimum">The minimum IOPS.</param>
    /// <param name="maximum">The maximum IOPS.</param>
    /// <param name="valid">True when the values are correct.</param>
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(100, 0, true)]
    [InlineData(100, 500, true)]
    [InlineData(500, 500, true)]
    [InlineData(600, 500, false)]
    [InlineData(-1, 0, false)]
    [InlineData(0, SettingsFieldRules.MaximumIops + 1, false)]
    public void IopsRules(long minimum, long maximum, bool valid) =>
        Assert.Equal(valid, SettingsFieldRules.ValidateIops(minimum, maximum) is null);

    /// <summary>
    /// Screen sizes must be in the range that Hyper-V accepts.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="valid">True when the size is correct.</param>
    [Theory]
    [InlineData(1920, 1080, true)]
    [InlineData(640, 480, true)]
    [InlineData(7680, 4320, true)]
    [InlineData(639, 480, false)]
    [InlineData(1920, 4321, false)]
    public void ResolutionRules(int width, int height, bool valid) =>
        Assert.Equal(valid, SettingsFieldRules.ValidateResolution(width, height) is null);

    /// <summary>
    /// All the presets are correct sizes.
    /// </summary>
    [Fact]
    public void PresetsAreValid()
    {
        foreach ((int width, int height) in SettingsFieldRules.ResolutionPresets)
        {
            Assert.Null(SettingsFieldRules.ValidateResolution(width, height));
        }
    }

    /// <summary>
    /// The NUMA values must be in their ranges, and the memory must be a multiple of 2 MB.
    /// </summary>
    [Fact]
    public void NumaRules()
    {
        Assert.Null(SettingsFieldRules.ValidateNumaProcessors(16, 1, 240));
        Assert.NotNull(SettingsFieldRules.ValidateNumaProcessors(0, 1, 240));
        Assert.NotNull(SettingsFieldRules.ValidateNumaProcessors(16, 0, 240));
        Assert.NotNull(SettingsFieldRules.ValidateNumaProcessors(241, 1, 240));
        Assert.Null(SettingsFieldRules.ValidateNumaProcessors(241, 1, 2048));
        Assert.Null(SettingsFieldRules.ValidateNumaMemory(65536, 1048576));
        Assert.NotNull(SettingsFieldRules.ValidateNumaMemory(1048578, 1048576));
        Assert.NotNull(SettingsFieldRules.ValidateNumaMemory(63, 1048576));
        Assert.NotNull(SettingsFieldRules.ValidateNumaMemory(1025, 1048576));
    }

    /// <summary>
    /// The node count is the larger of the counts for the processors and for the memory.
    /// </summary>
    /// <param name="processors">The virtual processors.</param>
    /// <param name="memoryMB">The memory in megabytes.</param>
    /// <param name="perNode">The processors in a node.</param>
    /// <param name="memoryPerNode">The memory in a node.</param>
    /// <param name="expected">The node count.</param>
    [Theory]
    [InlineData(4, 4096, 16, 65536, 1)]
    [InlineData(32, 4096, 16, 65536, 2)]
    [InlineData(4, 100000, 16, 65536, 2)]
    [InlineData(17, 4096, 16, 65536, 2)]
    [InlineData(4, 4096, 0, 65536, 1)]
    public void NumaNodeCount(int processors, long memoryMB, int perNode, long memoryPerNode, int expected) =>
        Assert.Equal(expected, SettingsFieldRules.NumaNodeCount(processors, memoryMB, perNode, memoryPerNode));

    /// <summary>
    /// The bandwidth weight is from 0 to 100, and a VLAN identifier is from 1 to 4094.
    /// </summary>
    [Fact]
    public void WeightAndVlanRules()
    {
        Assert.Null(SettingsFieldRules.ValidateBandwidthWeight(0));
        Assert.Null(SettingsFieldRules.ValidateBandwidthWeight(100));
        Assert.NotNull(SettingsFieldRules.ValidateBandwidthWeight(101));
        Assert.Null(SettingsFieldRules.ValidateVlanId(4094, "VLAN"));
        Assert.NotNull(SettingsFieldRules.ValidateVlanId(0, "VLAN"));
    }
}
