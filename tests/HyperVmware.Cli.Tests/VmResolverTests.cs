using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for the look-up of virtual machines by name and GUID.
/// </summary>
public sealed class VmResolverTests
{
    /// <summary>Makes a virtual machine record.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The record, with a new GUID.</returns>
    private static VirtualMachine Vm(string name) =>
        new() { Id = Guid.NewGuid().ToString().ToUpperInvariant(), Name = name };

    /// <summary>A name that two virtual machines have is an error that gives both GUIDs.</summary>
    [Fact]
    public void DuplicateNameNeedsGuid()
    {
        VirtualMachine a = Vm("Test"), b = Vm("test");
        var ex = Assert.Throws<CliException>(() => VmResolver.Find([a, b], "TEST"));
        Assert.Contains(a.Id, ex.Message);
        Assert.Contains(b.Id, ex.Message);
        Assert.Same(a, VmResolver.Find([a, b], a.Id.ToLowerInvariant()));
    }

    /// <summary>A name that no virtual machine has is an error.</summary>
    [Fact]
    public void MissingName()
    {
        var ex = Assert.Throws<CliException>(() => VmResolver.Find([Vm("A")], "B"));
        Assert.Equal(ExitCodes.Failure, ex.ExitCode);
        Assert.Contains("\"B\" does not exist", ex.Message);
    }

    /// <summary>A virtual machine whose name looks like a GUID is found by name when no GUID matches.</summary>
    [Fact]
    public void GuidShapedNameFallsBackToName()
    {
        string text = Guid.NewGuid().ToString();
        VirtualMachine vm = Vm(text);
        Assert.Same(vm, VmResolver.Find([Vm("other"), vm], text));
    }
}
