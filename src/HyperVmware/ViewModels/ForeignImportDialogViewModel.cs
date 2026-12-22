using System.Collections.ObjectModel;
using System.Globalization;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The virtual switch of one source network in the Import VMware or OVF dialog.
/// </summary>
public sealed class NetworkMappingViewModel : ObservableObject
{
    /// <summary>The list text for "no switch". The adapter is added, but not connected.</summary>
    public const string NotConnected = "(Not connected)";

    private string _selectedSwitch;

    /// <summary>
    /// Makes the mapping.
    /// </summary>
    /// <param name="networkName">The source network.</param>
    /// <param name="adapterCount">The number of source adapters on the network.</param>
    /// <param name="switches">The switch names of the host, with <see cref="NotConnected"/> first.</param>
    /// <param name="selectedSwitch">The first selection.</param>
    public NetworkMappingViewModel(string networkName, int adapterCount, IReadOnlyList<string> switches, string selectedSwitch)
    {
        NetworkName = networkName;
        AdapterCount = adapterCount;
        Switches = switches;
        _selectedSwitch = selectedSwitch;
    }

    /// <summary>The source network, for example "VM Network" or "NAT".</summary>
    public string NetworkName { get; }

    /// <summary>The number of source adapters on the network.</summary>
    public int AdapterCount { get; }

    /// <summary>The text in front of the switch list, for example "NAT (2 adapters):".</summary>
    public string Label => AdapterCount == 1 ? NetworkName + ":" : $"{NetworkName} ({AdapterCount.ToString(CultureInfo.InvariantCulture)} adapters):";

    /// <summary>The switch names of the host, with <see cref="NotConnected"/> first.</summary>
    public IReadOnlyList<string> Switches { get; }

    /// <summary>The selected switch, or <see cref="NotConnected"/>.</summary>
    public string SelectedSwitch
    {
        get => _selectedSwitch;
        set => SetProperty(ref _selectedSwitch, value);
    }

    /// <summary>The switch for the import settings. Null for <see cref="NotConnected"/>.</summary>
    public string? SwitchName => SelectedSwitch == NotConnected ? null : SelectedSwitch;
}

/// <summary>
/// The view model of the "Import VMware or OVF Virtual Machine" dialog. The user selects a .vmx, .ovf, .ova or .vmdk file
/// on the host. The dialog reads it, shows the hardware and the warnings, and lets the user change the name, the folder,
/// the generation, the memory, the processors, the boot disk and the switch of each network. Import converts the disks
/// to VHDX and makes the Hyper-V virtual machine.
/// </summary>
public sealed class ForeignImportDialogViewModel : OperationDialogViewModelBase
{
    private readonly ForeignVmImporter _importer;
    private ProvisioningDefaults? _defaults;
    private string _sourcePath = string.Empty;
    private ForeignVm? _source;
    private bool _isReading;
    private string _name = string.Empty;
    private string _location = string.Empty;
    private int _generation = 2;
    private long _memoryMB = 2048;
    private int _processors = 2;
    private string? _bootDisk;
    private bool _keepMacAddresses;
    private bool _startAfterImport;
    private bool _verifyManifest = true;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="importer">The importer of the connected host.</param>
    public ForeignImportDialogViewModel(ForeignVmImporter importer)
    {
        _importer = importer;
        ReadCommand = new RelayCommand(async _ => await ReadAsync(), _ => IsEditable && !IsReading && !string.IsNullOrWhiteSpace(SourcePath));
    }

    /// <inheritdoc />
    public override string Title => "Import VMware or OVF Virtual Machine";

    /// <inheritdoc />
    public override string StartText => "_Import";

    /// <summary>Reads the source file and fills the settings.</summary>
    public RelayCommand ReadCommand { get; }

    /// <summary>The .vmx, .ovf, .ova or .vmdk file on the host. A change clears the source that was read.</summary>
    public string SourcePath
    {
        get => _sourcePath;
        set
        {
            if (SetProperty(ref _sourcePath, value))
            {
                Source = null;
            }
        }
    }

    /// <summary>True while the dialog reads the source.</summary>
    public bool IsReading
    {
        get => _isReading;
        private set => SetProperty(ref _isReading, value);
    }

