using HyperVmware.Services.Hosts;
using Xunit;

namespace HyperVmware.Hosts.Tests;

/// <summary>
/// Tests for the item names and the memory store of the credential stores.
/// </summary>
public class CredentialStoreTests
{
    /// <summary>
    /// Makes sure that all the names of one host give the same item name.
    /// </summary>
    [Fact]
    public void TargetUsesHostKey()
    {
        Assert.Equal("HyperVmware:hv-01", CredentialStoreBase.TargetFor(" HV-01 "));
        Assert.Equal(CredentialStoreBase.TargetFor("localhost"), CredentialStoreBase.TargetFor("."));
    }

    /// <summary>
    /// Makes sure that a password reads back only for the same user, and that delete removes it.
    /// </summary>
    [Fact]
    public void MemoryStoreReadWriteDelete()
    {
        ICredentialStore store = new MemoryCredentialStore();
        store.Write("hv-01", @"LAB\admin", "pw1");

        Assert.Equal("pw1", store.Read("HV-01", @"lab\ADMIN"));
        Assert.Null(store.Read("hv-01", "other"));
        Assert.Null(store.Read("hv-02", @"LAB\admin"));

        store.Write("hv-01", @"LAB\admin", "pw2");
        Assert.Equal("pw2", store.Read("hv-01", @"LAB\admin"));

        store.Delete("hv-01");
        Assert.Null(store.Read("hv-01", @"LAB\admin"));
        store.Delete("hv-01");
    }
}
