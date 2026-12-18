using HyperVmware.Models.Replication;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.Replication;

/// <summary>
/// One operation button of the Replication dialog, for example "Test Failover". The button is enabled when
/// <see cref="ReplicationRules.ActionProblem"/> gives no problem; its tooltip tells the problem when there is one.
/// </summary>
public sealed class ReplicationActionViewModel : ObservableObject
{
    private string? _problem;

    /// <summary>
    /// Makes the button.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <param name="label">The button text, with an access key, for example "_Test Failover...".</param>
    /// <param name="description">What the operation does, for the tooltip.</param>
    /// <param name="command">The command that does the operation.</param>
    public ReplicationActionViewModel(ReplicationAction action, string label, string description, DelegateCommand command)
    {
        Action = action;
        Label = label;
        Description = description;
        Command = command;
    }

    /// <summary>The operation.</summary>
    public ReplicationAction Action { get; }

    /// <summary>The button text.</summary>
    public string Label { get; }

    /// <summary>What the operation does.</summary>
    public string Description { get; }

    /// <summary>The command that does the operation.</summary>
    public DelegateCommand Command { get; }

    /// <summary>Why the operation is not possible now. Null when it is possible.</summary>
    public string? Problem
    {
        get => _problem;
        set
        {
            if (SetProperty(ref _problem, value))
            {
                OnPropertyChanged(nameof(ToolTip));
                OnPropertyChanged(nameof(IsAvailable));
            }
        }
    }

    /// <summary>True when the operation is possible now.</summary>
    public bool IsAvailable => _problem is null;

    /// <summary>The tooltip: the description, and the problem when there is one.</summary>
    public string ToolTip => _problem is null ? Description : $"{Description}{Environment.NewLine}{Environment.NewLine}Not available: {_problem}";
}
