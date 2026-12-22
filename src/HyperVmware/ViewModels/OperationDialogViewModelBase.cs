using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The base class of the view models of dialogs that run one long operation on the host, for example
/// export, import and clone. It runs the operation, shows the progress, shows the errors and lets the user
/// stop the operation. A subclass gives the settings and the operation in <see cref="RunCoreAsync"/>.
/// </summary>
public abstract class OperationDialogViewModelBase : ObservableObject
{
    private CancellationTokenSource? _cancellation;
    private bool _isBusy;
    private bool _isDone;
    private int _percent;
    private string _stepText = string.Empty;
    private string? _errorText;

    /// <summary>
    /// Makes the base view model.
    /// </summary>
    protected OperationDialogViewModelBase()
    {
        StartCommand = new RelayCommand(async _ => await StartAsync(), _ => !IsBusy && !IsDone && CanStart);
        CancelCommand = new RelayCommand(_ => Cancel());
    }

    /// <summary>Occurs when the operation is complete without an error.</summary>
    public event EventHandler? Completed;

    /// <summary>Occurs when the dialog must close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The dialog title.</summary>
    public abstract string Title { get; }

    /// <summary>The text of the start button, for example "_Export".</summary>
    public abstract string StartText { get; }

    /// <summary>
    /// True when the Browse buttons can open the local file dialogs. The paths are on the host,
    /// so Browse is correct only when the host is this computer.
    /// </summary>
    public bool CanBrowse { get; init; } = true;

    /// <summary>Starts the operation.</summary>
    public RelayCommand StartCommand { get; }

    /// <summary>Stops the operation when it runs. Closes the dialog when it does not run.</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>True while the operation runs. The settings cannot change while it runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsEditable));
                OnPropertyChanged(nameof(CancelText));
            }
        }
    }

    /// <summary>True after the operation is complete without an error.</summary>
    public bool IsDone
    {
        get => _isDone;
        private set
        {
            if (SetProperty(ref _isDone, value))
            {
                OnPropertyChanged(nameof(IsEditable));
                OnPropertyChanged(nameof(CancelText));
            }
        }
    }

    /// <summary>True when the user can change the settings.</summary>
    public bool IsEditable => !IsBusy && !IsDone;

    /// <summary>The text of the cancel button: "Stop" while the operation runs, "Close" after it, "Cancel" before it.</summary>
    public string CancelText => IsBusy ? "Stop" : IsDone ? "Close" : "Cancel";

    /// <summary>The percent complete, from 0 to 100.</summary>
    public int Percent
    {
        get => _percent;
        private set => SetProperty(ref _percent, value);
    }

    /// <summary>The text of the step that runs, or the result.</summary>
    public string StepText
    {
        get => _stepText;
        private set => SetProperty(ref _stepText, value);
    }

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

    /// <summary>True when the settings are sufficient to start. The service does the full check.</summary>
    protected abstract bool CanStart { get; }

    /// <summary>
    /// Runs the operation and gives the result text, for example "Exported Web01 to D:\Exports".
    /// </summary>
    /// <param name="progress">Gets the progress.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result text.</returns>
    protected abstract Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken);

    /// <summary>
    /// Runs the operation. Shows the result, the error or "Stopped" at the end.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public async Task StartAsync()
    {
        if (IsBusy || IsDone)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        ErrorText = null;
        Percent = 0;
        IsBusy = true;

        // A report can arrive after the end of the operation. It must not replace the result.
        var gate = new object();
        bool ended = false;
        var progress = new Progress<VmTransferProgress>(p =>
        {
            lock (gate)
            {
                if (!ended)
                {
                    Percent = p.Percent;
                    StepText = p.Step;
                }
            }
        });

        try
        {
            string result;
            try
            {
                result = await RunCoreAsync(progress, cancellation.Token);
            }
            finally
            {
                lock (gate)
                {
                    ended = true;
                }
            }

            Percent = 100;
            StepText = result;
            IsDone = true;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            StepText = "Stopped.";
            Percent = 0;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            StepText = string.Empty;
            Percent = 0;
        }
        finally
        {
            _cancellation = null;
            IsBusy = false;
        }
    }

    /// <summary>
    /// Stops the operation when it runs. Asks to close the dialog when it does not run.
    /// </summary>
    public void Cancel()
    {
        if (_cancellation is { } running)
        {
            StepText = "Stopping...";
            running.Cancel();
            return;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
