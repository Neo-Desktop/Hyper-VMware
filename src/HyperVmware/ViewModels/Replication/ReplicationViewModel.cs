using System.Collections.ObjectModel;
using System.Globalization;
using HyperVmware.Models;
using HyperVmware.Models.Replication;
using HyperVmware.Services;
using HyperVmware.Services.Power;
using HyperVmware.Services.Replication;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.Replication;

/// <summary>
/// A host that the application is connected to, with the services that a planned failover needs on it.
/// </summary>
/// <param name="HostName">The host name.</param>
/// <param name="Replication">The replication service of the host.</param>
/// <param name="Power">The power service of the host.</param>
public sealed record ReplicaPeer(string HostName, IReplicationService Replication, IVmPowerService Power);

/// <summary>
/// The view model of the Replication dialog of one virtual machine (VM > Manage > Replication).
/// When replication is not enabled, the dialog shows the Enable Replication settings. When it is enabled, the dialog
/// shows the status and the operations of the role of the virtual machine: on the primary server, pause, resume,
/// planned failover and remove; on the Replica server, test failover, failover, complete, cancel and reverse.
/// </summary>
public sealed class ReplicationViewModel : HostOperationsViewModelBase
{
    private readonly IReplicationService _service;
    private readonly IUserPrompt _prompt;
    private readonly Func<string, ReplicaPeer?> _findPeer;
    private readonly Func<DateTime> _clock;
    private VmReplicationInfo? _info;
    private string _replicaServer = string.Empty;
    private int _port = ReplicationRules.KerberosPort;
    private bool _useCertificate;
    private string _thumbprint = string.Empty;
    private Choice<int> _interval;
    private int _recoveryPoints;
    private int _appConsistentHours;
    private bool _compression = true;
    private bool _scheduleStart;
    private string _startTimeText;
    private bool _reverseAfterFailover = true;
    private bool _startAfterFailover = true;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="service">The replication service of the host of the virtual machine.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="prompt">Asks the user to confirm the operations that cannot be undone.</param>
    /// <param name="findPeer">Finds a connected host by name, for the steps of a planned failover on the Replica server. Gives null when the application is not connected to it.</param>
    /// <param name="clock">Gives the time now. Null for <see cref="DateTime.Now"/>.</param>
    public ReplicationViewModel(
        IReplicationService service, string vmId, string vmName, IUserPrompt prompt, Func<string, ReplicaPeer?> findPeer, Func<DateTime>? clock = null)
    {
        _service = service;
        _prompt = prompt;
        _findPeer = findPeer;
        _clock = clock ?? (() => DateTime.Now);
        VmId = vmId;
        VmName = vmName;
        Intervals = ReplicationRules.Intervals.Select(s => new Choice<int>(s, IntervalText(s))).ToList();
        _interval = Intervals.First(c => c.Value == 300);
        _startTimeText = _clock().Date.AddDays(1).AddHours(1).ToString("g", CultureInfo.CurrentCulture);

        EnableCommand = Command(async _ => await EnableAsync(), _ => EnableProblem is null);
        PlannedFailoverCommand = Command(async _ => await PlannedFailoverAsync(), _ => PlannedFailoverProblem is null);
        RefreshCommand = Command(async _ => await LoadAsync(), _ => !IsBusy);

        Actions = new ReadOnlyCollection<ReplicationActionViewModel>(new[]
        {
            MakeAction(ReplicationAction.StartInitialReplication, "Start _Initial Replication", "Starts the initial copy now, over the network."),
            MakeAction(ReplicationAction.Pause, "_Pause", "Stops sending changes. The changes are kept and sent when you resume."),
            MakeAction(ReplicationAction.Resume, "Res_ume", "Continues to send changes to the Replica server."),
            MakeAction(ReplicationAction.TestFailover, "_Test Failover", "Makes a test virtual machine from the latest recovery point. Replication continues. The test virtual machine has no network connection."),
            MakeAction(ReplicationAction.StopTestFailover, "_Stop Test Failover", "Deletes the test virtual machine."),
            MakeAction(ReplicationAction.Failover, "_Failover...", "Starts the Replica virtual machine from the latest recovery point. Use it when the primary server is not available, or after a planned failover was prepared."),
            MakeAction(ReplicationAction.CompleteFailover, "_Complete Failover...", "Makes the failover permanent and deletes the other recovery points."),
            MakeAction(ReplicationAction.CancelFailover, "Cancel Fail_over...", "Discards the failover. The virtual machine becomes a Replica again."),
            MakeAction(ReplicationAction.Reverse, "Re_verse Replication...", "Sends the changes of this virtual machine to the original primary server."),
            MakeAction(ReplicationAction.Remove, "_Remove Replication...", "Stops replication. The virtual machine on the other server is not deleted."),
        });
    }

