using HyperVmware.Services;
using Xunit;

namespace HyperVmware.Hosts.Tests;

/// <summary>
/// Tests for the host names and keys of <see cref="HostConnection"/>.
/// </summary>
public class HostConnectionTests
{
    /// <summary>
    /// Makes sure that all the names of this computer are local and have the local key.
    /// </summary>
    /// <param name="name">A name of this computer.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(".")]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData(" localhost ")]
    public void LocalNamesAreLocal(string name)
    {
        var connection = new HostConnection(name);
        Assert.True(connection.IsLocal);
        Assert.Equal(HostConnection.LocalKey, connection.Key);
    }

    /// <summary>
    /// Makes sure that the computer name is local.
    /// </summary>
    [Fact]
    public void MachineNameIsLocal()
    {
        Assert.True(new HostConnection(Environment.MachineName.ToLowerInvariant()).IsLocal);
    }

    /// <summary>
    /// Makes sure that the key of a remote host ignores case and spaces at the ends.
    /// </summary>
    [Fact]
    public void RemoteKeyIgnoresCaseAndSpaces()
    {
        Assert.Equal(new HostConnection("HV-01").Key, new HostConnection(" hv-01 ").Key);
        Assert.NotEqual(new HostConnection("hv-01").Key, new HostConnection("hv-02").Key);
        Assert.False(new HostConnection("hv-01").IsLocal);
        Assert.Equal("hv-01", new HostConnection(" hv-01 ").DisplayName);
    }

    /// <summary>
    /// Makes sure that the text of a connection does not show the password.
    /// </summary>
    [Fact]
    public void ToStringHidesPassword()
    {
        string text = new HostConnection("hv-01", @"LAB\admin", "secret!").ToString();
        Assert.DoesNotContain("secret!", text);
        Assert.Contains("hv-01", text);
    }
}
