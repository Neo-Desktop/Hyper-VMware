using System.Collections.ObjectModel;
using System.Globalization;
using HyperVmware.Conversion.Export;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the "Export to OVF" dialog. It reads the hardware of the virtual machine and shows it with the parts
/// that the package does not have. The user selects the file, the format and the guest operating system type for VMware.
/// </summary>
public sealed class OvfExportDialogViewModel : OperationDialogViewModelBase
{
    private static string _lastFolder = @"C:\Hyper-V\Exports";

    private readonly OvfExporter _exporter;
    private readonly Func<CancellationToken, Task<ExportMachine>> _readMachine;
    private readonly string _vmName;
    private ExportMachine? _machine;
    private bool _isReading;
    private string _targetPath;
    private VmwareGuestType _guest = VmwareGuestType.Other64;
    private bool _writeManifest = true;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="exporter">The exporter of the connected host.</param>
    /// <param name="readMachine">Reads the current settings of the virtual machine.</param>
    /// <param name="vmName">The name of the virtual machine.</param>
    public OvfExportDialogViewModel(OvfExporter exporter, Func<CancellationToken, Task<ExportMachine>> readMachine, string vmName)
    {
        _exporter = exporter;
        _readMachine = readMachine;
        _vmName = vmName;
        _targetPath = HostPath.Combine(_lastFolder, ForeignVmReader.CleanName(vmName, "vm") + OvfExportPlan.OvaExtension);
    }

    /// <inheritdoc />
    public override string Title => $"Export {_vmName} to OVF";

    /// <inheritdoc />
    public override string StartText => "_Export";

    /// <summary>True while the dialog reads the virtual machine.</summary>
    public bool IsReading
    {
        get => _isReading;
        private set => SetProperty(ref _isReading, value);
    }

    /// <summary>True after a good read.</summary>
    public bool HasSource => _machine is not null;

    /// <summary>One line about the virtual machine, for example "UEFI with Secure Boot · 4096 MB · 2 processors · 1 network adapter".</summary>
    public string SourceSummary => _machine is not { } vm ? string.Empty : string.Join(" \u00b7 ", new[]
    {
        vm.Uefi ? (vm.SecureBoot ? "UEFI with Secure Boot" : "UEFI") : "BIOS",
        $"{vm.MemoryMB.ToString(CultureInfo.InvariantCulture)} MB",
        Count(vm.Processors, "processor"),
        Count(vm.NetworkAdapters.Count, "network adapter"),
    });

    /// <summary>The disks, as display lines, for example "SCSI 0:0 · 127.0 GB · Web01.vhdx".</summary>
    public ObservableCollection<string> DiskLines { get; } = new();

    /// <summary>The texts about the parts of the virtual machine that the package does not have.</summary>
    public ObservableCollection<string> Warnings { get; } = new();

    /// <summary>True when <see cref="Warnings"/> has items.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>The full path of the .ova or .ovf file on the host.</summary>
    public string TargetPath
    {
        get => _targetPath;
        set
        {
            if (SetProperty(ref _targetPath, value))
            {
                OnPropertyChanged(nameof(IsOva));
                OnPropertyChanged(nameof(IsOvf));
            }
        }
    }

    /// <summary>True for one .ova file. A radio button sets it, which changes the extension of <see cref="TargetPath"/>.</summary>
    public bool IsOva
    {
        get => HasExtension(OvfExportPlan.OvaExtension);
        set => SetExtension(value, OvfExportPlan.OvaExtension);
    }

    /// <summary>True for an .ovf file with its disk files. A radio button sets it, which changes the extension of <see cref="TargetPath"/>.</summary>
    public bool IsOvf
    {
        get => HasExtension(OvfExportPlan.OvfExtension);
        set => SetExtension(value, OvfExportPlan.OvfExtension);
    }

    /// <summary>The guest operating system types for the list.</summary>
    public IReadOnlyList<VmwareGuestType> Guests => VmwareGuestType.All;

    /// <summary>The selected guest operating system type. The name of the virtual machine gives the first value.</summary>
    public VmwareGuestType Guest
    {
        get => _guest;
        set => SetProperty(ref _guest, value);
    }

