using HyperVmware.Services;
using HyperVmware.Services.HostFiles;
using HyperVmware.ViewModels;
using Xunit;

namespace HyperVmware.Hosts.Tests;

/// <summary>
/// Tests for the file dialog of a remote host: the path rules, the file types and <see cref="HostFileDialogViewModel"/>.
/// </summary>
public sealed class HostFileTests
{
    /// <summary>
    /// Checks the parent folder of drive paths and network paths.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="parent">The expected parent. Empty for the top level.</param>
    [Theory]
    [InlineData(@"D:\ISO\a.iso", @"D:\ISO")]
    [InlineData(@"D:\ISO\", @"D:\")]
    [InlineData(@"D:\", "")]
    [InlineData(@"\\nas\iso\linux", @"\\nas\iso")]
    [InlineData(@"\\nas\iso", "")]
    [InlineData(@"\\nas", "")]
    public void ParentFolder(string path, string parent) => Assert.Equal(parent, HostPaths.Parent(path));

    /// <summary>
    /// Checks that the filter text of the Windows dialogs gives the same file types.
    /// </summary>
    [Fact]
    public void FilterText()
    {
        IReadOnlyList<HostFileFilter> filters = HostFileFilter.Parse("Disks (*.vhdx;*.vhd)|*.vhdx;*.vhd|All files (*.*)|*.*");
        Assert.Equal(2, filters.Count);
        Assert.True(filters[0].Matches("Web 01.VHDX"));
        Assert.False(filters[0].Matches("Web 01.vhdx.bak"));
        Assert.True(filters[1].Matches("README"));
        Assert.Equal(HostFileFilter.All, Assert.Single(HostFileFilter.Parse(string.Empty)));
    }

    /// <summary>
    /// Checks that the dialog starts in the folder of the current file, and that a missing folder starts at the drives without an error.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task StartsAtTheCurrentFile()
    {
        HostFileDialogViewModel dialog = Dialog(HostFileMode.OpenFile, @"D:\ISO\windows-server-2025.iso");
        await dialog.LoadAsync();
        Assert.Equal(@"D:\ISO", dialog.CurrentFolder);
        Assert.Equal(3, dialog.Items.Count);
        Assert.True(await dialog.AcceptAsync());
        Assert.Equal(@"D:\ISO\windows-server-2025.iso", dialog.Result);

        dialog = Dialog(HostFileMode.OpenFile, @"X:\gone\a.iso");
        await dialog.LoadAsync();
        Assert.Equal(new[] { @"C:\", @"D:\" }, dialog.Items.Select(i => i.Name));
        Assert.False(dialog.HasError);
        Assert.False(dialog.UpCommand.CanExecute(null));
    }

    /// <summary>
    /// Checks that OK opens a folder, and refuses a file that is not on the host.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task OpenChecksTheFile()
    {
        HostFileDialogViewModel dialog = Dialog(HostFileMode.OpenFile, string.Empty);
        await dialog.LoadAsync();
        dialog.SelectedItem = dialog.Items[1];
        Assert.False(await dialog.AcceptAsync());
        Assert.Equal(@"D:\", dialog.CurrentFolder);

        dialog.FileName = "ISO";
        Assert.False(await dialog.AcceptAsync());
        Assert.Equal(@"D:\ISO", dialog.CurrentFolder);

        dialog.FileName = "missing.iso";
        Assert.False(await dialog.AcceptAsync());
        Assert.Contains("is not on the host", dialog.ErrorText, StringComparison.Ordinal);

        // A full path works from each folder. The file type list does not hide a typed name.
        dialog.FileName = @"D:\VMs\Web 01\Web 01.vhdx";
        Assert.True(await dialog.AcceptAsync());
    }

    /// <summary>
    /// Checks that a new file gets the default extension, and that it cannot replace a file.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task SaveMakesANewPath()
    {
        HostFileDialogViewModel dialog = Dialog(HostFileMode.SaveFile, @"D:\VMs\Web 01\Web 01.vhdx");
        await dialog.LoadAsync();
        Assert.False(await dialog.AcceptAsync());
        Assert.Contains("already", dialog.ErrorText, StringComparison.Ordinal);

        dialog.FileName = "Data";
        Assert.True(await dialog.AcceptAsync());
        Assert.Equal(@"D:\VMs\Web 01\Data.vhdx", dialog.Result);
    }

    /// <summary>
    /// Checks the folder mode: no files, the current folder is the result, and a missing folder gives an error.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task FolderMode()
    {
        HostFileDialogViewModel dialog = Dialog(HostFileMode.Folder, @"D:\VMs");
        await dialog.LoadAsync();
        Assert.True(await dialog.AcceptAsync());
        Assert.Equal(@"D:\VMs", dialog.Result);

        dialog.SelectedItem = Assert.Single(dialog.Items);
        Assert.True(await dialog.AcceptAsync());
        Assert.Equal(@"D:\VMs\Web 01", dialog.Result);

        Assert.True(await dialog.OpenFolderAsync(@"D:\ISO"));
        Assert.Empty(dialog.Items);
        dialog.FileName = "nothing";
        Assert.False(await dialog.AcceptAsync());
        Assert.True(dialog.HasError);
        Assert.Equal(@"D:\ISO", dialog.CurrentFolder);
    }

    /// <summary>
    /// Checks that a slow answer for an old folder does not replace the folder that the user opened after it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task OldAnswersAreIgnored()
    {
        var browser = new SlowBrowser();
        var dialog = new HostFileDialogViewModel(browser, new HostFileRequest(HostFileMode.Folder, "Test"), "hv-lab-02");
        Task<bool> first = dialog.OpenFolderAsync(@"D:\first");
        Task<bool> second = dialog.OpenFolderAsync(@"D:\second");
        browser.Answers[1].SetResult(Array.Empty<HostFileItem>());
        Assert.True(await second);
        browser.Answers[0].SetResult(Array.Empty<HostFileItem>());

        Assert.False(await first);
        Assert.Equal(@"D:\second", dialog.CurrentFolder);
        Assert.False(dialog.IsBusy);
    }

    /// <summary>
    /// Makes the view model with the sample files.
    /// </summary>
    /// <param name="mode">The type of path.</param>
    /// <param name="initial">The first path.</param>
    /// <returns>The view model.</returns>
    private static HostFileDialogViewModel Dialog(HostFileMode mode, string initial) => new(
        new DemoHostFileBrowser(),
        new HostFileRequest(mode, "Test") { Filter = "Disc images (*.iso)|*.iso|All files (*.*)|*.*", InitialPath = initial, DefaultExtension = ".vhdx" },
        "hv-lab-02");

    /// <summary>
    /// A browser that answers only when the test tells it to.
    /// </summary>
    private sealed class SlowBrowser : IHostFileBrowser
    {
        /// <summary>The answers, in the order of the requests.</summary>
        public List<TaskCompletionSource<IReadOnlyList<HostFileItem>>> Answers { get; } = new();

        /// <inheritdoc />
        public Task<IReadOnlyList<HostFileItem>> ListAsync(string folder, CancellationToken cancellationToken = default)
        {
            Answers.Add(new TaskCompletionSource<IReadOnlyList<HostFileItem>>());
            return Answers[^1].Task;
        }
    }
}
