using System.Collections.ObjectModel;
using HyperVmware.Consoles;
using HyperVmware.Displays;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the Unity bar: the session, the program menu and the commands.
/// </summary>
public sealed class UnitySessionViewModel : ObservableObject
{
    private readonly Action<VmDisplaySettings> _save;
    private VmDisplaySettings _settings;
    private string _commandText = string.Empty;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="session">The Unity session.</param>
    /// <param name="settings">The display settings of the virtual machine, with the recent programs.</param>
    /// <param name="save">Keeps new display settings.</param>
    public UnitySessionViewModel(SeamlessSession session, VmDisplaySettings settings, Action<VmDisplaySettings> save)
    {
        Session = session;
        _settings = settings;
        _save = save;
        Programs = new ObservableCollection<SeamlessProgram>(SeamlessProgram.BuiltIn.Concat(settings.RecentPrograms));
        RunCommand = new RelayCommand(p => Run(p as SeamlessProgram), _ => Session.IsConnected);
        ExitCommand = new RelayCommand(_ => Session.Stop());
    }

    /// <summary>The Unity session.</summary>
    public SeamlessSession Session { get; }

    /// <summary>The title of the bar.</summary>
    public string Title => $"{Session.VmName} - Unity";

    /// <summary>The programs of the menu: the built-in programs, then the recent programs.</summary>
    public ObservableCollection<SeamlessProgram> Programs { get; }

    /// <summary>The command line that the user types in the bar.</summary>
    public string CommandText
    {
        get => _commandText;
        set => SetProperty(ref _commandText, value);
    }

    /// <summary>
    /// Starts a program. The parameter is a <see cref="SeamlessProgram"/>. Without a parameter,
    /// the command starts the command line in <see cref="CommandText"/>.
    /// </summary>
    public RelayCommand RunCommand { get; }

    /// <summary>Ends Unity mode.</summary>
    public RelayCommand ExitCommand { get; }

    /// <summary>
    /// Starts a program and adds it to the recent programs.
    /// </summary>
    /// <param name="program">The program, or null to read <see cref="CommandText"/>.</param>
    private void Run(SeamlessProgram? program)
    {
        if (program is null && !SeamlessProgram.TryParse(CommandText, out program))
        {
            return;
        }

        if (!Session.Launch(program!))
        {
            return;
        }

        CommandText = string.Empty;
        VmDisplaySettings updated = _settings.WithRecent(program!);
        if (!ReferenceEquals(updated, _settings))
        {
            _settings = updated;
            _save(updated);
            Programs.Clear();
            foreach (SeamlessProgram item in SeamlessProgram.BuiltIn.Concat(updated.RecentPrograms))
            {
                Programs.Add(item);
            }
        }
    }
}
