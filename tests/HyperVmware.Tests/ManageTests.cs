using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Manage;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for Rename and Delete from Disk: the service base class and the demo service.
/// The rules and the disk plan have their own tests in HyperVmware.Manage.Tests, which run without WPF.
/// </summary>
public sealed class ManageTests
{
    /// <summary>
    /// The base class refuses a value that is not a GUID and a bad name, and gives the trimmed name to the subclass.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task BaseChecksTheArguments()
    {
        var service = new RecordingManageService();
        var badId = await Assert.ThrowsAsync<HyperVServiceException>(() => service.RenameAsync("not a guid", "Web"));
        Assert.Equal("Select a virtual machine.", badId.Message);

        string id = Guid.NewGuid().ToString();
        var badName = await Assert.ThrowsAsync<HyperVServiceException>(() => service.RenameAsync(id, "   "));
        Assert.Equal("Type a name for the virtual machine.", badName.Message);
        Assert.Null(service.LastVmId);

        await service.RenameAsync(id, "  Web 01  ");
        Assert.Equal(id.ToUpperInvariant(), service.LastVmId);
        Assert.Equal("Web 01", service.LastName);

        await Assert.ThrowsAsync<HyperVServiceException>(() => service.DeleteAsync("x"));
        Assert.Same(VmDeleteResult.Empty, await service.DeleteAsync(id));
    }

    /// <summary>
    /// The base class changes an unexpected error to a message that names the operation.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task BaseWrapsUnexpectedErrors()
    {
        var service = new RecordingManageService { Failure = new InvalidOperationException("Access denied") };
        var rename = await Assert.ThrowsAsync<HyperVServiceException>(() => service.RenameAsync(Guid.NewGuid().ToString(), "Web"));
        Assert.Equal("Cannot rename the virtual machine: Access denied", rename.Message);

        var delete = await Assert.ThrowsAsync<HyperVServiceException>(() => service.DeleteAsync(Guid.NewGuid().ToString()));
        Assert.Equal("Cannot delete the virtual machine: Access denied", delete.Message);
    }

    /// <summary>
    /// In demo mode, Rename changes the sample name and Delete removes the sample from the next read.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoRenameAndDeleteChangeTheList()
    {
        var hyperV = new DemoHyperVService(new HostConnection("demo-manage-test"));
        IReadOnlyList<VirtualMachine> before = await hyperV.GetVirtualMachinesAsync();
        VirtualMachine renamed = before[0];
        VirtualMachine deleted = before[1];
        var service = new DemoVmManageService(TimeSpan.Zero);

        await service.RenameAsync(renamed.Id, "Renamed in demo");
        await service.DeleteAsync(deleted.Id);

        IReadOnlyList<VirtualMachine> after = await hyperV.GetVirtualMachinesAsync();
        Assert.Equal("Renamed in demo", after.Single(v => v.Id == renamed.Id).Name);
        Assert.DoesNotContain(after, v => v.Id == deleted.Id);
        Assert.Equal(before.Count - 1, after.Count);
    }

    /// <summary>
    /// Upgrade Configuration Version checks the GUID, wraps errors, and in demo mode gives the newest version to the sample.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task UpgradeChecksArgumentsAndChangesTheDemoVersion()
    {
        await Assert.ThrowsAsync<HyperVServiceException>(() => new RecordingManageService().UpgradeConfigurationAsync("x"));
        var failing = new RecordingManageService { Failure = new InvalidOperationException("Not supported") };
        var error = await Assert.ThrowsAsync<HyperVServiceException>(() => failing.UpgradeConfigurationAsync(Guid.NewGuid().ToString()));
        Assert.Equal("Cannot upgrade the configuration version: Not supported", error.Message);

        var hyperV = new DemoHyperVService(new HostConnection("demo-upgrade-test"));
        VirtualMachine vm = (await hyperV.GetVirtualMachinesAsync())[0];
        string version = await new DemoVmManageService(TimeSpan.Zero).UpgradeConfigurationAsync(vm.Id);

        Assert.Equal(DemoHyperVService.LatestConfigurationVersion, version);
        Assert.Equal(version, (await hyperV.GetVirtualMachinesAsync()).Single(v => v.Id == vm.Id).ConfigurationVersion);
    }

    /// <summary>
    /// A manage service that keeps the last request, or throws an error, in place of a host.
    /// </summary>
    private sealed class RecordingManageService : VmManageServiceBase
    {
        /// <summary>The error to throw, or null to accept the request.</summary>
        public Exception? Failure { get; init; }

        /// <summary>The virtual machine GUID of the last request.</summary>
        public string? LastVmId { get; private set; }

        /// <summary>The name of the last rename request.</summary>
        public string? LastName { get; private set; }

        /// <summary>
        /// Keeps the request, or throws <see cref="Failure"/>.
        /// </summary>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="name">The new name.</param>
        /// <param name="cancellationToken">Not used.</param>
        /// <returns>A completed task.</returns>
        protected override Task RenameCoreAsync(string vmId, string name, CancellationToken cancellationToken)
        {
            ThrowFailure();
            LastVmId = vmId;
            LastName = name;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Keeps the request, or throws <see cref="Failure"/>.
        /// </summary>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="cancellationToken">Not used.</param>
        /// <returns>An empty result.</returns>
        protected override Task<VmDeleteResult> DeleteCoreAsync(string vmId, CancellationToken cancellationToken)
        {
            ThrowFailure();
            LastVmId = vmId;
            return Task.FromResult(VmDeleteResult.Empty);
        }

        /// <summary>
        /// Keeps the request, or throws <see cref="Failure"/>.
        /// </summary>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="cancellationToken">Not used.</param>
        /// <returns>The version "12.0".</returns>
        protected override Task<string> UpgradeCoreAsync(string vmId, CancellationToken cancellationToken)
        {
            ThrowFailure();
            LastVmId = vmId;
            return Task.FromResult("12.0");
        }

        /// <summary>
        /// Throws <see cref="Failure"/> when it is set.
        /// </summary>
        private void ThrowFailure()
        {
            if (Failure is not null)
            {
                throw Failure;
            }
        }
    }
}
