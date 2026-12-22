using System.Globalization;
using HyperVmware.Models;
using HyperVmware.Models.Disks;
using HyperVmware.Services.Disks;

namespace HyperVmware.ViewModels.Disks;

/// <summary>
/// The view model of the New Virtual Disk dialog. It makes a disk file that no virtual machine uses:
/// a dynamically expanding disk, a fixed size disk, or a differencing disk with a parent.
/// </summary>
public sealed class NewDiskViewModel : OperationDialogViewModelBase
{
    private readonly IVirtualDiskService _disks;
    private VirtualDiskType _type = VirtualDiskType.Dynamic;
    private string _path = string.Empty;
    private string _sizeText = "60";
    private string _parentPath = string.Empty;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="disks">The disk service of the host.</param>
    /// <param name="parentPath">The parent to propose for a differencing disk. Empty for none.</param>
    public NewDiskViewModel(IVirtualDiskService disks, string parentPath = "")
    {
        _disks = disks;
        _parentPath = parentPath;
    }

    /// <inheritdoc />
    public override string Title => "New Virtual Disk";

    /// <inheritdoc />
    public override string StartText => "_Create";

    /// <summary>The new disk after the operation is complete. Null before.</summary>
    public VirtualDiskInfo? Created { get; private set; }

    /// <summary>The path of the new file on the host.</summary>
    public string Path
    {
        get => _path;
        set => Set(ref _path, value);
    }

    /// <summary>The virtual size in GB, as the user types it.</summary>
    public string SizeText
    {
        get => _sizeText;
        set => Set(ref _sizeText, value);
    }

    /// <summary>The parent of a differencing disk.</summary>
    public string ParentPath
    {
        get => _parentPath;
        set => Set(ref _parentPath, value);
    }

    /// <summary>True for a dynamically expanding disk. For a radio button.</summary>
    public bool IsDynamic
    {
        get => _type == VirtualDiskType.Dynamic;
        set => SetType(value, VirtualDiskType.Dynamic);
    }

    /// <summary>True for a fixed size disk. For a radio button.</summary>
    public bool IsFixed
    {
        get => _type == VirtualDiskType.Fixed;
        set => SetType(value, VirtualDiskType.Fixed);
    }

    /// <summary>True for a differencing disk. For a radio button.</summary>
    public bool IsDifferencing
    {
        get => _type == VirtualDiskType.Differencing;
        set => SetType(value, VirtualDiskType.Differencing);
    }

    /// <summary>True when the dialog shows the size. A differencing disk has the size of its parent.</summary>
    public bool NeedsSize => !IsDifferencing;

    /// <summary>The text that tells why the disk cannot be made with the values. Null when it can.</summary>
    public string? Problem => VirtualDiskRules.CreateProblem(Request);

    /// <inheritdoc />
    protected override bool CanStart => Problem is null;

    /// <summary>The request from the current values.</summary>
    private VirtualDiskCreation Request => new(Path, _type, ParseGigabytes(SizeText), IsDifferencing ? ParentPath : null);

    /// <summary>
    /// Reads a size in GB in the number format of the user.
    /// </summary>
    /// <param name="text">The text, for example "60" or "1.5".</param>
    /// <returns>The size in bytes, rounded to 1 MiB. 0 when the text is not a correct size.</returns>
    public static long ParseGigabytes(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double gigabytes) && gigabytes is > 0 and <= 1 << 20
            ? (long)Math.Round(gigabytes * 1024) << 20
            : 0;

    /// <inheritdoc />
    protected override async Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
    {
        Created = await _disks.CreateAsync(Request, progress, cancellationToken);
        return $"Made {Created.Path}.";
    }

    /// <summary>
    /// Sets a text field and does the check again.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="name">The property name.</param>
    private void Set(ref string field, string? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetProperty(ref field, value ?? string.Empty, name))
        {
            OnPropertyChanged(nameof(Problem));
        }
    }

    /// <summary>
    /// Sets the type from a radio button. A cleared radio button does not change the value.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="value">The type of the radio button.</param>
    private void SetType(bool isChecked, VirtualDiskType value)
    {
        if (isChecked && _type != value)
        {
            _type = value;
            OnPropertyChanged(nameof(IsDynamic));
            OnPropertyChanged(nameof(IsFixed));
            OnPropertyChanged(nameof(IsDifferencing));
            OnPropertyChanged(nameof(NeedsSize));
            OnPropertyChanged(nameof(Problem));
        }
    }
}
