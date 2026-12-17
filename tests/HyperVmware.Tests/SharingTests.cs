using System.IO;
using HyperVmware.Services;
using HyperVmware.Sharing;
using HyperVmware.ViewModels;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the shared folders dialog view model and the shared folders service base, with the demo service.
/// </summary>
public sealed class SharingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hvmw-sharing-app-" + Guid.NewGuid().ToString("N"));

    /// <summary>Makes the temporary host folder.</summary>
    public SharingTests()
    {
        Directory.CreateDirectory(_folder);
    }

    /// <summary>Deletes the temporary host folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Add uses the folder name, turns sharing on, and selects an existing row for the same folder.</summary>
    [Fact]
    public void Dialog_AddFolder_SuggestsNameAndEnables()
    {
        var model = new SharedFoldersDialogViewModel("Web01", VmSharingSettings.Default, null, _ => _folder);

        model.AddCommand.Execute(null);
        model.AddCommand.Execute(null);

        SharedFolderRowViewModel row = Assert.Single(model.Folders);
        Assert.Equal(Path.GetFileName(_folder), row.Name);
        Assert.Same(row, model.SelectedFolder);
        Assert.True(model.SharedFoldersEnabled);
        Assert.False(model.SharedFoldersDisabled);
    }

    /// <summary>A cancelled folder dialog changes nothing.</summary>
    [Fact]
    public void Dialog_AddFolder_Cancelled()
    {
        var model = new SharedFoldersDialogViewModel("Web01", VmSharingSettings.Default, null, _ => null);
        model.AddCommand.Execute(null);
        Assert.Empty(model.Folders);
        Assert.False(model.SharedFoldersEnabled);
    }

    /// <summary>Two rows with the same name are an error. Remove clears the error.</summary>
    [Fact]
    public void Dialog_Validate_FindsDuplicateNames()
    {
        var settings = new VmSharingSettings
        {
            SharedFoldersEnabled = true,
            Folders = new[] { new SharedFolder("Data", @"C:\A"), new SharedFolder("Data", @"C:\B") },
        };
        var model = new SharedFoldersDialogViewModel("Web01", settings, null, _ => null);

        Assert.False(model.Validate());
        Assert.NotNull(model.ErrorText);

        model.SelectedFolder = model.Folders[1];
        model.RemoveCommand.Execute(null);
        Assert.True(model.Validate());
        Assert.Null(model.ErrorText);
    }

    /// <summary>The dialog gives back the settings that it got, with the changes of the user.</summary>
    [Fact]
    public void Dialog_ToSettings_RoundTrips()
    {
        var settings = new VmSharingSettings
        {
            SharedFoldersEnabled = true,
            DragAndDropEnabled = false,
            Folders = new[] { new SharedFolder("Data", @"C:\A", ReadOnly: true, Enabled: false) },
        };
        var model = new SharedFoldersDialogViewModel("Web01", settings, null, _ => null);
        Assert.Equal(settings, model.ToSettings());

        model.Folders[0].Name = " Projects ";
        model.GuestToHostCopyEnabled = false;
        VmSharingSettings changed = model.ToSettings();
        Assert.Equal("Projects", changed.Folders[0].Name);
        Assert.False(changed.GuestToHostCopyEnabled);
    }

    /// <summary>The service refuses a folder that does not exist, and keeps the old settings.</summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Service_MissingFolder_KeepsOldSettings()
    {
        var service = new DemoSharedFoldersService();
        var vm = Guid.NewGuid();
        var settings = new VmSharingSettings
        {
            SharedFoldersEnabled = true,
            Folders = new[] { new SharedFolder("Gone", Path.Combine(_folder, "missing")) },
        };

        await Assert.ThrowsAsync<HyperVServiceException>(() => service.ApplyAsync(vm, settings));
        Assert.Equal(VmSharingSettings.Default, service.GetSettings(vm));
        Assert.Same(Sharing.Protocol.ShareGrant.None, service.GetShareGrant(vm));
    }

    /// <summary>The service refuses names that are not valid.</summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Service_InvalidName_Throws()
    {
        var service = new DemoSharedFoldersService();
        var settings = new VmSharingSettings { Folders = new[] { new SharedFolder("a/b", _folder) } };
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.ApplyAsync(Guid.NewGuid(), settings));
    }

    /// <summary>After apply, the grant has the account and the share of each enabled folder. Turning sharing off empties it.</summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Service_Apply_GivesGrant()
    {
        var service = new DemoSharedFoldersService();
        var vm = Guid.NewGuid();
        var settings = new VmSharingSettings
        {
            SharedFoldersEnabled = true,
            Folders = new[] { new SharedFolder("Data", _folder, ReadOnly: true), new SharedFolder("Off", _folder, Enabled: false) },
        };

        await service.ApplyAsync(vm, settings);
        var grant = service.GetShareGrant(vm);

        Assert.Equal(ShareNaming.AccountName(vm), grant.Account);
        var share = Assert.Single(grant.Folders);
        Assert.Equal(ShareNaming.ShareName(vm, "Data"), share.ShareName);
        Assert.True(share.ReadOnly);

        await service.ApplyAsync(vm, settings with { SharedFoldersEnabled = false });
        Assert.Empty(service.GetShareGrant(vm).Folders);
        await service.ApplyAsync(vm, VmSharingSettings.Default);
    }

    /// <summary>A remote host keeps the drag and drop settings but refuses shared folders.</summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task RemoteHost_RefusesSharedFolders()
    {
        var service = new RemoteHostSharedFoldersService("test-remote-" + Guid.NewGuid().ToString("N"));
        var vm = Guid.NewGuid();
        Assert.NotNull(service.UnsupportedReason);

        await Assert.ThrowsAsync<HyperVServiceException>(() => service.ApplyAsync(vm, new VmSharingSettings
        {
            SharedFoldersEnabled = true,
            Folders = new[] { new SharedFolder("Data", _folder) },
        }));

        await service.ApplyAsync(vm, VmSharingSettings.Default with { DragAndDropEnabled = false });
        Assert.False(service.GetSettings(vm).DragAndDropEnabled);
        await service.ApplyAsync(vm, VmSharingSettings.Default);
        File.Delete(service.Store.FilePath);
    }

    /// <summary>The demo copy service copies a dropped folder below its demo root, with the guest path.</summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoCopy_CopiesPlannedFiles()
    {
        File.WriteAllText(Path.Combine(_folder, "a.txt"), "x");
        string vmId = Guid.NewGuid().ToString();
        var items = DropPlanner.Plan(new[] { _folder }, @"C:\Users\Public\Desktop", GuestPathStyle.Windows);
        var service = new DemoGuestFileCopyService();

        GuestCopyResult result = await service.CopyToGuestAsync(vmId, items);

        Assert.Equal(1, result.Copied);
        Assert.Empty(result.Failures);
        string target = Path.Combine(DemoGuestFileCopyService.DemoRoot, vmId.ToUpperInvariant(), "C", "Users", "Public", "Desktop", Path.GetFileName(_folder), "a.txt");
        Assert.True(File.Exists(target));
        Directory.Delete(Path.Combine(DemoGuestFileCopyService.DemoRoot, vmId.ToUpperInvariant()), recursive: true);
    }
}
