using HyperVmware.Models.Settings;
using HyperVmware.Services;
using HyperVmware.Services.Settings;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The view model of the "Virtual Machine Settings" dialog. It loads the settings, holds the editor,
/// and applies the changes through an <see cref="IVmSettingsService"/>.
/// </summary>
public sealed class VmSettingsDialogViewModel : ObservableObject
{
    private readonly IVmSettingsService _service;
    private VmSettingsEditor? _editor;
    private bool _isBusy;
    private string? _errorText;
    private string _statusText = string.Empty;

    /// <summary>
    /// Makes the view model. Call <see cref="LoadAsync"/> to read the settings.
    /// </summary>
    /// <param name="service">The settings service of the connected host.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine name, for the title before the settings load.</param>
    public VmSettingsDialogViewModel(IVmSettingsService service, string vmId, string vmName)
    {
        _service = service;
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
    public string Title => $"{VmName} - Virtual Machine Settings";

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

    /// <summary>True while the dialog reads or applies the settings.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseCommandChecks();
            }
        }
    }

    /// <summary>The last error. Null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True when <see cref="ErrorText"/> has a value.</summary>
    public bool HasError => _errorText is not null;

    /// <summary>A short status text, for example "Applying changes...".</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Adds the device type in the command parameter (an <see cref="AddableDevice"/> value).</summary>
    public DelegateCommand AddCommand { get; }

    /// <summary>Removes the selected device.</summary>
    public DelegateCommand RemoveCommand { get; }

    /// <summary>
    /// Reads the settings from the host and makes a new editor. Changes that were not applied are lost.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>True when the settings loaded.</returns>
    public async Task<bool> LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        StatusText = "Reading the settings...";
        try
        {
            VmHardwareSettings settings = await _service.GetSettingsAsync(VmId, cancellationToken);
            Editor = new VmSettingsEditor(settings);
            VmName = settings.General.Name;
            OnPropertyChanged(nameof(VmName));
            OnPropertyChanged(nameof(Title));
            return true;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            return false;
        }
        finally
        {
            StatusText = string.Empty;
            IsBusy = false;
        }
    }

    /// <summary>
    /// Validates all the pages and sends the changes to the host. After a success, the method reads the settings again.
    /// After a failure, the method also reads the settings again, because some steps can be applied. The error stays visible.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>True when all the changes were applied (or there were no changes).</returns>
    public async Task<bool> ApplyAsync(CancellationToken cancellationToken = default)
    {
        if (Editor is not { } editor || IsBusy)
        {
            return false;
        }

        IReadOnlyList<string> errors = editor.Validate();
        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors);
            editor.SelectedPage = editor.AllPages.First(p => p.HasError);
            return false;
        }

        VmHardwareSettings edited = editor.Build();
        if (VmSettingsChangePlan.Create(editor.Original, edited).IsEmpty)
        {
            ErrorText = null;
            return true;
        }

        IsBusy = true;
        StatusText = "Applying the changes...";
        ErrorText = null;
        bool ok;
        try
        {
            await _service.ApplyAsync(editor.Original, edited, cancellationToken);
            ok = true;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message + Environment.NewLine + "The changes before this step were applied. The dialog shows the settings as they are now.";
            ok = false;
        }
        finally
        {
            IsBusy = false;
        }

        string? error = ErrorText;
        string selected = editor.SelectedPage?.Title ?? string.Empty;
        await LoadAsync(cancellationToken);
        ErrorText ??= error;
        if (Editor is { } reloaded)
        {
            reloaded.SelectedPage = reloaded.AllPages.FirstOrDefault(p => p.Title == selected) ?? reloaded.SelectedPage;
        }

        return ok && ErrorText is null;
    }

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
