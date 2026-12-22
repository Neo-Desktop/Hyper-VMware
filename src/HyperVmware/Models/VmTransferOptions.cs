namespace HyperVmware.Models;

/// <summary>
/// Tells which snapshots an export copies.
/// The values are the same as Msvm_VirtualSystemExportSettingData.CopySnapshotConfiguration.
/// </summary>
public enum SnapshotExportMode : byte
{
    /// <summary>Copy the virtual machine and all its snapshots.</summary>
    AllSnapshots = 0,

    /// <summary>Copy only the current state of the virtual machine.</summary>
    NoSnapshots = 1,

    /// <summary>
    /// Copy one snapshot as the current state of a new virtual machine. The export has no snapshots.
    /// <see cref="VmExportOptions.SnapshotId"/> names the snapshot.
    /// </summary>
    OneSnapshot = 2,
}

/// <summary>
/// Tells how an export of a running virtual machine captures the state.
/// The values are the same as Msvm_VirtualSystemExportSettingData.CaptureLiveState.
/// </summary>
public enum LiveStateCapture : byte
{
    /// <summary>Copy the disks as they are. This is the same as a power failure.</summary>
    CrashConsistent = 0,

    /// <summary>Copy the memory and the disks. The copy starts from the same point.</summary>
    SavedState = 1,

    /// <summary>Use the guest backup service (VSS) to make the data stable first.</summary>
    ApplicationConsistent = 2,
}

/// <summary>
/// Tells how an import uses the files of the source.
/// The names are the same as the names in Hyper-V Manager.
/// </summary>
public enum VmImportMode
{
    /// <summary>Register the virtual machine where it is. Keep its unique ID. Do not copy files.</summary>
    RegisterInPlace,

    /// <summary>Copy the files to a new folder. Keep the unique ID.</summary>
    Restore,

    /// <summary>Copy the files to a new folder. Make a new unique ID.</summary>
    Copy,
}

/// <summary>
/// The settings of one export.
/// </summary>
/// <param name="DestinationFolder">The folder on the host that gets the export.</param>
/// <param name="Snapshots">The snapshots to copy.</param>
/// <param name="LiveState">How to capture a running virtual machine.</param>
/// <param name="CreateSubfolder">True to put the export in a subfolder with the name of the virtual machine.</param>
/// <param name="SnapshotId">
/// The <see cref="VmSnapshotInfo.Id"/> of the snapshot to export, for <see cref="SnapshotExportMode.OneSnapshot"/>. Null for the other modes.
/// </param>
public sealed record VmExportOptions(
    string DestinationFolder,
    SnapshotExportMode Snapshots = SnapshotExportMode.AllSnapshots,
    LiveStateCapture LiveState = LiveStateCapture.SavedState,
    bool CreateSubfolder = true,
    string? SnapshotId = null)
{
    /// <summary>
    /// Makes the settings to export one snapshot as a new virtual machine.
    /// </summary>
    /// <param name="destinationFolder">The folder on the host that gets the export.</param>
    /// <param name="snapshotId">The <see cref="VmSnapshotInfo.Id"/> of the snapshot.</param>
    /// <param name="createSubfolder">True to put the export in a subfolder with the name of the virtual machine.</param>
    /// <returns>The settings.</returns>
    public static VmExportOptions ForSnapshot(string destinationFolder, string snapshotId, bool createSubfolder = true) =>
        new(destinationFolder, SnapshotExportMode.OneSnapshot, LiveStateCapture.SavedState, createSubfolder, snapshotId);
}

/// <summary>
/// The settings of one import.
/// </summary>
/// <param name="SourcePath">
/// The export folder, the "Virtual Machines" folder in it, or the configuration file (.vmcx or .xml), on the host.
/// </param>
/// <param name="Mode">How to use the source files.</param>
/// <param name="DestinationFolder">The folder on the host that gets the copy. Necessary for <see cref="VmImportMode.Restore"/> and <see cref="VmImportMode.Copy"/>.</param>
/// <param name="NewName">A new display name, or null to keep the name.</param>
/// <param name="SwitchSelection">
/// The switch to use for each switch that the host does not have: the GUID of the missing switch and the name of the switch of the host.
/// An empty name disconnects the adapters. Null when the user did not select a switch.
/// </param>
public sealed record VmImportOptions(
    string SourcePath,
    VmImportMode Mode = VmImportMode.Copy,
    string? DestinationFolder = null,
    string? NewName = null,
    IReadOnlyDictionary<string, string>? SwitchSelection = null)
{
    /// <summary>True when the import copies the files to <see cref="DestinationFolder"/>.</summary>
    public bool CopiesFiles => Mode != VmImportMode.RegisterInPlace;

    /// <summary>True when the import makes a new unique ID.</summary>
    public bool GeneratesNewId => Mode == VmImportMode.Copy;
}

/// <summary>
/// The progress of an export or an import.
/// </summary>
/// <param name="Percent">The percent complete, from 0 to 100.</param>
/// <param name="Step">The text of the step that runs, for example "Copying disk 1 of 2".</param>
public readonly record struct VmTransferProgress(int Percent, string Step);
