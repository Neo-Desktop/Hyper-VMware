using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the floppy drive of a generation 1 virtual machine: the settings page, the change plan and the demo service.
/// </summary>
public sealed class FloppyTests
{
    private const string ImagePath = @"D:\Floppy\drivers.vfd";

    /// <summary>
    /// A generation 1 virtual machine has a Floppy page. A generation 2 virtual machine has no floppy drive.
    /// </summary>
    [Fact]
    public void FloppyPageOnlyForGeneration1()
    {
        Assert.Single(new VmSettingsEditor(TestData.Settings(TestData.Gen1Off)).HardwarePages.OfType<FloppyDrivePageViewModel>());
        Assert.Empty(new VmSettingsEditor(TestData.Settings(TestData.Gen2Off)).HardwarePages.OfType<FloppyDrivePageViewModel>());
        Assert.Null(TestData.Settings(TestData.Gen2Off).Floppy);
    }

    /// <summary>
    /// The Floppy page comes after the CD/DVD drive and before the network adapter, as in VMware Workstation.
    /// </summary>
    [Fact]
    public void FloppyPageFollowsDvdDrive()
    {
        var pages = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off)).HardwarePages.ToList();
        int floppy = pages.FindIndex(p => p is FloppyDrivePageViewModel);
        Assert.True(floppy > pages.FindIndex(p => p is DvdDrivePageViewModel));
        Assert.True(floppy < pages.FindIndex(p => p is NetworkAdapterPageViewModel));
    }

    /// <summary>
    /// An empty drive shows "Empty". A file that the user selects goes into the plan as a media change.
    /// </summary>
    [Fact]
    public void InsertImageGoesIntoPlan()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        FloppyDrivePageViewModel page = editor.HardwarePages.OfType<FloppyDrivePageViewModel>().Single();
        Assert.Equal("Empty", page.Summary);

        page.HasMedia = true;
        page.MediaPath = ImagePath;

        Assert.Equal("Using file drivers.vfd", page.Summary);
        Assert.Empty(editor.Validate());
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(editor.Original, editor.Build());
        Assert.False(plan.IsEmpty);
        Assert.Equal(ImagePath, plan.ChangedFloppy!.Value.New.MediaPath);
        Assert.False(plan.ChangedFloppy.Value.New.CreateNew);
    }

    /// <summary>
    /// The page refuses an empty path and a file that is not a .vfd file.
    /// </summary>
    /// <param name="path">The path that the user types.</param>
    [Theory]
    [InlineData("")]
    [InlineData(@"D:\ISO\setup.iso")]
    public void WrongPathIsRefused(string path)
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        FloppyDrivePageViewModel page = editor.HardwarePages.OfType<FloppyDrivePageViewModel>().Single();
        page.HasMedia = true;
        page.MediaPath = path;
        Assert.True(page.HasError);
    }

    /// <summary>
    /// A new floppy disk cannot use the path of the file in the drive, because Hyper-V does not overwrite a file.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task NewImageNeedsNewPath()
    {
        var service = TestData.Service();
        await InsertAsync(service, ImagePath, createNew: false);

        var editor = new VmSettingsEditor(await service.GetSettingsAsync(TestData.Gen1Off.Id));
        FloppyDrivePageViewModel page = editor.HardwarePages.OfType<FloppyDrivePageViewModel>().Single();
        page.CreateNew = true;
        Assert.True(page.HasError);

        page.MediaPath = @"D:\Floppy\new.vfd";
        Assert.False(page.HasError);
        Assert.Equal("New file new.vfd", page.Summary);
    }

    /// <summary>
    /// The host makes the new file and keeps the path. The next read shows the file in the drive and no new-file request.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task CreateNewImageIsStored()
    {
        var service = TestData.Service();
        await InsertAsync(service, ImagePath, createNew: true);

        FloppyDriveSettings stored = (await service.GetSettingsAsync(TestData.Gen1Off.Id)).Floppy!;
        Assert.Equal(ImagePath, stored.MediaPath);
        Assert.NotNull(stored.MediaId);
        Assert.False(stored.CreateNew);
    }

    /// <summary>
    /// "Empty" ejects the floppy disk.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task EmptyEjectsImage()
    {
        var service = TestData.Service();
        await InsertAsync(service, ImagePath, createNew: false);

        var editor = new VmSettingsEditor(await service.GetSettingsAsync(TestData.Gen1Off.Id));
        editor.HardwarePages.OfType<FloppyDrivePageViewModel>().Single().IsEmpty = true;
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(editor.Original, editor.Build());
        Assert.Equal(string.Empty, plan.ChangedFloppy!.Value.New.MediaPath);
    }

    /// <summary>
    /// The floppy disk can change while the virtual machine runs, so the page stays editable.
    /// </summary>
    [Fact]
    public void PageIsEditableWhileRunning()
    {
        VmHardwareSettings running = TestData.Settings(TestData.Gen1Off) with { State = VmState.Running };
        FloppyDrivePageViewModel page = new VmSettingsEditor(running).HardwarePages.OfType<FloppyDrivePageViewModel>().Single();
        Assert.True(page.IsEditable);
    }

    /// <summary>
    /// The page accepts each floppy image format for an existing image, and only .vfd for a new blank disk,
    /// because Hyper-V makes the new disk.
    /// </summary>
    /// <param name="path">The path that the user types.</param>
    [Theory]
    [InlineData(@"D:\Floppy\dos.img")]
    [InlineData(@"D:\Floppy\DISK1.IMA")]
    [InlineData(@"D:\Floppy\vmware.flp")]
    [InlineData(@"D:\Floppy\winimage.imz")]
    [InlineData(@"D:\Floppy\archive.imd")]
    [InlineData(@"D:\Floppy\boot.img.gz")]
    public void OtherImageFormatsAreAccepted(string path)
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        FloppyDrivePageViewModel page = editor.HardwarePages.OfType<FloppyDrivePageViewModel>().Single();
        page.HasMedia = true;
        page.MediaPath = path;
        Assert.False(page.HasError);
        Assert.Contains("*.imd", page.BrowseFilter);

        page.CreateNew = true;
        Assert.True(page.HasError);
        Assert.DoesNotContain("*.imd", page.BrowseFilter);
    }

    /// <summary>
    /// The DVD drive and the floppy drive share the empty-or-file rules.
    /// </summary>
    [Fact]
    public void SharedMediaRules()
    {
        Assert.Null(ImageMediaRules.Validate(false, string.Empty, ".iso", "an ISO image file"));
        Assert.Equal("Select an ISO image file, or select \"Empty\".", ImageMediaRules.Validate(true, " ", ".iso", "an ISO image file"));
        Assert.Equal("The file must have the extension .vfd.", ImageMediaRules.Validate(true, @"C:\a.img", ".vfd", "a file"));
        Assert.Equal("The file must have one of these extensions: .vfd, .img.", ImageMediaRules.Validate(true, @"C:\a.iso", "a file", new[] { ".vfd", ".img" }));
        Assert.Null(ImageMediaRules.Validate(true, @"C:\a.IMG", "a file", new[] { ".vfd", ".img" }));
        Assert.Equal("disk.vfd", ImageMediaRules.FileName(@"\\server\share\disk.vfd"));
        Assert.Equal("Empty", ImageMediaRules.Summary(true, string.Empty));
    }

    /// <summary>
    /// Puts a floppy disk into the drive of the generation 1 sample with the settings pages, and applies the change.
    /// </summary>
    /// <param name="service">The demo settings service.</param>
    /// <param name="path">The .vfd path.</param>
    /// <param name="createNew">True to make a new floppy disk file.</param>
    /// <returns>A task.</returns>
    private static async Task InsertAsync(DemoVmSettingsService service, string path, bool createNew)
    {
        var editor = new VmSettingsEditor(await service.GetSettingsAsync(TestData.Gen1Off.Id));
        FloppyDrivePageViewModel page = editor.HardwarePages.OfType<FloppyDrivePageViewModel>().Single();
        page.HasMedia = true;
        page.MediaPath = path;
        page.CreateNew = createNew;
        Assert.Empty(editor.Validate());
        await service.ApplyAsync(editor.Original, editor.Build());
    }
}
