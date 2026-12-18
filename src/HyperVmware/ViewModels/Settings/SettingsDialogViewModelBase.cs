using HyperVmware.Services;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The base class of the view models of the settings dialogs with OK, Cancel and Apply: the "Virtual Machine Settings"
/// dialog and the "Hyper-V Settings" dialog. It reads the settings, validates the pages, writes only when a value changed,
/// reads the settings again after each write and keeps the selected page. A subclass supplies the service calls and the pages.
/// </summary>
/// <typeparam name="TSettings">The type of the settings that the service reads and writes.</typeparam>
public abstract class SettingsDialogViewModelBase<TSettings> : ObservableObject
    where TSettings : class
{
    private bool _isBusy;
    private string? _errorText;
    private string _statusText = string.Empty;

    /// <summary>The settings that the service read last. Null until the settings load.</summary>
    public TSettings? Original { get; private set; }

    /// <summary>True while the dialog reads or applies the settings.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnBusyChanged();
            }
        }
    }

    /// <summary>The last error. Null when there is no error.</summary>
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
    public bool HasError => _errorText is not null;

    /// <summary>A short status text, for example "Applying the changes...".</summary>
    public string StatusText
    {
        get => _statusText;
        protected set => SetProperty(ref _statusText, value);
    }

    /// <summary>
    /// Reads the settings from the host and makes new pages. Changes that were not applied are lost.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>True when the settings loaded.</returns>
    public async Task<bool> LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        StatusText = "Reading the settings...";
        try
        {
            TSettings settings = await ReadAsync(cancellationToken);
            Original = settings;
            OnLoaded(settings);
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
        if (Original is not { } original || IsBusy)
        {
            return false;
        }

        IReadOnlyList<string> errors = ValidatePages();
        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors);
            SelectFirstError();
            return false;
        }

        TSettings edited = BuildEdited();
        if (!HasChanges(original, edited))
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
            await WriteAsync(original, edited, cancellationToken);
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
        string? selected = SelectedPageTitle;
        await LoadAsync(cancellationToken);
        ErrorText ??= error;
        if (selected is not null)
        {
            SelectPage(selected);
        }

        return ok && ErrorText is null;
    }

    /// <summary>The title of the page that the dialog shows, or null when no page is selected.</summary>
    protected abstract string? SelectedPageTitle { get; }

    /// <summary>
    /// Reads the settings from the service.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    protected abstract Task<TSettings> ReadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Makes the pages for settings that the service read.
    /// </summary>
    /// <param name="settings">The settings.</param>
    protected abstract void OnLoaded(TSettings settings);

    /// <summary>
    /// Validates all the pages.
    /// </summary>
    /// <returns>The errors, each with the title of its page. Empty when all the values are correct.</returns>
    protected abstract IReadOnlyList<string> ValidatePages();

    /// <summary>
    /// Selects the first page that has an error.
    /// </summary>
    protected abstract void SelectFirstError();

    /// <summary>
    /// Makes the settings from the values of all the pages.
    /// </summary>
    /// <returns>The edited settings.</returns>
    protected abstract TSettings BuildEdited();

    /// <summary>
    /// Gives true when the edited settings are different from the settings that the service read.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="edited">The edited settings.</param>
    /// <returns>True when a write is necessary.</returns>
    protected abstract bool HasChanges(TSettings original, TSettings edited);

    /// <summary>
    /// Writes the changes through the service.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="edited">The edited settings.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the changes.</returns>
    /// <exception cref="HyperVServiceException">A change failed.</exception>
    protected abstract Task WriteAsync(TSettings original, TSettings edited, CancellationToken cancellationToken);

    /// <summary>
    /// Selects the page with a title, after the settings load again. Nothing changes when no page has the title.
    /// </summary>
    /// <param name="title">The title of the page.</param>
    protected abstract void SelectPage(string title);

    /// <summary>
    /// Runs when <see cref="IsBusy"/> changes. Subclasses use it to update their commands.
    /// </summary>
    protected virtual void OnBusyChanged()
    {
    }
}
