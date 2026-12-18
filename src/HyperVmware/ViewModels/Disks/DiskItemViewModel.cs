using HyperVmware.Models.Disks;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.Disks;

/// <summary>
/// One virtual hard disk of the virtual machine in the disk utilities dialog.
/// </summary>
public sealed class DiskItemViewModel : ObservableObject
{
    private VirtualDiskInfo? _info;
    private string? _errorText;

    /// <summary>
    /// Makes the item.
    /// </summary>
    /// <param name="driveId">The identifier of the drive in the virtual machine settings.</param>
    /// <param name="location">The controller and location text, for example "SCSI 0:0".</param>
    /// <param name="path">The disk file path on the host.</param>
    public DiskItemViewModel(string driveId, string location, string path)
    {
        DriveId = driveId;
        Location = location;
        Path = path;
    }

    /// <summary>The identifier of the drive in the virtual machine settings.</summary>
    public string DriveId { get; }

    /// <summary>The controller and location text, for example "SCSI 0:0".</summary>
    public string Location { get; }

    /// <summary>The disk file path on the host. It changes when the virtual machine starts to use a converted disk.</summary>
    public string Path { get; private set; }

    /// <summary>The file name of the disk.</summary>
    public string Name => Path[(Path.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];

    /// <summary>The disk data. Null before the read or after a failed read.</summary>
    public VirtualDiskInfo? Info
    {
        get => _info;
        set
        {
            if (SetProperty(ref _info, value))
            {
                OnPropertyChanged(nameof(FormatText));
                OnPropertyChanged(nameof(TypeText));
                OnPropertyChanged(nameof(CapacityText));
                OnPropertyChanged(nameof(FileSizeText));
                OnPropertyChanged(nameof(ParentText));
                OnPropertyChanged(nameof(MountText));
                OnPropertyChanged(nameof(IsMounted));
            }
        }
    }

    /// <summary>The text of a failed read. Null when the read was good.</summary>
    public string? ErrorText
    {
        get => _errorText;
        set => SetProperty(ref _errorText, value);
    }

    /// <summary>The format, for example "VHDX".</summary>
    public string FormatText => _info is null ? "-" : VirtualDiskRules.FormatName(_info.Format);

    /// <summary>The type, for example "Dynamically expanding (growable)".</summary>
    public string TypeText => _info is null ? "-" : VirtualDiskRules.TypeName(_info.Type);

    /// <summary>The virtual size that the guest sees.</summary>
    public string CapacityText => _info is null ? "-" : SizeText.FromBytes(_info.MaxInternalSize);

    /// <summary>The size of the file on the host, with the fragmentation when the host gives it.</summary>
    public string FileSizeText => _info switch
    {
        null => "-",
        { FragmentationPercent: int fragmentation } => $"{SizeText.FromBytes(_info.FileSize)} ({fragmentation}% fragmented)",
        _ => SizeText.FromBytes(_info.FileSize),
    };

    /// <summary>The parent disk of a differencing disk, or "None".</summary>
    public string ParentText => _info?.ParentPath ?? "None";

    /// <summary>True when the disk is mounted on the host.</summary>
    public bool IsMounted => _info?.IsMounted == true;

    /// <summary>The mount state, for example "Mounted on the host as H:".</summary>
    public string MountText => _info switch
    {
        { IsMounted: true, DriveLetters.Count: > 0 } => $"Mounted on the host as {string.Join(", ", _info.DriveLetters)}",
        { IsMounted: true } => "Mounted on the host",
        _ => "Not mounted",
    };

    /// <summary>
    /// Changes the disk file of the item after the virtual machine starts to use a converted disk.
    /// </summary>
    /// <param name="info">The data of the new disk.</param>
    public void Replace(VirtualDiskInfo info)
    {
        Path = info.Path;
        OnPropertyChanged(nameof(Path));
        OnPropertyChanged(nameof(Name));
        Info = info;
    }
}
