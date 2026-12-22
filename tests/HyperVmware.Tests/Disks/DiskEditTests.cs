using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Models.Disks;
using HyperVmware.Services;
using HyperVmware.Services.Disks;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;

namespace HyperVmware.Tests.Disks;

/// <summary>
/// Tests for the operations on any disk file of a host: open, make, resize, merge and connect a parent.
/// They use <see cref="DemoVirtualDiskService"/>, so they test the checks of the service base class and the dialog.
/// </summary>
public sealed class DiskEditTests
{
    private const long Gigabyte = 1L << 30;
    private const string Parent = @"D:\VMs\base.vhdx";
    private const string Child = @"D:\VMs\child.vhdx";

    /// <summary>
    /// Makes a demo service with a differencing disk and its parent.
    /// </summary>
    /// <param name="references">The disks that virtual machines use.</param>
    /// <returns>The service.</returns>
    private static async Task<DemoVirtualDiskService> ServiceWithChildAsync(params VmDiskReference[] references)
    {
        var service = new DemoVirtualDiskService(TimeSpan.Zero, references);
        await service.CreateAsync(new VirtualDiskCreation(Parent, VirtualDiskType.Dynamic, 60 * Gigabyte));
        await service.CreateAsync(new VirtualDiskCreation(Child, VirtualDiskType.Differencing, 0, Parent));
        return service;
    }

    /// <summary>A differencing disk gets the size and the path of its parent. A file that exists is not replaced.</summary>
    [Fact]
    public async Task CreateMakesDisks()
    {
        DemoVirtualDiskService service = await ServiceWithChildAsync();
        VirtualDiskInfo child = await service.GetInfoAsync(Child);
        Assert.Equal(VirtualDiskType.Differencing, child.Type);
        Assert.Equal(Parent, child.ParentPath);
        Assert.Equal(60 * Gigabyte, child.MaxInternalSize);

        await Assert.ThrowsAsync<HyperVServiceException>(() => service.CreateAsync(new VirtualDiskCreation(Parent, VirtualDiskType.Fixed, Gigabyte)));
    }

