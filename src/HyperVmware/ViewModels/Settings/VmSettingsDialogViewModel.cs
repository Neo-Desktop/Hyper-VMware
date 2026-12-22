using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The view model of the "Virtual Machine Settings" dialog. It holds the editor and adds and removes devices.
/// <see cref="SettingsDialogViewModelBase{TSettings}"/> reads and applies the settings through an <see cref="IVmSettingsService"/>.
/// </summary>
public sealed class VmSettingsDialogViewModel : SettingsDialogViewModelBase<VmHardwareSettings>
{
    private readonly IVmSettingsService _service;
    private readonly VmSnapshotInfo? _snapshot;
    private VmSettingsEditor? _editor;

    /// <summary>
    /// Makes the view model. Call <see cref="SettingsDialogViewModelBase{TSettings}.LoadAsync"/> to read the settings.
    /// </summary>
    /// <param name="service">The settings service of the connected host.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine name, for the title before the settings load.</param>
    /// <param name="snapshot">The snapshot to show, read-only. Null to edit the current settings.</param>
    public VmSettingsDialogViewModel(IVmSettingsService service, string vmId, string vmName, VmSnapshotInfo? snapshot = null)
    {
        _service = service;
        _snapshot = snapshot;
        VmId = vmId;
        VmName = vmName;

        AddCommand = new DelegateCommand(p => Add(p), p => p is AddableDevice kind && !IsBusy && Editor?.CanAdd(kind) == true);
        RemoveCommand = new DelegateCommand(_ => Remove(), _ => !IsBusy && Editor?.SelectedPage is DevicePageViewModel { CanRemove: true });
    }

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine name.</summary>
    public string VmName { get; private set; }

    /// <summary>The window title, for example "Ubuntu - Virtual Machine Settings".</summary>
    public string Title => _snapshot is null ? $"{VmName} - Virtual Machine Settings" : $"{VmName} - Settings of Snapshot \"{_snapshot.Name}\"";

    /// <summary>True when the dialog shows the settings of a snapshot. The user cannot change them.</summary>
    public bool IsReadOnly => _snapshot is not null;

    /// <summary>True when the user can change the settings. It shows the OK, Apply, Add and Remove buttons.</summary>
    public bool CanEdit => !IsReadOnly;

    /// <summary>The editor with the pages. Null until the settings load.</summary>
    public VmSettingsEditor? Editor
    {
        get => _editor;
        private set
        {
            if (_editor is not null)
            {
                _editor.PropertyChanged -= OnEditorPropertyChanged;
            }

            if (SetProperty(ref _editor, value))
            {
                if (value is not null)
                {
                    value.PropertyChanged += OnEditorPropertyChanged;
                }

                OnPropertyChanged(nameof(IsRunning));
                RaiseCommandChecks();
            }
        }
    }

    /// <summary>True when the virtual machine runs. The dialog then shows a note that some settings are read-only.</summary>
    public bool IsRunning => Editor?.IsRunning == true;

    /// <summary>Adds the device type in the command parameter (an <see cref="AddableDevice"/> value).</summary>
    public DelegateCommand AddCommand { get; }

    /// <summary>Removes the selected device.</summary>
    public DelegateCommand RemoveCommand { get; }

    /// <inheritdoc />
    protected override string? SelectedPageTitle => Editor?.SelectedPage?.Title;

    /// <inheritdoc />
    protected override Task<VmHardwareSettings> ReadAsync(CancellationToken cancellationToken) =>
        _snapshot is null
            ? _service.GetSettingsAsync(VmId, cancellationToken)
            : _service.GetSnapshotSettingsAsync(VmId, _snapshot, cancellationToken);

    /// <inheritdoc />
    protected override void OnLoaded(VmHardwareSettings settings)
    {
        Editor = new VmSettingsEditor(settings);
        if (_snapshot is null)
        {
            // The name in the settings of a snapshot is the name of the snapshot.
            VmName = settings.General.Name;
        }

        OnPropertyChanged(nameof(VmName));
        OnPropertyChanged(nameof(Title));
    }

    /// <inheritdoc />
    protected override IReadOnlyList<string> ValidatePages() => Editor?.Validate() ?? Array.Empty<string>();

    /// <inheritdoc />
    protected override void SelectFirstError()
    {
        if (Editor is { } editor)
        {
            editor.SelectedPage = editor.AllPages.First(p => p.HasError);
        }
    }

    /// <inheritdoc />
    protected override VmHardwareSettings BuildEdited() => Editor!.Build();

    /// <inheritdoc />
    protected override bool HasChanges(VmHardwareSettings original, VmHardwareSettings edited) =>
        original.AutoProtect != edited.AutoProtect || original.PowerOff != edited.PowerOff || !VmSettingsChangePlan.Create(original, edited).IsEmpty;

    /// <inheritdoc />
    protected override Task WriteAsync(VmHardwareSettings original, VmHardwareSettings edited, CancellationToken cancellationToken) =>
        _service.ApplyAsync(original, edited, cancellationToken);

    /// <inheritdoc />
    protected override void SelectPage(string title)
    {
        if (Editor is { } reloaded)
        {
            reloaded.SelectedPage = reloaded.AllPages.FirstOrDefault(p => p.Title == title) ?? reloaded.SelectedPage;
        }
    }

    /// <inheritdoc />
    protected override void OnBusyChanged() => RaiseCommandChecks();

    /// <summary>
    /// Adds a device.
    /// </summary>
    /// <param name="parameter">The <see cref="AddableDevice"/> value.</param>
    private void Add(object? parameter)
    {
        if (parameter is AddableDevice kind && Editor is { } editor && editor.CanAdd(kind))
        {
            editor.Add(kind);
            RaiseCommandChecks();
        }
    }

    /// <summary>
    /// Removes the selected device.
    /// </summary>
    private void Remove()
    {
        if (Editor is { } editor && editor.Remove(editor.SelectedPage))
        {
            RaiseCommandChecks();
        }
    }

    /// <summary>
    /// Does the command checks again when the selected page changes.
    /// </summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VmSettingsEditor.SelectedPage))
        {
            RaiseCommandChecks();
        }
    }

    /// <summary>
    /// Tells the bound buttons to do their checks again.
    /// </summary>
    private void RaiseCommandChecks()
    {
        AddCommand.RaiseCanExecuteChanged();
        RemoveCommand.RaiseCanExecuteChanged();
    }
}
