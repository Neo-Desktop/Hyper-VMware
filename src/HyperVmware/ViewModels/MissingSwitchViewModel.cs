using HyperVmware.Manage;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels;

/// <summary>
/// One row of the Networks part of the Import dialog: a switch that the host does not have, and the switch to use in its place.
/// </summary>
public sealed class MissingSwitchViewModel : ObservableObject
{
    private Choice<string> _selected;

    /// <summary>
    /// Makes the row. The first selection is "Not connected".
    /// </summary>
    /// <param name="missing">The switch that the host does not have.</param>
    /// <param name="available">The names of the switches of the host.</param>
    public MissingSwitchViewModel(MissingSwitch missing, IEnumerable<string> available)
    {
        Id = missing.Id;
        Text = missing.Name.Length > 0 ? missing.Name : $"Switch {missing.Id}";
        Choices = available.Select(name => new Choice<string>(name, name))
            .Prepend(new Choice<string>(string.Empty, "Not connected"))
            .ToList();
        _selected = Choices[0];
    }

    /// <summary>The GUID of the missing switch.</summary>
    public string Id { get; }

    /// <summary>The name of the missing switch, or its GUID when the export does not have the name.</summary>
    public string Text { get; }

    /// <summary>The switches of the host, after "Not connected".</summary>
    public IReadOnlyList<Choice<string>> Choices { get; }

    /// <summary>The switch to use. The value is empty for "Not connected".</summary>
    public Choice<string> Selected
    {
        get => _selected;
        set => SetProperty(ref _selected, value ?? Choices[0]);
    }
}
