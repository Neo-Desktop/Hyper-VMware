namespace HyperVmware.ViewModels;

/// <summary>
/// The shared part of the windows that read and change settings of a host, for example the Virtual Network Editor and the
/// Virtual SAN Manager: the busy state, the status text and the error text.
/// </summary>
public abstract class HostToolViewModel : ObservableObject
{
    private string? _errorText;
    private string _statusText = string.Empty;
    private bool _isBusy;

    /// <summary>The last error text. Null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        protected set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True when <see cref="ErrorText"/> has a value.</summary>
    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>The status text at the bottom of the window.</summary>
    public string StatusText
    {
        get => _statusText;
        protected set => SetProperty(ref _statusText, value);
    }

    /// <summary>True while the window reads or writes the host.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    /// <summary>True while the window does not read or write the host.</summary>
    public bool IsIdle => !_isBusy;

    /// <summary>The host display name, for the window title.</summary>
    public abstract string HostName { get; }

    /// <summary>True when there are edits that are not applied.</summary>
    public abstract bool HasChanges { get; }

    /// <summary>
    /// Connects to the host and reads the values. Edits that are not applied are discarded.
    /// </summary>
    /// <returns>A task that completes when the values are read.</returns>
    public abstract Task LoadAsync();

    /// <summary>
    /// Checks the edits and sends them to the host.
    /// </summary>
    /// <returns>True when all edits are applied, or when there are none.</returns>
    public abstract Task<bool> ApplyAsync();
}
