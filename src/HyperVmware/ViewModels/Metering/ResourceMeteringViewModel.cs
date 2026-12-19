using HyperVmware.Metering;
using HyperVmware.Services;
using HyperVmware.Services.Metering;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.Metering;

/// <summary>
/// The view model of the Resource Metering dialog of one virtual machine. It reads the report on demand (not on a timer),
/// and turns metering on or off or resets it. The class does not use WPF, so the unit tests use it with the demo service.
/// </summary>
public sealed class ResourceMeteringViewModel : ObservableObject
{
    private readonly IVmMeteringService _service;
    private readonly Func<string, bool> _confirm;
    private VmMeteringReport? _report;
    private bool _isBusy;
    private string? _errorText;

    /// <summary>
    /// Makes the view model. Call <see cref="RefreshAsync"/> to read the values.
    /// </summary>
    /// <param name="service">The metering service of the host.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="confirm">Asks the user a yes or no question. Gives true for yes. The reset and the turn off ask first.</param>
    public ResourceMeteringViewModel(IVmMeteringService service, string vmId, string vmName, Func<string, bool> confirm)
    {
        _service = service;
        _confirm = confirm;
        VmId = vmId;
        VmName = vmName;
        RefreshCommand = new DelegateCommand(async _ => await RefreshAsync(), _ => !IsBusy);
        ToggleCommand = new DelegateCommand(async _ => await ToggleAsync(), _ => !IsBusy && _report is not null);
        ResetCommand = new DelegateCommand(async _ => await ResetAsync(), _ => !IsBusy && IsEnabled);
    }

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine name.</summary>
    public string VmName { get; }

    /// <summary>The window title.</summary>
    public string Title => $"{VmName} - Resource Metering";

    /// <summary>The last report. Null before the first read.</summary>
    public VmMeteringReport? Report
    {
        get => _report;
        private set
        {
            if (SetProperty(ref _report, value))
            {
                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(ToggleText));
                OnPropertyChanged(nameof(Rows));
                OnPropertyChanged(nameof(Traffic));
                RaiseCommandChecks();
            }
        }
    }

    /// <summary>True when metering is on.</summary>
    public bool IsEnabled => _report?.Enabled == true;

    /// <summary>True while an operation runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(StatusText));
                RaiseCommandChecks();
            }
        }
    }

    /// <summary>The error of the last operation. Null when it was done.</summary>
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

    /// <summary>The text above the values: the state and the time that the values cover.</summary>
    public string StatusText => (_isBusy, _report) switch
    {
        (true, _) => "Reading the values...",
        (_, null) => string.Empty,
        (_, { Enabled: false }) => "Resource metering is off. Turn it on to collect the processor, memory, disk and network use of this virtual machine.",
        (_, { Duration: { } d }) => $"Resource metering is on. The values cover the last {MeteringFormat.Duration(d)}.",
        _ => "Resource metering is on.",
    };

    /// <summary>The text of the on and off button.</summary>
    public string ToggleText => IsEnabled ? "Turn _Off" : "Turn _On";

    /// <summary>The label and value rows. Empty when metering is off.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Rows =>
        _report is { Enabled: true } report ? MeteringFormat.Rows(report) : Array.Empty<KeyValuePair<string, string>>();

    /// <summary>The network traffic for each remote address range. Empty when metering is off.</summary>
    public IReadOnlyList<MeteredTraffic> Traffic => _report is { Enabled: true } report ? report.Network : Array.Empty<MeteredTraffic>();

    /// <summary>Reads the values again.</summary>
    public DelegateCommand RefreshCommand { get; }

    /// <summary>Turns metering on or off.</summary>
    public DelegateCommand ToggleCommand { get; }

    /// <summary>Sets the values to zero, after a question.</summary>
    public DelegateCommand ResetCommand { get; }

    /// <summary>
    /// Reads the report.
    /// </summary>
    /// <returns>A task that completes when the read is done.</returns>
    public Task RefreshAsync() => RunAsync(() => Task.CompletedTask);

    /// <summary>
    /// Turns metering on, or off after a question, and reads the report again.
    /// </summary>
    /// <returns>A task that completes when the operation is done.</returns>
    public Task ToggleAsync()
    {
        bool enable = !IsEnabled;
        if (!enable && !_confirm($"Turn off resource metering for \"{VmName}\"? The host discards the collected values."))
        {
            return Task.CompletedTask;
        }

        return RunAsync(() => _service.SetEnabledAsync(VmId, enable));
    }

    /// <summary>
    /// Sets the values to zero after a question, and reads the report again.
    /// </summary>
    /// <returns>A task that completes when the operation is done.</returns>
    public Task ResetAsync()
    {
        if (!IsEnabled || !_confirm($"Reset the resource metering counters of \"{VmName}\"? You cannot undo a reset."))
        {
            return Task.CompletedTask;
        }

        return RunAsync(() => _service.ResetAsync(VmId));
    }

    /// <summary>
    /// Runs an operation, then reads the report. An error goes to <see cref="ErrorText"/>.
    /// </summary>
    /// <param name="operation">The operation before the read.</param>
    /// <returns>A task that completes when the read is done.</returns>
    private async Task RunAsync(Func<Task> operation)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorText = null;
        try
        {
            await operation();
            Report = await _service.GetReportAsync(VmId);
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Tells the bound buttons to do their checks again.
    /// </summary>
    private void RaiseCommandChecks()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        ToggleCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
    }
}