    /// <summary>The dialog title.</summary>
    public string Title => $"Replication - {VmName}";

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine name.</summary>
    public string VmName { get; }

    /// <summary>The replication data. Null before the first read.</summary>
    public VmReplicationInfo? Info
    {
        get => _info;
        private set
        {
            if (SetProperty(ref _info, value))
            {
                // An empty name tells the view that all the status properties changed.
                OnPropertyChanged(string.Empty);
                Changed();
            }
        }
    }

    /// <summary>All the operation buttons. <see cref="VisibleActions"/> has the buttons of the role of the virtual machine.</summary>
    public IReadOnlyList<ReplicationActionViewModel> Actions { get; }

    /// <summary>The operation buttons of the role of the virtual machine.</summary>
    public IReadOnlyList<ReplicationActionViewModel> VisibleActions =>
        Actions.Where(a => ActionsOf(Info?.Mode ?? VmReplicationMode.None).Contains(a.Action)).ToList();

    /// <summary>Enables replication with the settings of the dialog.</summary>
    public DelegateCommand EnableCommand { get; }

    /// <summary>Does the planned failover.</summary>
    public DelegateCommand PlannedFailoverCommand { get; }

    /// <summary>Reads the replication data again.</summary>
    public DelegateCommand RefreshCommand { get; }

    /// <summary>True when the data was read and replication is not enabled: the dialog shows the Enable Replication settings.</summary>
    public bool ShowEnable => Info is { Mode: VmReplicationMode.None };

    /// <summary>True when replication is enabled: the dialog shows the status and the operations.</summary>
    public bool ShowStatus => Info is { Status.IsEnabled: true };

    /// <summary>True when the virtual machine is the primary virtual machine: the dialog shows the planned failover.</summary>
    public bool ShowPlannedFailover => Info is { Mode: VmReplicationMode.Primary };

    /// <summary>The role, for example "Primary".</summary>
    public string ModeText => VmReplicationText.Mode(Info?.Mode ?? VmReplicationMode.None);

    /// <summary>The state, for example "Replicating".</summary>
    public string StateText => VmReplicationText.State(Info?.State ?? VmReplicationState.Disabled);

    /// <summary>The health, for example "Normal".</summary>
    public string HealthText => VmReplicationText.Health(Info?.Status.Health ?? VmReplicationHealth.NotApplicable);

    /// <summary>The health of the replication, for the color of the status.</summary>
    public VmReplicationHealth Health => Info?.Status.Health ?? VmReplicationHealth.NotApplicable;

    /// <summary>The primary server name.</summary>
    public string PrimaryServerText => Dash(Info?.PrimaryServer);

    /// <summary>The Replica server name.</summary>
    public string ReplicaServerText => Dash(Info?.ReplicaServer);

    /// <summary>The time of the last replication cycle.</summary>
    public string LastReplicationText => Info?.LastReplicationTime is { } t ? t.ToString("g", CultureInfo.CurrentCulture) : "-";

    /// <summary>A short text of the replication settings, for example "Kerberos (HTTP) on port 80, every 5 minutes, 4 recovery points, compressed".</summary>
    public string SettingsText => Info?.Settings is { } s ? SettingsSummary(s) : "-";

    /// <summary>The name of the test virtual machine, or "-".</summary>
    public string TestVmText => Dash(Info?.TestVmName);

    /// <summary>The note for a test virtual machine: it has no operations of its own.</summary>
    public string? RoleNote => Info?.Mode switch
    {
        VmReplicationMode.TestReplica => "This is the test virtual machine of a test failover. To delete it, open Replication on the Replica virtual machine and click Stop Test Failover.",
        VmReplicationMode.ExtendedReplica => "This is an extended Replica. Manage it on the Replica server that sends the changes to it.",
        _ => null,
    };

    /// <summary>The Replica server name for Enable Replication.</summary>
    public string ReplicaServer
    {
        get => _replicaServer;
        set => SetAndCheck(ref _replicaServer, value ?? string.Empty);
    }

