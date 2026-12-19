using System.Windows.Media;
using System.Windows.Media.Imaging;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.ViewModels;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests of the thumbnail bar of the powered-on virtual machines: which virtual machines show, the mark of the open tab,
/// and the pictures that the bar asks for.
/// </summary>
public sealed class ThumbnailBarTests
{
    /// <summary>
    /// The bar shows the powered-on virtual machines only, in the order of the list. It shows only when at least one
    /// virtual machine is on and the user wants the bar.
    /// </summary>
    [Fact]
    public void Sync_ShowsPoweredOnMachines()
    {
        var bar = new ThumbnailBarViewModel(_ => { });
        VmItemViewModel off = Vm("1", VmState.Off);
        VmItemViewModel running = Vm("2", VmState.Running);
        VmItemViewModel paused = Vm("3", VmState.Paused);
        VmItemViewModel saved = Vm("4", VmState.Saved);

        bar.Sync(new[] { off, saved });
        Assert.Empty(bar.Items);
        Assert.False(bar.IsShown);

        bar.Sync(new[] { off, running, paused, saved });
        Assert.Equal(new[] { running, paused }, bar.Items);
        Assert.True(bar.IsShown);

        bar.ToggleCommand.Execute(null);
        Assert.False(bar.IsShown);
    }

    /// <summary>
    /// A virtual machine that leaves the bar loses its picture.
    /// </summary>
    [Fact]
    public void Sync_ClearsPictureOfRemovedMachine()
    {
        var bar = new ThumbnailBarViewModel(_ => { });
        VmItemViewModel running = Vm("1", VmState.Running);
        bar.Sync(new[] { running });
        running.LiveThumbnail = Picture();

        bar.Sync(Array.Empty<VmItemViewModel>());
        Assert.Null(running.LiveThumbnail);
    }

    /// <summary>
    /// The bar marks the virtual machine of the open tab, and a selected picture opens its tab.
    /// </summary>
    [Fact]
    public void Selected_FollowsTabAndOpensTab()
    {
        var opened = new List<VmItemViewModel>();
        var bar = new ThumbnailBarViewModel(opened.Add);
        VmItemViewModel a = Vm("1", VmState.Running);
        VmItemViewModel b = Vm("2", VmState.Running);
        bar.Sync(new[] { a, b });

        bar.OnTabChanged(a);
        Assert.Same(a, bar.Selected);
        Assert.Empty(opened);

        bar.Selected = b;
        Assert.Equal(new[] { b }, opened);

        bar.OnTabChanged("Home");
        Assert.Null(bar.Selected);
    }

    /// <summary>
    /// A refresh asks for pictures up to the budget. A paused virtual machine with a picture does not get a new one.
    /// </summary>
    [Fact]
    public async Task RefreshAsync_AsksForDuePictures()
    {
        var bar = new ThumbnailBarViewModel(_ => { }, new ThumbnailSchedule(TimeSpan.Zero, budget: 2));
        VmItemViewModel a = Vm("1", VmState.Running);
        VmItemViewModel b = Vm("2", VmState.Paused);
        VmItemViewModel c = Vm("3", VmState.Running);
        bar.Sync(new[] { a, b, c });
        var asked = new List<string>();
        ImageSource picture = Picture();

        Task<ImageSource?> Capture(VmItemViewModel vm)
        {
            asked.Add(vm.Id);
            return Task.FromResult<ImageSource?>(picture);
        }

        DateTime now = DateTime.UtcNow;
        await bar.RefreshAsync(Capture, now);
        await bar.RefreshAsync(Capture, now.AddSeconds(1));
        await bar.RefreshAsync(Capture, now.AddSeconds(2));

        Assert.Equal(new[] { "1", "2", "3", "1", "1", "3" }, asked);
        Assert.Same(picture, b.LiveThumbnail);
    }

    /// <summary>
    /// Makes a virtual machine view model without a host.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="state">The power state.</param>
    /// <returns>The view model.</returns>
    private static VmItemViewModel Vm(string id, VmState state) =>
        new(new VirtualMachine { Id = id, Name = $"VM {id}", State = state, Generation = 2, ProcessorCount = 1, MemoryMB = 1024 });

    /// <summary>
    /// Makes a frozen picture of one pixel.
    /// </summary>
    /// <returns>The picture.</returns>
    private static ImageSource Picture()
    {
        BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr565, null, new byte[2], 2);
        bitmap.Freeze();
        return bitmap;
    }
}
