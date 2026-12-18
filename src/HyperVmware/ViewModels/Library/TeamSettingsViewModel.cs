using System.Collections.ObjectModel;
using System.Globalization;
using HyperVmware.Library;

namespace HyperVmware.ViewModels.Library;

/// <summary>
/// The view model of the Team Settings dialog of a folder: if the folder is a team, the start order of its members,
/// and the delay between two starts. The members are the virtual machines in the folder and in its subfolders.
/// </summary>
public sealed class TeamSettingsViewModel : ObservableObject
{
    private bool _isTeam;
    private string _delayText;
    private VmItemViewModel? _selectedMember;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="folderName">The name of the folder.</param>
    /// <param name="members">The members in their current start order.</param>
    /// <param name="team">The current team settings, or null when the folder is not a team.</param>
    public TeamSettingsViewModel(string folderName, IEnumerable<VmItemViewModel> members, LibraryTeam? team)
    {
        FolderName = folderName;
        Members = new ObservableCollection<VmItemViewModel>(members);
        _isTeam = team is not null;
        _delayText = (team?.StartDelaySeconds ?? LibraryTeam.DefaultStartDelaySeconds).ToString(CultureInfo.CurrentCulture);
        MoveUpCommand = new RelayCommand(_ => Move(-1), _ => _isTeam && IndexOfSelected() > 0);
        MoveDownCommand = new RelayCommand(_ => Move(1), _ => _isTeam && IndexOfSelected() is >= 0 and var i && i < Members.Count - 1);
    }

    /// <summary>The dialog title.</summary>
    public string Title => $"Team Settings - {FolderName}";

    /// <summary>The name of the folder.</summary>
    public string FolderName { get; }

    /// <summary>The members in start order. The user changes the order with <see cref="MoveUpCommand"/> and <see cref="MoveDownCommand"/>.</summary>
    public ObservableCollection<VmItemViewModel> Members { get; }

    /// <summary>True when the folder has no virtual machines.</summary>
    public bool HasNoMembers => Members.Count == 0;

    /// <summary>True to make the folder a team. False makes it a usual folder.</summary>
    public bool IsTeam
    {
        get => _isTeam;
        set
        {
            if (SetProperty(ref _isTeam, value))
            {
                OnPropertyChanged(nameof(Problem));
            }
        }
    }

    /// <summary>The delay between two starts, in seconds, as the user typed it.</summary>
    public string DelayText
    {
        get => _delayText;
        set
        {
            if (SetProperty(ref _delayText, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(Problem));
            }
        }
    }

    /// <summary>The selected member in the list.</summary>
    public VmItemViewModel? SelectedMember
    {
        get => _selectedMember;
        set => SetProperty(ref _selectedMember, value);
    }

    /// <summary>Moves the selected member one place up in the start order.</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>Moves the selected member one place down in the start order.</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>The problem of the values, or null when they are correct. The dialog does not close while there is a problem.</summary>
    public string? Problem => !_isTeam || TryParseDelay(out _)
        ? null
        : $"Type a delay from 0 to {LibraryTeam.MaxStartDelaySeconds} seconds.";

    /// <summary>
    /// Gives the team settings from the values.
    /// </summary>
    /// <returns>The settings, or null when the folder must not be a team.</returns>
    /// <exception cref="InvalidOperationException">The values have a problem. See <see cref="Problem"/>.</exception>
    public LibraryTeam? ToTeam()
    {
        if (!_isTeam)
        {
            return null;
        }

        if (!TryParseDelay(out int seconds))
        {
            throw new InvalidOperationException(Problem);
        }

        return new LibraryTeam { StartDelaySeconds = seconds, StartOrder = Members.Select(m => m.Id).ToList() };
    }

    /// <summary>
    /// Reads the delay text.
    /// </summary>
    /// <param name="seconds">The delay in seconds.</param>
    /// <returns>True when the text is a whole number in the permitted range.</returns>
    private bool TryParseDelay(out int seconds) =>
        int.TryParse(_delayText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out seconds)
        && seconds is >= 0 and <= LibraryTeam.MaxStartDelaySeconds;

    /// <summary>
    /// Gives the place of the selected member in the list.
    /// </summary>
    /// <returns>The index, or -1 when no member is selected.</returns>
    private int IndexOfSelected() => _selectedMember is null ? -1 : Members.IndexOf(_selectedMember);

    /// <summary>
    /// Moves the selected member up or down. The member stays selected.
    /// </summary>
    /// <param name="step">-1 for up, 1 for down.</param>
    public void Move(int step)
    {
        int index = IndexOfSelected();
        int target = index + step;
        if (index < 0 || target < 0 || target >= Members.Count)
        {
            return;
        }

        VmItemViewModel member = Members[index];
        Members.Move(index, target);
        SelectedMember = member;
    }
}