    /// <summary>The creation rules refuse incorrect paths, sizes and parents.</summary>
    /// <param name="path">The new file.</param>
    /// <param name="type">The type.</param>
    /// <param name="gigabytes">The size in GB.</param>
    /// <param name="parent">The parent.</param>
    /// <param name="permitted">True when the rules must permit the request.</param>
    [Theory]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Dynamic, 65536, null, true)]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Dynamic, 65537, null, false)]
    [InlineData(@"D:\a.vhd", VirtualDiskType.Fixed, 2040, null, true)]
    [InlineData(@"D:\a.vhd", VirtualDiskType.Fixed, 2041, null, false)]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Fixed, 0, null, false)]
    [InlineData(@"D:\a.avhdx", VirtualDiskType.Dynamic, 10, null, false)]
    [InlineData(@"D:\a.vhds", VirtualDiskType.Dynamic, 10, null, false)]
    [InlineData("", VirtualDiskType.Dynamic, 10, null, false)]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Differencing, 0, @"D:\b.avhdx", true)]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Differencing, 0, @"D:\b.vhd", false)]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Differencing, 0, @"d:\A.vhdx", false)]
    [InlineData(@"D:\a.vhdx", VirtualDiskType.Differencing, 0, null, false)]
    public void CreateRules(string path, VirtualDiskType type, long gigabytes, string? parent, bool permitted) =>
        Assert.Equal(permitted, VirtualDiskRules.CreateProblem(new VirtualDiskCreation(path, type, gigabytes * Gigabyte, parent)) is null);

    /// <summary>The resize rules follow the limits of Hyper-V for each format and type.</summary>
    /// <param name="path">The disk.</param>
    /// <param name="format">The format.</param>
    /// <param name="type">The type.</param>
    /// <param name="gigabytes">The new size. The disk has 60 GB and can shrink to 20 GB.</param>
    /// <param name="permitted">True when the rules must permit the size.</param>
    [Theory]
    [InlineData(@"D:\a.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Differencing, 80, true)]
    [InlineData(@"D:\a.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic, 20, true)]
    [InlineData(@"D:\a.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic, 19, false)]
    [InlineData(@"D:\a.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic, 60, false)]
    [InlineData(@"D:\a.vhd", VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic, 80, true)]
    [InlineData(@"D:\a.vhd", VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic, 40, false)]
    [InlineData(@"D:\a.vhd", VirtualDiskFormat.Vhd, VirtualDiskType.Differencing, 80, false)]
    [InlineData(@"D:\a.avhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Differencing, 80, false)]
    [InlineData(@"D:\a.vhds", VirtualDiskFormat.VhdSet, VirtualDiskType.Dynamic, 80, false)]
    public void ResizeRules(string path, VirtualDiskFormat format, VirtualDiskType type, long gigabytes, bool permitted)
    {
        var disk = new VirtualDiskInfo(path, format, type, 60 * Gigabyte, Gigabyte, null) { MinInternalSize = 20 * Gigabyte };
        Assert.Equal(permitted, VirtualDiskRules.ResizeProblem(disk, gigabytes * Gigabyte) is null);
    }

    /// <summary>The size of a disk changes, but not the size of a disk that is the parent of a linked clone.</summary>
    [Fact]
    public async Task ResizeRefusesAParentDisk()
    {
        DemoVirtualDiskService service = await ServiceWithChildAsync(new VmDiskReference(new DiskUser("1", "Clone"), Child));
        VirtualDiskInfo child = await service.ResizeAsync(Child, 80 * Gigabyte);
        Assert.Equal(80 * Gigabyte, child.MaxInternalSize);

        var error = await Assert.ThrowsAsync<HyperVServiceException>(() => service.ResizeAsync(Parent, 80 * Gigabyte));
        Assert.Contains("Clone", error.Message);
    }

    /// <summary>A merge writes into the parent. It is refused when a virtual machine uses the parent or a different child of it.</summary>
    [Fact]
    public async Task MergeRefusesDisksInUse()
    {
        DemoVirtualDiskService service = await ServiceWithChildAsync();
        Assert.Equal(Parent, (await service.MergeAsync(Child)).Path);
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.MergeAsync(Parent));

        const string Sibling = @"D:\VMs\sibling.vhdx";
        service = await ServiceWithChildAsync(new VmDiskReference(new DiskUser("1", "Sibling VM"), Sibling));
        await service.CreateAsync(new VirtualDiskCreation(Sibling, VirtualDiskType.Differencing, 0, Parent));
        var error = await Assert.ThrowsAsync<HyperVServiceException>(() => service.MergeAsync(Child));
        Assert.Contains("Sibling VM", error.Message);
    }

    /// <summary>A disk connects to a parent at a new path, but not to its own child.</summary>
    [Fact]
    public async Task ReconnectChecksTheChain()
    {
        DemoVirtualDiskService service = await ServiceWithChildAsync();
        VirtualDiskInfo child = await service.ReconnectAsync(Child, @" D:\Moved\base.vhdx ", ignoreMismatch: false);
        Assert.Equal(@"D:\Moved\base.vhdx", child.ParentPath);

        await Assert.ThrowsAsync<HyperVServiceException>(() => service.ReconnectAsync(@"D:\Moved\base.vhdx", Child, ignoreMismatch: false));
    }

    /// <summary>The dialog of a host starts empty, opens a disk and its parent one time each, and keeps them after Refresh.</summary>
    [Fact]
    public async Task HostDialogOpensDisks()
    {
        var dialog = new DiskUtilitiesViewModel(await ServiceWithChildAsync(), new FakePrompt(true), "HOST1");
        await dialog.LoadAsync();
        Assert.Empty(dialog.Disks);
        Assert.False(dialog.HasVirtualMachine);

        await dialog.OpenAsync(@"D:\setup.iso");
        Assert.True(dialog.HasError);

        await dialog.OpenAsync(Child);
        Assert.Equal("No virtual machine", dialog.SelectedDisk!.UseText);
        Assert.Null(dialog.MergeProblem);
        await dialog.OpenAsync(dialog.SelectedDisk.Info!.ParentPath);
        Assert.Equal(Parent, dialog.SelectedDisk.Path);
        await dialog.OpenAsync(Child.ToUpperInvariant());
        Assert.Equal(2, dialog.Disks.Count);

        await dialog.LoadAsync();
        Assert.Equal(2, dialog.Disks.Count);
        Assert.Equal(Child, dialog.SelectedDisk.Path);
    }

    /// <summary>A disk of a virtual machine can be examined in the host dialog, but not changed.</summary>
    [Fact]
    public async Task HostDialogDoesNotChangeADiskInUse()
    {
        var dialog = new DiskUtilitiesViewModel(
            await ServiceWithChildAsync(new VmDiskReference(new DiskUser("1", "Web01"), Child)), new FakePrompt(true), "HOST1");
        await dialog.OpenAsync(Child);

        Assert.Equal("Web01", dialog.SelectedDisk!.UseText);
        Assert.Contains("Web01", dialog.CompactProblem);
        Assert.False(dialog.ReconnectCommand.CanExecute(null));

        // The parent can be mounted read-only, but not read/write.
        await dialog.OpenAsync(Parent);
        Assert.Null(dialog.MountProblem);
        dialog.MountReadOnly = false;
        Assert.NotNull(dialog.MountProblem);
    }

    /// <summary>A merge needs the consent of the user. Then the parent takes the place of the child in the list.</summary>
    /// <param name="agree">The answer of the user.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergeAsksTheUser(bool agree)
    {
        var dialog = new DiskUtilitiesViewModel(await ServiceWithChildAsync(), new FakePrompt(agree), "HOST1");
        await dialog.OpenAsync(Child);
        await dialog.MergeAsync();

        Assert.False(dialog.HasError);
        Assert.Equal(agree ? Parent : Child, Assert.Single(dialog.Disks).Path);
    }

    /// <summary>The size box changes the size of the selected disk.</summary>
    [Fact]
    public async Task DialogResizes()
    {
        var dialog = new DiskUtilitiesViewModel(await ServiceWithChildAsync(), new FakePrompt(true), "HOST1");
        await dialog.OpenAsync(Child);
        Assert.Equal("60", dialog.NewSizeText);
        Assert.NotNull(dialog.ResizeProblem);

        dialog.NewSizeText = "100";
        await dialog.ResizeAsync();
        Assert.Equal(100 * Gigabyte, dialog.SelectedDisk!.Info!.MaxInternalSize);
    }

    /// <summary>A disk without its parent goes into the list with its problem, and only the parent connection is permitted.</summary>
    [Fact]
    public async Task BrokenDiskCanConnectItsParent()
    {
        var dialog = new DiskUtilitiesViewModel(new BrokenDiskService(), new FakePrompt(true), "HOST1");
        await dialog.OpenAsync(Child);
        Assert.NotNull(dialog.SelectedDisk!.ErrorText);
        Assert.NotNull(dialog.CompactProblem);

        dialog.NewParentPath = @"D:\Moved\base.vhdx";
        Assert.Null(dialog.ReconnectProblem);
        await dialog.ReconnectAsync();
        Assert.False(dialog.HasError);
        Assert.Null(dialog.SelectedDisk.ErrorText);
        Assert.Equal(@"D:\Moved\base.vhdx", dialog.SelectedDisk.Info!.ParentPath);
    }

    /// <summary>The New Virtual Disk dialog makes a disk and gives it to the caller.</summary>
    [Fact]
    public async Task NewDiskDialogMakesADisk()
    {
        var dialog = new NewDiskViewModel(new DemoVirtualDiskService(TimeSpan.Zero)) { SizeText = "abc", Path = @"D:\new.vhdx" };
        Assert.NotNull(dialog.Problem);
        dialog.SizeText = "10";
        dialog.IsFixed = true;
        Assert.Null(dialog.Problem);

        await dialog.StartAsync();
        Assert.True(dialog.IsDone);
        Assert.Equal(VirtualDiskType.Fixed, dialog.Created!.Type);
        Assert.Equal(10 * Gigabyte, dialog.Created.MaxInternalSize);
    }

    /// <summary>
    /// A prompt that gives a fixed answer.
    /// </summary>
    /// <param name="answer">The answer.</param>
    internal sealed class FakePrompt(bool answer) : IUserPrompt
    {
        /// <inheritdoc />
        public bool Confirm(string title, string text) => answer;

        /// <inheritdoc />
        public void Inform(string title, string text)
        {
        }

        /// <inheritdoc />
        public void ShowError(string title, string text)
        {
        }
    }

    /// <summary>
    /// A service whose child disk has no parent file until the user connects one.
    /// </summary>
    private sealed class BrokenDiskService : IVirtualDiskService
    {
        private readonly DemoVirtualDiskService _inner = new(TimeSpan.Zero);
        private bool _connected;

        /// <inheritdoc />
        public Task<VirtualDiskInfo> GetInfoAsync(string path, CancellationToken cancellationToken = default) =>
            _connected ? _inner.GetInfoAsync(path, cancellationToken) : throw new HyperVServiceException("The parent is not there.");

        /// <inheritdoc />
        public Task<VirtualDiskUse> GetUseAsync(string path, CancellationToken cancellationToken = default) => _inner.GetUseAsync(path, cancellationToken);

        /// <inheritdoc />
        public Task<VirtualDiskInfo> ReconnectAsync(string path, string parentPath, bool ignoreMismatch, CancellationToken cancellationToken = default)
        {
            _connected = true;
            return _inner.ReconnectAsync(path, parentPath, ignoreMismatch, cancellationToken);
        }

        /// <inheritdoc />
        public Task<VirtualDiskInfo> CompactAsync(string path, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public Task<VirtualDiskInfo> ConvertAsync(VirtualDiskConversion conversion, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public Task<VirtualDiskInfo> CreateAsync(VirtualDiskCreation creation, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public Task<VirtualDiskInfo> ResizeAsync(string path, long sizeBytes, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public Task<VirtualDiskInfo> MergeAsync(string path, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <inheritdoc />
        public Task<VirtualDiskMount> MountAsync(string path, bool readOnly, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task UnmountAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