    /// <summary>The port of the Replica server.</summary>
    public int Port
    {
        get => _port;
        set => SetAndCheck(ref _port, value);
    }

    /// <summary>True for certificate authentication (HTTPS), false for Kerberos (HTTP). A change sets the default port of the type.</summary>
    public bool UseCertificate
    {
        get => _useCertificate;
        set
        {
            if (SetAndCheck(ref _useCertificate, value))
            {
                Port = ReplicationRules.DefaultPort(value ? ReplicationAuthentication.Certificate : ReplicationAuthentication.Kerberos);
                OnPropertyChanged(nameof(UseKerberos));
            }
        }
    }

    /// <summary>True for Kerberos authentication. The opposite of <see cref="UseCertificate"/>, for the radio buttons.</summary>
    public bool UseKerberos
    {
        get => !_useCertificate;
        set => UseCertificate = !value;
    }

    /// <summary>The certificate thumbprint for certificate authentication.</summary>
    public string CertificateThumbprint
    {
        get => _thumbprint;
        set => SetAndCheck(ref _thumbprint, value ?? string.Empty);
    }

    /// <summary>The replication frequencies.</summary>
    public IReadOnlyList<Choice<int>> Intervals { get; }

    /// <summary>The replication frequency.</summary>
    public Choice<int> Interval
    {
        get => _interval;
        set => SetAndCheck(ref _interval, value ?? Intervals[1]);
    }

    /// <summary>The number of additional hourly recovery points (0 keeps only the latest point).</summary>
    public int RecoveryPoints
    {
        get => _recoveryPoints;
        set => SetAndCheck(ref _recoveryPoints, value);
    }

    /// <summary>The hours between two application-consistent recovery points (0 for none).</summary>
    public int AppConsistentHours
    {
        get => _appConsistentHours;
        set => SetAndCheck(ref _appConsistentHours, value);
    }

    /// <summary>True to compress the data on the network.</summary>
    public bool Compression
    {
        get => _compression;
        set => SetAndCheck(ref _compression, value);
    }

    /// <summary>True to start the initial copy at <see cref="StartTimeText"/>, false to start it immediately.</summary>
    public bool ScheduleStart
    {
        get => _scheduleStart;
        set => SetAndCheck(ref _scheduleStart, value);
    }

    /// <summary>The start time of a scheduled initial copy, in the date and time format of the user.</summary>
    public string StartTimeText
    {
        get => _startTimeText;
        set => SetAndCheck(ref _startTimeText, value ?? string.Empty);
    }

    /// <summary>The settings of the Enable Replication fields.</summary>
    public VmReplicationSettings Settings => new()
    {
        ReplicaServer = ReplicaServer.Trim(),
        Port = Port,
        Authentication = UseCertificate ? ReplicationAuthentication.Certificate : ReplicationAuthentication.Kerberos,
        CertificateThumbprint = UseCertificate ? CertificateThumbprint : string.Empty,
        IntervalSeconds = Interval.Value,
        RecoveryPoints = RecoveryPoints,
        AppConsistentIntervalHours = AppConsistentHours,
        Compression = Compression,
    };

    /// <summary>Why Enable Replication is not possible now. Null when it is possible.</summary>
    public string? EnableProblem
    {
        get
        {
            if (IsBusy)
            {
                return "An operation runs.";
            }

            if (Info is not { } info)
            {
                return "The replication data is not available.";
            }

            if (ScheduleStart && ParseStartTime() is null)
            {
                return $"Type the start time in the format {_clock().ToString("g", CultureInfo.CurrentCulture)}.";
            }

            return ReplicationRules.ActionProblem(ReplicationAction.Enable, info)
                ?? ReplicationRules.SettingsProblem(Settings)
                ?? ReplicationRules.InitialProblem(Initial, _clock());
        }
    }

    /// <summary>True to reverse the replication after a planned failover.</summary>
    public bool ReverseAfterFailover
    {
        get => _reverseAfterFailover;
        set => SetAndCheck(ref _reverseAfterFailover, value);
    }

    /// <summary>True to start the virtual machine on the Replica server after a planned failover.</summary>
    public bool StartAfterFailover
    {
        get => _startAfterFailover;
        set => SetAndCheck(ref _startAfterFailover, value);
    }

    /// <summary>The steps of the planned failover with the choices of the dialog.</summary>
    public IReadOnlyList<string> PlannedFailoverSteps => Info is { Mode: VmReplicationMode.Primary } info
        ? PlannedFailoverFor(info).Steps(PlannedOptions, info.ReplicaServer).Select((s, i) => $"{i + 1}. {s}").ToList()
        : Array.Empty<string>();

