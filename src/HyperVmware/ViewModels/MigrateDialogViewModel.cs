using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Migration;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the Migrate dialog. It moves one virtual machine to a different connected host, to a different
/// folder on its host, or both, as the Migrate wizard of vSphere. <see cref="OperationDialogViewModelBase"/> runs the move,
/// shows the progress and the errors, and lets the user stop it.
/// </summary>
public sealed class MigrateDialogViewModel : OperationDialogViewModelBase
{
    private readonly IVmMigrationService _service;
    private readonly VmItemViewModel _vm;
    private VmMigrationScope _scope;
    private string? _destinationHost;
    private string _destinationFolder;
    private bool _keepSourceFiles;
    private bool _isChecking;
    private string _checkText = string.Empty;

    /// <summary>
    /// Makes the view model for one virtual machine.
    /// </summary>
    /// <param name="service">The migration service of the host that has the virtual machine.</param>
    /// <param name="vm">The virtual machine to move.</param>
    /// <param name="sourceHost">The display name of the host that has the virtual machine.</param>
    /// <param name="destinationHosts">The names of the other connected hosts. The source host must not be in the list.</param>
    /// <param name="preferredHost">The destination host to select first, for example the host that the user dropped the virtual machine on. Null selects the first host.</param>
    /// <param name="liveMigrationSetup">
    /// Reads the live migration setting of the hosts and opens Hyper-V Settings to turn it on. Null when the dialog
    /// does not check the setting.
    /// </param>
    public MigrateDialogViewModel(
        IVmMigrationService service,
        VmItemViewModel vm,
        string sourceHost,
        IReadOnlyList<string> destinationHosts,
        string? preferredHost = null,
        ILiveMigrationSetup? liveMigrationSetup = null)
    {
        LiveMigration = liveMigrationSetup is null ? null : new LiveMigrationStatus(liveMigrationSetup);
        _service = service;
        _vm = vm;
        SourceHost = sourceHost;
        DestinationHosts = destinationHosts;
        _destinationHost = destinationHosts.FirstOrDefault(h => h.Equals(preferredHost, StringComparison.OrdinalIgnoreCase))
            ?? destinationHosts.FirstOrDefault();
        _destinationFolder = $@"C:\Hyper-V\{vm.Name}";

        // A move to a different host with the files works without shared storage, so it is the best first choice.
        _scope = destinationHosts.Count > 0 ? VmMigrationScope.HostAndStorage : VmMigrationScope.Storage;
        CheckCommand = new RelayCommand(async _ => await CheckAsync(), _ => IsEditable && !_isChecking && Problem is null);
    }

    /// <inheritdoc />
    public override string Title => $"Migrate {_vm.Name}";

    /// <inheritdoc />
    public override string StartText => "_Migrate";

    /// <summary>The name of the virtual machine.</summary>
    public string VmName => _vm.Name;

    /// <summary>The display name of the host that has the virtual machine.</summary>
    public string SourceHost { get; }

    /// <summary>The names of the other connected hosts.</summary>
    public IReadOnlyList<string> DestinationHosts { get; }

    /// <summary>True when at least one other host is connected, so that the virtual machine can change its host.</summary>
    public bool HasDestinationHosts => DestinationHosts.Count > 0;

    /// <summary>True when no other host is connected. The dialog then tells the user to connect a second host.</summary>
    public bool NoDestinationHosts => DestinationHosts.Count == 0;

    /// <summary>The migration mode for the current power state, or null when the state does not permit a migration.</summary>
    public VmMigrationMode? Mode => VmMigrationRules.ModeFor(_vm.State);

    /// <summary>A sentence that tells how the virtual machine moves.</summary>
    public string ModeText => VmMigrationRules.ModeText(Mode);

    /// <summary>True to change the host only. The files stay where they are.</summary>
    public bool ScopeHost
    {
        get => _scope == VmMigrationScope.Host;
        set => SetScope(value, VmMigrationScope.Host);
    }

    /// <summary>True to change the host and to copy the files to a folder on the new host.</summary>
    public bool ScopeHostAndStorage
    {
        get => _scope == VmMigrationScope.HostAndStorage;
        set => SetScope(value, VmMigrationScope.HostAndStorage);
    }

    /// <summary>True to move the files to a new folder on the same host.</summary>
    public bool ScopeStorage
    {
        get => _scope == VmMigrationScope.Storage;
        set => SetScope(value, VmMigrationScope.Storage);
    }

    /// <summary>True when the selected scope needs a destination host.</summary>
    public bool NeedsHost => _scope != VmMigrationScope.Storage;

    /// <summary>True when the selected scope needs a destination folder.</summary>
    public bool NeedsFolder => _scope != VmMigrationScope.Host;

    /// <summary>The label above the folder box. It tells on which host the folder is.</summary>
    public string FolderLabel => _scope == VmMigrationScope.Storage
        ? $"Move the _files to this folder on {SourceHost}:"
        : $"Copy the _files to this folder on {_destinationHost ?? "the destination host"}:";

