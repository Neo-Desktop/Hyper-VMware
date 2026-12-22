using System.Collections.ObjectModel;
using System.IO;
using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the Import dialog. It imports one virtual machine from an export on the host.
/// </summary>
public sealed class ImportDialogViewModel : TransferDialogViewModelBase
{
    private static string _lastDestination = @"C:\Hyper-V\Virtual Machines";

    private string _sourcePath = string.Empty;
    private string _destinationFolder = string.Empty;
    private string _newName = string.Empty;
    private VmImportMode _mode = VmImportMode.Copy;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="service">The transfer service of the connected host.</param>
    public ImportDialogViewModel(IVmTransferService service)
        : base(service)
    {
        _destinationFolder = _lastDestination;
    }

    /// <inheritdoc />
    public override string Title => "Import Virtual Machine";

    /// <inheritdoc />
    public override string StartText => "_Import";

    /// <summary>
    /// The export folder or the configuration file (.vmcx) on the host.
    /// When the user did not change the destination folder, the destination follows the source.
    /// </summary>
    public string SourcePath
    {
        get => _sourcePath;
        set
        {
            string oldSuggestion = DestinationSuggestion;
            if (SetProperty(ref _sourcePath, value))
            {
                // The switches belong to the last export.
                MissingSwitches.Clear();
                OnPropertyChanged(nameof(HasMissingSwitches));
                OnPropertyChanged(nameof(DestinationSuggestion));
                if (string.Equals(DestinationFolder, oldSuggestion, StringComparison.OrdinalIgnoreCase))
                {
                    DestinationFolder = DestinationSuggestion;
                }
            }
        }
    }

    /// <summary>The folder on the host that gets the copy.</summary>
    public string DestinationFolder
    {
        get => _destinationFolder;
        set => SetProperty(ref _destinationFolder, value);
    }

    /// <summary>A new display name. Empty to keep the name in the export.</summary>
    public string NewName
    {
        get => _newName;
        set => SetProperty(ref _newName, value);
    }

    /// <summary>A destination folder for the source: the last destination and the name of the export folder.</summary>
    public string DestinationSuggestion
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SourcePath))
            {
                return _lastDestination;
            }

            string exportName = Path.GetFileName(VmTransferServiceBase.ImportSourceFolder(SourcePath));
            return exportName.Length == 0 ? _lastDestination : Path.Combine(_lastDestination, exportName);
        }
    }

    /// <summary>The import mode.</summary>
    public VmImportMode Mode
    {
        get => _mode;
        set
        {
            if (SetProperty(ref _mode, value))
            {
                OnPropertyChanged(nameof(IsRegisterInPlace));
                OnPropertyChanged(nameof(IsRestore));
                OnPropertyChanged(nameof(IsCopy));
                OnPropertyChanged(nameof(NeedsDestination));
            }
        }
    }

    /// <summary>True for "Register in place". For a radio button.</summary>
    public bool IsRegisterInPlace
    {
        get => Mode == VmImportMode.RegisterInPlace;
        set => SetMode(value, VmImportMode.RegisterInPlace);
    }

    /// <summary>True for "Restore". For a radio button.</summary>
    public bool IsRestore
    {
        get => Mode == VmImportMode.Restore;
        set => SetMode(value, VmImportMode.Restore);
    }

    /// <summary>True for "Copy". For a radio button.</summary>
    public bool IsCopy
    {
        get => Mode == VmImportMode.Copy;
        set => SetMode(value, VmImportMode.Copy);
    }

    /// <summary>True when the mode copies files, so the dialog shows the destination folder.</summary>
    public bool NeedsDestination => Mode != VmImportMode.RegisterInPlace;

    /// <summary>The switches that the last import did not find on the host. Empty before an import finds one.</summary>
    public ObservableCollection<MissingSwitchViewModel> MissingSwitches { get; } = new();

    /// <summary>True when the dialog shows the Networks part.</summary>
    public bool HasMissingSwitches => MissingSwitches.Count > 0;

    /// <summary>The import settings from the current values.</summary>
    public VmImportOptions Options => new(
        SourcePath.Trim(),
        Mode,
        NeedsDestination ? DestinationFolder.Trim() : null,
        string.IsNullOrWhiteSpace(NewName) ? null : NewName.Trim(),
        HasMissingSwitches ? MissingSwitches.ToDictionary(s => s.Id, s => s.Selected.Value, StringComparer.OrdinalIgnoreCase) : null);

    /// <inheritdoc />
    protected override bool CanStart =>
        !string.IsNullOrWhiteSpace(SourcePath) && (!NeedsDestination || !string.IsNullOrWhiteSpace(DestinationFolder));

    /// <inheritdoc />
    protected override async Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
    {
        VmImportOptions options = Options;
        string name;
        try
        {
            name = await Service.ImportAsync(options, progress, cancellationToken);
        }
        catch (MissingSwitchException ex)
        {
            // The base class shows the message. The user selects the switches and starts the import again.
            ShowMissingSwitches(ex);
            throw;
        }

        if (options.DestinationFolder is { } destination)
        {
            string parent = Path.GetDirectoryName(VmTransferServiceBase.TrimSeparators(destination)) ?? destination;
            _lastDestination = parent.Length > 0 ? parent : destination;
        }

        return $"Imported \"{name}\".";
    }

    /// <summary>
    /// Adds the missing switches to the Networks part. A row that is there already stays, unless its switch is missing again.
    /// </summary>
    /// <param name="error">The error of the import.</param>
    private void ShowMissingSwitches(MissingSwitchException error)
    {
        foreach (MissingSwitch missing in error.Missing)
        {
            if (MissingSwitches.FirstOrDefault(s => s.Id.Equals(missing.Id, StringComparison.OrdinalIgnoreCase)) is { } old)
            {
                MissingSwitches.Remove(old);
            }

            MissingSwitches.Add(new MissingSwitchViewModel(missing, error.Available));
        }

        OnPropertyChanged(nameof(HasMissingSwitches));
    }

    /// <summary>
    /// Sets the mode from a radio button. A cleared radio button does not change the value.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="value">The mode of the radio button.</param>
    private void SetMode(bool isChecked, VmImportMode value)
    {
        if (isChecked)
        {
            Mode = value;
        }
    }
}