    /// <summary>Why a planned failover is not possible now. Null when it is possible.</summary>
    public string? PlannedFailoverProblem =>
        IsBusy ? "An operation runs."
        : Info is not { } info ? "The replication data is not available."
        : ReplicationRules.ActionProblem(ReplicationAction.PreparePlannedFailover, info);

    /// <summary>
    /// Reads the replication data of the virtual machine.
    /// </summary>
    /// <returns>A task that completes when the data is read.</returns>
    public Task LoadAsync() => RunAsync("Reading the replication data", async (_, token) =>
    {
        Info = await _service.GetReplicationAsync(VmId, token);
        return string.Empty;
    });

    /// <summary>
    /// Enables replication with the settings of the dialog.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task EnableAsync()
    {
        if (EnableProblem is { } problem)
        {
            ErrorText = problem;
            return Task.CompletedTask;
        }

        VmReplicationSettings settings = Settings;
        InitialReplication initial = Initial;
        return RunAsync(ReplicationActionText.Step(ReplicationAction.Enable), async (progress, token) =>
        {
            Info = await _service.EnableAsync(VmId, settings, initial, progress, token);
            return ReplicationActionText.Done(ReplicationAction.Enable, Info);
        });
    }

    /// <summary>
    /// Does an operation of the operation buttons. The operations that cannot be undone ask the user first.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task RunActionAsync(ReplicationAction action)
    {
        string? problem = ActionProblemOf(action);
        if (problem is not null || Info is not { } info)
        {
            ErrorText = problem ?? "The replication data is not available.";
            return Task.CompletedTask;
        }

        string? question = action == ReplicationAction.Reverse
            ? $"Reverse the replication of {info.VmName}? The changes go to {info.PrimaryServer}. That server must be a Replica server that accepts replication from this server."
            : ReplicationActionText.Confirmation(action, info);
        if (question is not null && !_prompt.Confirm("Replication", question))
        {
            return Task.CompletedTask;
        }

        return RunAsync(ReplicationActionText.Step(action), async (progress, token) =>
        {
            Info = action == ReplicationAction.Reverse
                ? await _service.ReverseAsync(VmId, ReplicationRules.ReverseSettings(info), token)
                : await _service.RunAsync(VmId, action, progress, token);
            return ReplicationActionText.Done(action, Info);
        });
    }

    /// <summary>
    /// Does a planned failover: prepares the primary virtual machine and, when the application is connected to the
    /// Replica server, fails over there, reverses the replication and starts the virtual machine, as the choices tell.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task PlannedFailoverAsync()
    {
        string? problem = PlannedFailoverProblem;
        if (problem is not null || Info is not { } info)
        {
            ErrorText = problem ?? "The replication data is not available.";
            return Task.CompletedTask;
        }

        PlannedFailover failover = PlannedFailoverFor(info);
        string steps = string.Join(Environment.NewLine, PlannedFailoverSteps);
        if (!_prompt.Confirm("Planned Failover", $"Do a planned failover of {info.VmName} to {info.ReplicaServer}?{Environment.NewLine}{Environment.NewLine}{steps}"))
        {
            return Task.CompletedTask;
        }

        PlannedFailoverOptions options = PlannedOptions;
        return RunAsync(ReplicationActionText.Step(ReplicationAction.PreparePlannedFailover), async (progress, token) =>
        {
            PlannedFailoverResult result = await failover.RunAsync(VmId, options, progress, token);
            Info = await _service.GetReplicationAsync(VmId, token);
            return result.Text;
        });
    }

    /// <inheritdoc />
    protected override void OnChanged()
    {
        foreach (ReplicationActionViewModel item in Actions)
        {
            item.Problem = ActionProblemOf(item.Action);
        }

        OnPropertyChanged(nameof(EnableProblem));
        OnPropertyChanged(nameof(PlannedFailoverProblem));
        OnPropertyChanged(nameof(PlannedFailoverSteps));
    }

