using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the settings checks and the path helpers of <see cref="VmTransferServiceBase"/>.
/// </summary>
public class VmTransferServiceBaseTests
{
    private const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    /// <summary>
    /// Makes sure that a full drive path or a network path is a correct export folder.
    /// </summary>
    /// <param name="folder">The export folder.</param>
    [Theory]
    [InlineData(@"D:\Exports")]
    [InlineData(@"D:\")]
    [InlineData(@"\\server\share\Exports")]
    public void ValidateExport_AcceptsFullPaths(string folder)
    {
        VmTransferServiceBase.ValidateExport(VmId, new VmExportOptions(folder));
    }

    /// <summary>
    /// Makes sure that an empty or relative export folder gives an error.
    /// </summary>
    /// <param name="folder">The export folder.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Exports")]
    [InlineData(@"D:Exports")]
    public void ValidateExport_RejectsRelativeOrEmptyPaths(string folder)
    {
        Assert.Throws<HyperVServiceException>(() => VmTransferServiceBase.ValidateExport(VmId, new VmExportOptions(folder)));
    }

    /// <summary>
    /// Makes sure that an export without a virtual machine ID gives an error.
    /// </summary>
    [Fact]
    public void ValidateExport_RejectsMissingVm()
    {
        Assert.Throws<HyperVServiceException>(() => VmTransferServiceBase.ValidateExport(string.Empty, new VmExportOptions(@"D:\Exports")));
    }

    /// <summary>
    /// Makes sure that the export of one snapshot needs the snapshot, and that a snapshot is refused for the other modes.
    /// </summary>
    [Fact]
    public void ValidateExport_OneSnapshotNeedsSnapshot()
    {
        string vmId = Guid.NewGuid().ToString();

        VmTransferServiceBase.ValidateExport(vmId, VmExportOptions.ForSnapshot(@"D:\Exports", "Microsoft:1"));
        Assert.Throws<HyperVServiceException>(() =>
            VmTransferServiceBase.ValidateExport(vmId, new VmExportOptions(@"D:\Exports", SnapshotExportMode.OneSnapshot)));
        Assert.Throws<HyperVServiceException>(() =>
            VmTransferServiceBase.ValidateExport(vmId, new VmExportOptions(@"D:\Exports", SnapshotId: "Microsoft:1")));
    }

    /// <summary>
    /// Makes sure that a copy needs a destination folder, and that "Register in place" does not.
    /// </summary>
    [Fact]
    public void ValidateImport_DestinationIsNecessaryOnlyForCopies()
    {
        VmTransferServiceBase.ValidateImport(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.RegisterInPlace));
        Assert.Throws<HyperVServiceException>(() => VmTransferServiceBase.ValidateImport(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.Copy)));
        Assert.Throws<HyperVServiceException>(() => VmTransferServiceBase.ValidateImport(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.Restore)));
        VmTransferServiceBase.ValidateImport(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.Copy, @"E:\VMs\Web01"));
    }

    /// <summary>
    /// Makes sure that a copy into the source folder gives an error, and that a folder with a similar name does not.
    /// </summary>
    /// <param name="destination">The destination folder.</param>
    /// <param name="isError">True when an error is expected.</param>
    [Theory]
    [InlineData(@"D:\Exports\Web01", true)]
    [InlineData(@"d:\exports\web01\", true)]
    [InlineData(@"D:\Exports\Web01\Copy", true)]
    [InlineData(@"D:\Exports\Web01-copy", false)]
    [InlineData(@"D:\Exports", false)]
    public void ValidateImport_RejectsDestinationInsideSource(string destination, bool isError)
    {
        var options = new VmImportOptions(@"D:\Exports\Web01\Virtual Machines\ABC.vmcx", VmImportMode.Copy, destination);
        if (isError)
        {
            Assert.Throws<HyperVServiceException>(() => VmTransferServiceBase.ValidateImport(options));
        }
        else
        {
            VmTransferServiceBase.ValidateImport(options);
        }
    }

    /// <summary>
    /// Makes sure that the export folder is found from each form of import source.
    /// </summary>
    /// <param name="source">The import source.</param>
    [Theory]
    [InlineData(@"D:\Exports\Web01")]
    [InlineData(@"D:\Exports\Web01\")]
    [InlineData(@"D:\Exports\Web01\Virtual Machines")]
    [InlineData(@"D:\Exports\Web01\Virtual Machines\")]
    [InlineData(@"D:\Exports\Web01\Virtual Machines\6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11.vmcx")]
    [InlineData(@"D:\Exports\Web01\Virtual Machines\6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11.XML")]
    public void ImportSourceFolder_FindsExportFolder(string source)
    {
        Assert.Equal(@"D:\Exports\Web01", VmTransferServiceBase.ImportSourceFolder(source));
    }

    /// <summary>
    /// Makes sure that trailing separators are removed, but a drive root keeps its separator.
    /// </summary>
    /// <param name="input">The path.</param>
    /// <param name="expected">The expected result.</param>
    [Theory]
    [InlineData(@"D:\Exports\", @"D:\Exports")]
    [InlineData(@"D:\Exports", @"D:\Exports")]
    [InlineData(@"D:\", @"D:\")]
    [InlineData(@"D:", @"D:\")]
    [InlineData(@" D:\A\\ ", @"D:\A")]
    public void TrimSeparators_KeepsDriveRoot(string input, string expected)
    {
        Assert.Equal(expected, VmTransferServiceBase.TrimSeparators(input));
    }

    /// <summary>
    /// Makes sure that the import options give the correct copy and ID behavior for each mode.
    /// </summary>
    [Fact]
    public void ImportOptions_ModeFlags()
    {
        Assert.False(new VmImportOptions("x", VmImportMode.RegisterInPlace).CopiesFiles);
        Assert.False(new VmImportOptions("x", VmImportMode.RegisterInPlace).GeneratesNewId);
        Assert.True(new VmImportOptions("x", VmImportMode.Restore).CopiesFiles);
        Assert.False(new VmImportOptions("x", VmImportMode.Restore).GeneratesNewId);
        Assert.True(new VmImportOptions("x", VmImportMode.Copy).CopiesFiles);
        Assert.True(new VmImportOptions("x", VmImportMode.Copy).GeneratesNewId);
    }
}