    /// <summary>The source that was read. Null before Read, or after a change of <see cref="SourcePath"/>.</summary>
    public ForeignVm? Source
    {
        get => _source;
        private set
        {
            if (SetProperty(ref _source, value))
            {
                OnPropertyChanged(nameof(HasSource));
                OnPropertyChanged(nameof(SourceSummary));
                OnPropertyChanged(nameof(HasManifest));
                OnPropertyChanged(nameof(HasWarnings));
            }
        }
    }

    /// <summary>True after a good Read.</summary>
    public bool HasSource => Source is not null;

    /// <summary>One line about the source, for example "VMware VM · UEFI · Windows (windows2019srv-64)".</summary>
    public string SourceSummary => Source is not { } vm ? string.Empty : string.Join(" \u00b7 ", new[]
    {
        vm.Kind switch
        {
            ForeignSourceKind.Vmx => "VMware virtual machine",
            ForeignSourceKind.Ovf => "OVF package",
            ForeignSourceKind.Ova => "OVA package",
            _ => "VMware disk",
        },
        vm.Uefi ? (vm.SecureBoot ? "UEFI with Secure Boot" : "UEFI") : "BIOS",
        vm.GuestOsId.Length > 0 ? $"{vm.GuestOsFamily} ({vm.GuestOsId})" : "guest not known",
        $"{vm.MemoryMB.ToString(CultureInfo.InvariantCulture)} MB",
        vm.Processors == 1 ? "1 processor" : $"{vm.Processors.ToString(CultureInfo.InvariantCulture)} processors",
    });

    /// <summary>The disks of the source, as display lines, for example "scsi0:0 · 40.0 GB · web01.vmdk".</summary>
    public ObservableCollection<string> DiskLines { get; } = new();

    /// <summary>The labels of the disks, for the boot disk list.</summary>
    public ObservableCollection<string> DiskLabels { get; } = new();

    /// <summary>The texts about the parts of the source that are not copied.</summary>
    public ObservableCollection<string> Warnings { get; } = new();

    /// <summary>True when <see cref="Warnings"/> has items.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>The switch of each source network.</summary>
    public ObservableCollection<NetworkMappingViewModel> Networks { get; } = new();

    /// <summary>True when the source is an OVF package with a manifest.</summary>
    public bool HasManifest => Source?.Manifest is not null;

    /// <summary>The name of the new virtual machine.</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>The parent folder on the host. The virtual machine gets its own folder in it.</summary>
    public string Location
    {
        get => _location;
        set => SetProperty(ref _location, value);
    }

    /// <summary>The generations for the list.</summary>
    public IReadOnlyList<int> Generations { get; } = new[] { 1, 2 };

    /// <summary>The Hyper-V generation: 2 for UEFI, 1 for BIOS. The source firmware gives the first value.</summary>
    public int Generation
    {
        get => _generation;
        set => SetProperty(ref _generation, value);
    }

    /// <summary>The memory in megabytes.</summary>
    public long MemoryMB
    {
        get => _memoryMB;
        set => SetProperty(ref _memoryMB, value);
    }

    /// <summary>The number of virtual processors.</summary>
    public int Processors
    {
        get => _processors;
        set => SetProperty(ref _processors, value);
    }

    /// <summary>The label of the boot disk.</summary>
    public string? BootDisk
    {
        get => _bootDisk;
        set => SetProperty(ref _bootDisk, value);
    }

    /// <summary>True to keep the MAC addresses of the source.</summary>
    public bool KeepMacAddresses
    {
        get => _keepMacAddresses;
        set => SetProperty(ref _keepMacAddresses, value);
    }

    /// <summary>True to start the virtual machine after the import.</summary>
    public bool StartAfterImport
    {
        get => _startAfterImport;
        set => SetProperty(ref _startAfterImport, value);
    }

    /// <summary>True to check the package files against the manifest before the conversion.</summary>
    public bool VerifyManifest
    {
        get => _verifyManifest;
        set => SetProperty(ref _verifyManifest, value);
    }

    /// <summary>The settings from the current values.</summary>
    public ForeignImportSettings Settings => new()
    {
        Name = Name.Trim(),
        Location = Location.Trim(),
        Generation = Generation,
        MemoryMB = MemoryMB,
        Processors = Processors,
        BootDisk = BootDisk,
        SwitchMap = Networks.ToDictionary(n => n.NetworkName, n => n.SwitchName, StringComparer.OrdinalIgnoreCase),
        KeepMacAddresses = KeepMacAddresses,
        StartAfterImport = StartAfterImport,
        VerifyManifest = VerifyManifest,
    };