    /// <summary>
    /// True when the destination folder is on this computer, so that Browse can open the local folder dialog.
    /// </summary>
    public bool CanBrowseFolder
    {
        get
        {
            string? folderHost = _scope == VmMigrationScope.Storage ? SourceHost : _destinationHost;
            return !string.IsNullOrWhiteSpace(folderHost) && HostConnection.IsLocalName(folderHost);
        }
    }

    /// <summary>The selected destination host.</summary>
    public string? DestinationHost
    {
        get => _destinationHost;
        set
        {
            if (SetProperty(ref _destinationHost, value))
            {
                SettingsChanged();
                _ = RefreshLiveMigrationAsync();
            }
        }
    }

    /// <summary>The destination folder on the host.</summary>
    public string DestinationFolder
    {
        get => _destinationFolder;
        set
        {
            if (SetProperty(ref _destinationFolder, value ?? string.Empty))
            {
                SettingsChanged();
            }
        }
    }

    /// <summary>True to keep the virtual hard disks in the old location after the move.</summary>
    public bool KeepSourceFiles
    {
        get => _keepSourceFiles;
        set => SetProperty(ref _keepSourceFiles, value);
    }

    /// <summary>The result of the last compatibility check. An empty string before a check and after a change of the settings.</summary>
    public string CheckText
    {
        get => _checkText;
        private set => SetProperty(ref _checkText, value);
    }

    /// <summary>True while the compatibility check runs.</summary>
    public bool IsChecking
    {
        get => _isChecking;
        private set => SetProperty(ref _isChecking, value);
    }

    /// <summary>
    /// The live migration state of the source host and the destination host, with the command that turns live migration on.
    /// Null when the dialog does not check the setting.
    /// </summary>
    public LiveMigrationStatus? LiveMigration { get; }

    /// <summary>The problem of the current settings, or null when they are correct. The dialog shows it below the settings.</summary>
    public string? Problem => VmMigrationRules.Check(_vm.State, SourceHost, Options);

    /// <summary>The migration settings from the current values.</summary>
    public VmMigrationOptions Options => new(
        _scope,
        NeedsHost ? _destinationHost : null,
        NeedsFolder ? _destinationFolder.Trim() : null,
        NeedsFolder && _keepSourceFiles);

    /// <summary>Asks the host if the migration is possible, without a change.</summary>
    public RelayCommand CheckCommand { get; }

    /// <inheritdoc />
    protected override bool CanStart => Problem is null && !_isChecking;

    /// <summary>
    /// Asks the host if the migration is possible, and shows the answer in <see cref="CheckText"/>.
    /// </summary>
    /// <returns>A task that completes when the check is complete.</returns>
    public async Task CheckAsync()
    {
        if (_isChecking || Problem is not null)
        {
            return;
        }

        IsChecking = true;
        CheckText = "Checking...";
        try
        {
            await RefreshLiveMigrationAsync();
            IReadOnlyList<string> problems = await _service.CheckAsync(_vm.Id, _vm.State, Options);
            CheckText = problems.Count == 0
                ? "Compatibility check passed."
                : "Compatibility check found problems:\n" + string.Join("\n", problems.Select(p => "- " + p));
        }
        catch (HyperVServiceException ex)
        {
            CheckText = ex.Message;
        }
        finally
        {
            IsChecking = false;
        }
    }

    /// <summary>
    /// Reads the live migration setting of the source host and the destination host again.
    /// A move of the storage only does not need live migration, so the result is then empty.
    /// </summary>
    /// <returns>A task that completes when <see cref="LiveMigration"/> is current.</returns>
    public Task RefreshLiveMigrationAsync() =>
        LiveMigration?.RefreshAsync(NeedsHost && _destinationHost is { } destination
            ? new[] { SourceHost, destination }
            : Array.Empty<string>()) ?? Task.CompletedTask;

    /// <inheritdoc />
    protected override async Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
    {
        VmMigrationOptions options = Options;
        await _service.MigrateAsync(_vm.Id, _vm.State, options, progress, cancellationToken);
        return VmMigrationRules.ResultText(_vm.Name, options);
    }

    /// <summary>
    /// Sets the scope from a radio button. A cleared radio button does not change the value.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="value">The scope of the radio button.</param>
    private void SetScope(bool isChecked, VmMigrationScope value)
    {
        if (!isChecked || _scope == value)
        {
            return;
        }

        _scope = value;
        OnPropertyChanged(nameof(ScopeHost));
        OnPropertyChanged(nameof(ScopeHostAndStorage));
        OnPropertyChanged(nameof(ScopeStorage));
        OnPropertyChanged(nameof(NeedsHost));
        OnPropertyChanged(nameof(NeedsFolder));
        SettingsChanged();
        _ = RefreshLiveMigrationAsync();
    }

    /// <summary>
    /// Updates the values that depend on the settings, and clears the result of the last check.
    /// </summary>
    private void SettingsChanged()
    {
        OnPropertyChanged(nameof(FolderLabel));
        OnPropertyChanged(nameof(CanBrowseFolder));
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(Options));
        CheckText = string.Empty;
    }
}