    /// <summary>
    /// Gives the operations that the dialog shows for a role.
    /// </summary>
    /// <param name="mode">The role.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<ReplicationAction> ActionsOf(VmReplicationMode mode) => mode switch
    {
        VmReplicationMode.Primary => new[]
        {
            ReplicationAction.StartInitialReplication, ReplicationAction.Pause, ReplicationAction.Resume, ReplicationAction.Remove,
        },
        VmReplicationMode.Replica => new[]
        {
            ReplicationAction.TestFailover, ReplicationAction.StopTestFailover, ReplicationAction.Failover,
            ReplicationAction.CompleteFailover, ReplicationAction.CancelFailover, ReplicationAction.Reverse, ReplicationAction.Remove,
        },
        VmReplicationMode.ExtendedReplica => new[] { ReplicationAction.Remove },
        _ => Array.Empty<ReplicationAction>(),
    };

    /// <summary>
    /// Gives a short text of replication settings.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The text.</returns>
    public static string SettingsSummary(VmReplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string authentication = settings.Authentication == ReplicationAuthentication.Certificate ? "Certificate (HTTPS)" : "Kerberos (HTTP)";
        string points = settings.RecoveryPoints == 0 ? "latest recovery point only" : $"{settings.RecoveryPoints} hourly recovery points";
        string vss = settings.AppConsistentIntervalHours > 0 ? $", application-consistent every {settings.AppConsistentIntervalHours} h" : string.Empty;
        string compression = settings.Compression ? ", compressed" : string.Empty;
        return $"{authentication} on port {settings.Port}, every {IntervalText(settings.IntervalSeconds).ToLowerInvariant()}, {points}{vss}{compression}";
    }

    /// <summary>
    /// Gives the text of a replication frequency.
    /// </summary>
    /// <param name="seconds">The frequency in seconds.</param>
    /// <returns>The text, for example "5 minutes".</returns>
    public static string IntervalText(int seconds) =>
        seconds < 60 ? $"{seconds} seconds" : $"{seconds / 60} minutes";

    /// <summary>The initial replication of the dialog fields.</summary>
    /// <remarks>The dialog sends the initial copy over the network. An exported copy needs an import on the Replica server, which the dialog does not have yet.</remarks>
    private InitialReplication Initial => new(InitialReplicationMethod.Network, string.Empty, ScheduleStart ? ParseStartTime() ?? _clock() : null);

    /// <summary>The planned failover choices of the dialog.</summary>
    private PlannedFailoverOptions PlannedOptions => new(ReverseAfterFailover, StartAfterFailover);

    /// <summary>
    /// Makes the planned failover of a primary virtual machine, with the services of the Replica server when the application is connected to it.
    /// </summary>
    /// <param name="info">The replication data of the primary virtual machine.</param>
    /// <returns>The planned failover.</returns>
    private PlannedFailover PlannedFailoverFor(VmReplicationInfo info)
    {
        ReplicaPeer? peer = info.ReplicaServer.Length > 0 ? _findPeer(info.ReplicaServer) : null;
        return new PlannedFailover(_service, peer?.Replication, peer?.Power);
    }

    /// <summary>
    /// Gives why an operation is not possible now.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The problem text, or null.</returns>
    private string? ActionProblemOf(ReplicationAction action) =>
        IsBusy ? "An operation runs."
        : Info is not { } info ? "The replication data is not available."
        : ReplicationRules.ActionProblem(action, info);

    /// <summary>
    /// Reads <see cref="StartTimeText"/> in the format of the user.
    /// </summary>
    /// <returns>The time, or null when the text is not a time.</returns>
    private DateTime? ParseStartTime() =>
        DateTime.TryParse(StartTimeText, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out DateTime time) ? time : null;

    /// <summary>
    /// Makes an operation button.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <param name="label">The button text.</param>
    /// <param name="description">The tooltip text.</param>
    /// <returns>The button.</returns>
    private ReplicationActionViewModel MakeAction(ReplicationAction action, string label, string description) =>
        new(action, label, description, Command(async _ => await RunActionAsync(action), _ => ActionProblemOf(action) is null));

    /// <summary>
    /// Sets a field of the Enable Replication or planned failover choices, and updates the checks.
    /// </summary>
    /// <typeparam name="T">The field type.</typeparam>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The property name. The compiler supplies it.</param>
    /// <returns>True when the value changed.</returns>
    private bool SetAndCheck<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(ref field, value, propertyName))
        {
            return false;
        }

        Changed();
        return true;
    }

    /// <summary>
    /// Gives a text, or "-" when it is empty.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text or "-".</returns>
    private static string Dash(string? text) => string.IsNullOrWhiteSpace(text) ? "-" : text;
}