    /// <inheritdoc />
    protected override bool CanStart =>
        Source is not null && !IsReading && !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Location);

    /// <summary>
    /// Reads the source and fills the settings from it and from the host defaults.
    /// </summary>
    /// <returns>A task that completes when the source is read, or when the read failed.</returns>
    public async Task ReadAsync()
    {
        if (IsReading || string.IsNullOrWhiteSpace(SourcePath))
        {
            return;
        }

        IsReading = true;
        ErrorText = null;
        try
        {
            _defaults ??= await _importer.GetDefaultsAsync();
            ForeignVm vm = await _importer.LoadAsync(SourcePath.Trim());
            Fill(vm, _defaults);
        }
        catch (Exception ex) when (ex is ConversionException or ProvisioningException)
        {
            Source = null;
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
        ForeignVm source = Source ?? throw new HyperVServiceException("Read the source first.");
        ForeignImportPlan plan = ForeignImportPlan.Create(source, Settings);
        var importProgress = new SyncProgress(p => progress.Report(new VmTransferProgress(p.Percent, p.Step)));
        try
        {
            ForeignImportResult result = await _importer.ImportAsync(plan, importProgress, cancellationToken);
            return result.Warning is null ? $"Imported \"{result.Name}\"." : $"Imported \"{result.Name}\". {result.Warning}";
        }
        catch (ConversionException ex)
        {
            throw new HyperVServiceException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Fills the settings and the lists from a source.
    /// </summary>
    /// <param name="vm">The source.</param>
    /// <param name="defaults">The host defaults.</param>
    private void Fill(ForeignVm vm, ProvisioningDefaults defaults)
    {
        Name = vm.Name;
        if (string.IsNullOrWhiteSpace(Location))
        {
            Location = defaults.VmLocation;
        }

        Generation = vm.Generation;
        MemoryMB = vm.MemoryMB + (vm.MemoryMB % 2);
        Processors = Math.Clamp(vm.Processors, 1, defaults.Platform.MaxProcessorsFor(vm.Generation));

        DiskLines.Clear();
        DiskLabels.Clear();
        foreach (ForeignDisk disk in vm.DisksInBootOrder())
        {
            DiskLines.Add($"{disk.Label} \u00b7 {FormatSize(disk.CapacityBytes)} \u00b7 {disk.Source.DisplayName}");
            DiskLabels.Add(disk.Label);
        }

        BootDisk = DiskLabels.FirstOrDefault();

        Warnings.Clear();
        foreach (string warning in vm.Warnings)
        {
            Warnings.Add(warning);
        }

        var switches = new List<string> { NetworkMappingViewModel.NotConnected };
        switches.AddRange(defaults.Switches);
        string first = defaults.DefaultSwitch ?? NetworkMappingViewModel.NotConnected;
        Networks.Clear();
        foreach (string network in vm.NetworkNames)
        {
            // A switch with the same name as the source network is the best match (for example an ESXi port group).
            string match = defaults.Switches.FirstOrDefault(s => s.Equals(network, StringComparison.OrdinalIgnoreCase)) ?? first;
            int count = vm.NetworkAdapters.Count(a => a.NetworkName.Equals(network, StringComparison.OrdinalIgnoreCase));
            Networks.Add(new NetworkMappingViewModel(network, count, switches, match));
        }

        Source = vm;
    }

    /// <summary>
    /// Formats a disk size, for example "40.0 GB" or "512 MB".
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The text.</returns>
    public static string FormatSize(long bytes) =>
        bytes >= 1L << 30
            ? (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
            : (bytes >> 20).ToString(CultureInfo.InvariantCulture) + " MB";

    /// <summary>
    /// A progress that calls its action on the thread of the report. The progress of the base class moves the values to the UI thread.
    /// </summary>
    /// <param name="action">The action.</param>
    private sealed class SyncProgress(Action<ImportProgress> action) : IProgress<ImportProgress>
    {
        /// <inheritdoc />
        public void Report(ImportProgress value) => action(value);
    }
}
