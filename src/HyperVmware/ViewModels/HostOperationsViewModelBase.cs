using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels;

/// <summary>
/// The base class of the view models of dialogs that do many short host operations, one at a time, for example
/// the Virtual Disk Utilities and the Replication dialogs. It runs an operation, shows its progress, its result or its error,
/// lets the user stop it, and updates the commands when the state changes.
/// The class does not use WPF, so that the unit tests can use the view models on all platforms.
/// </summary>
public abstract class HostOperationsViewModelBase : ObservableObject
{
    private readonly List<DelegateCommand> _commands = new();
    private CancellationTokenSource? _cancellation;
    private bool _isBusy;
    private int _percent;
    private string _stepText = string.Empty;
    private string? _errorText;

    /// <summary>
    /// Makes the base view model.
    /// </summary>
    protected HostOperationsViewModelBase()
    {
        StopCommand = new DelegateCommand(_ => _cancellation?.Cancel());
    }

    /// <summary>Stops the operation that runs.</summary>
    public DelegateCommand StopCommand { get; }

    /// <summary>True while an operation runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                Changed();
            }
        }
    }

    /// <summary>True when no operation runs. The opposite of <see cref="IsBusy"/>, for the bindings that enable the fields.</summary>
    public bool IsIdle => !_isBusy;

    /// <summary>The percent complete of the operation, from 0 to 100.</summary>
    public int Percent
    {
        get => _percent;
        private set => SetProperty(ref _percent, value);
    }

    /// <summary>The step that runs, or the result of the last operation.</summary>
    public string StepText
    {
        get => _stepText;
        protected set => SetProperty(ref _stepText, value);
    }

    /// <summary>The error of the last operation. Null when there is no error.</summary>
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

    /// <summary>
    /// Runs one operation: sets the busy state, shows the progress and shows the result, the error or "Stopped".
    /// When an operation runs, the method does nothing.
    /// </summary>
    /// <param name="step">The first progress text.</param>
    /// <param name="operation">The operation. It gets the progress and the stop token, and gives the result text.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    protected async Task RunAsync(string step, Func<IProgress<VmTransferProgress>, CancellationToken, Task<string>> operation)
    {
        if (IsBusy)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        ErrorText = null;
        Percent = 0;
        StepText = step;
        IsBusy = true;

        // Without a WPF dispatcher, Progress sends the reports to the thread pool. A late report must not
        // replace the result text, so the lock stops the reports when the operation ends.
        var progressLock = new object();
        bool ended = false;
        var progress = new Progress<VmTransferProgress>(p =>
        {
            lock (progressLock)
            {
                if (!ended)
                {
                    Percent = p.Percent;
                    StepText = p.Step;
                }
            }
        });

        // Stops the progress reports. The caller sets the end text after this call.
        void End()
        {
            lock (progressLock)
            {
                ended = true;
            }
        }

        try
        {
            string result = await operation(progress, cancellation.Token);
            End();
            StepText = result;
            Percent = 0;
        }
        catch (OperationCanceledException)
        {
            End();
            StepText = "Stopped.";
            Percent = 0;
        }
        catch (HyperVServiceException ex)
        {
            End();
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
    /// Makes a command and keeps it, so that <see cref="Changed"/> updates it.
    /// </summary>
    /// <param name="execute">The action.</param>
    /// <param name="canExecute">The check.</param>
    /// <returns>The command.</returns>
    protected DelegateCommand Command(Action<object?> execute, Func<object?, bool> canExecute)
    {
        var command = new DelegateCommand(execute, canExecute);
        _commands.Add(command);
        return command;
    }

    /// <summary>
    /// Tells the view that the checks and the commands can have a different result.
    /// </summary>
    protected void Changed()
    {
        OnChanged();
        foreach (DelegateCommand command in _commands)
        {
            command.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Sends the change events of the check properties of the subclass. <see cref="Changed"/> calls it before it updates the commands.
    /// </summary>
    protected virtual void OnChanged()
    {
    }
}