    /// <summary>True to write a manifest with the hash of each file.</summary>
    public bool WriteManifest
    {
        get => _writeManifest;
        set => SetProperty(ref _writeManifest, value);
    }

    /// <inheritdoc />
    protected override bool CanStart => HasSource && !IsReading && !string.IsNullOrWhiteSpace(TargetPath);

    /// <summary>
    /// Reads the virtual machine and shows its hardware. The dialog calls it when it opens.
    /// </summary>
    /// <returns>A task that completes when the read is done or failed.</returns>
    public async Task ReadAsync()
    {
        IsReading = true;
        ErrorText = null;
        try
        {
            ExportMachine machine = await ReadMachineAsync(CancellationToken.None);
            Show(machine);
            Guest = machine.SuggestedGuest;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsReading = false;
        }
    }

    /// <inheritdoc />
    protected override async Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
    {
        // Read again: the virtual machine can start or change while the dialog is open.
        ExportMachine machine = await ReadMachineAsync(cancellationToken);
        Show(machine);

        var plan = new OvfExportPlan(machine, TargetPath.Trim(), Guest, WriteManifest);
        await WithServiceErrorsAsync(async () =>
        {
            await _exporter.ExportAsync(plan, new ConversionProgressAdapter(progress), cancellationToken);
            return true;
        });
        _lastFolder = HostPath.GetFolder(plan.TargetPath);
        return $"Exported \"{_vmName}\" to {plan.TargetPath}.";
    }

    /// <summary>
    /// Reads the virtual machine and makes sure that its disks can be opened.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the read.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine cannot be exported.</exception>
    private Task<ExportMachine> ReadMachineAsync(CancellationToken cancellationToken) =>
        WithServiceErrorsAsync(async () => await _exporter.CheckDisksAsync(await _readMachine(cancellationToken), cancellationToken));

    /// <summary>
    /// Runs a step and changes a <see cref="ConversionException"/> to the exception that the dialog shows.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="step">The step.</param>
    /// <returns>The result of the step.</returns>
    /// <exception cref="HyperVServiceException">The step failed.</exception>
    private static async Task<T> WithServiceErrorsAsync<T>(Func<Task<T>> step)
    {
        try
        {
            return await step();
        }
        catch (ConversionException ex)
        {
            throw new HyperVServiceException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Shows the hardware of the virtual machine.
    /// </summary>
    /// <param name="machine">The virtual machine.</param>
    private void Show(ExportMachine machine)
    {
        DiskLines.Clear();
        foreach (ForeignDisk disk in machine.Disks)
        {
            DiskLines.Add($"{disk.Label} \u00b7 {ForeignImportDialogViewModel.FormatSize(disk.CapacityBytes)} \u00b7 {disk.Source.DisplayName}");
        }

        Warnings.Clear();
        foreach (string warning in machine.Warnings)
        {
            Warnings.Add(warning);
        }

        _machine = machine;
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(SourceSummary));
        OnPropertyChanged(nameof(HasWarnings));
    }

    /// <summary>
    /// Tells if the target path has an extension.
    /// </summary>
    /// <param name="extension">The extension with the dot.</param>
    /// <returns>True when the path ends with the extension.</returns>
    private bool HasExtension(string extension) => TargetPath.Trim().EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Changes the extension of the target path from a radio button. A cleared radio button does not change the path.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="extension">The extension of the radio button.</param>
    private void SetExtension(bool isChecked, string extension)
    {
        if (isChecked && !HasExtension(extension))
        {
            string path = TargetPath.Trim();
            TargetPath = (IsOva || IsOvf ? path[..^extension.Length] : path) + extension;
        }
    }

    /// <summary>
    /// Makes a text with a number and a noun, for example "1 processor" or "2 processors".
    /// </summary>
    /// <param name="count">The number.</param>
    /// <param name="noun">The noun for one item.</param>
    /// <returns>The text.</returns>
    private static string Count(int count, string noun) => $"{count.ToString(CultureInfo.InvariantCulture)} {noun}{(count == 1 ? string.Empty : "s")}";
}
