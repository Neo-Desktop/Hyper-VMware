using System.Windows.Media;
using HyperVmware.Consoles;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Performance;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of one virtual machine. The same instance stays in the list
/// when the data refreshes, so the selection and the open tabs stay the same.
/// </summary>
public sealed class VmItemViewModel : ObservableObject, ILibrarySearchable
{
    private VirtualMachine _model;
    private IReadOnlyList<string> _tags = Array.Empty<string>();
    private string _folderPath = string.Empty;
    private bool _isTemplate;
    private ImageSource? _screenshot;
    private VmConsoleBase? _console;
    private UnitySessionViewModel? _unity;
    private bool _showSummary;
    private string _guestAgentText = "Not connected";
    private bool _isMultiSelected;
    private ImageSource? _liveThumbnail;

    /// <summary>
    /// Makes a view model for one virtual machine.
    /// </summary>
    /// <param name="model">The first data for the virtual machine.</param>
    /// <param name="host">The host of the virtual machine. Null when the virtual machine has no host view model.</param>
    public VmItemViewModel(VirtualMachine model, HostViewModel? host = null)
    {
        _model = model;
        Host = host;
        ShowSummaryCommand = new RelayCommand(_ => ShowSummary = true);
        ShowConsoleCommand = new RelayCommand(_ => ShowSummary = false, _ => _console is not null);
        Performance.SetMemoryScale(model.MemoryMB);
    }

    /// <summary>
    /// The live performance graphs and the guest data (IP addresses and operating system) for the summary page.
    /// The data is cleared when the virtual machine is not running.
    /// </summary>
    public VmPerformance Performance { get; } = new();

    /// <summary>
    /// The live console. It exists only while the virtual machine runs and its tab is open. Null in other cases.
    /// </summary>
    public VmConsoleBase? Console
    {
        get => _console;
        set
        {
            if (SetProperty(ref _console, value))
            {
                OnPropertyChanged(nameof(IsConsoleVisible));
                OnPropertyChanged(nameof(IsSummaryVisible));
            }
        }
    }

    /// <summary>
    /// The Unity mode session. It exists only while the windows of the guest show on the host desktop. Null in other cases.
    /// The tab then has no live console, because the guest has one session for the console and Unity mode.
    /// </summary>
    public UnitySessionViewModel? Unity
    {
        get => _unity;
        set
        {
            if (SetProperty(ref _unity, value))
            {
                OnPropertyChanged(nameof(IsInUnity));
                OnPropertyChanged(nameof(IsSummaryVisible));
            }
        }
    }

    /// <summary>True while the virtual machine is in Unity mode. The tab then shows the Unity page.</summary>
    public bool IsInUnity => _unity is not null;

    /// <summary>
    /// True when the user selects the summary page while the console is available.
    /// As in VMware Workstation, the tab shows the console when the virtual machine runs.
    /// </summary>
    public bool ShowSummary
    {
        get => _showSummary;
        set
        {
            if (SetProperty(ref _showSummary, value))
            {
                OnPropertyChanged(nameof(IsConsoleVisible));
                OnPropertyChanged(nameof(IsSummaryVisible));
            }
        }
    }

    /// <summary>True when the tab shows the live console.</summary>
    public bool IsConsoleVisible => _console is not null && !_showSummary;

    /// <summary>True when the tab shows the summary page.</summary>
    public bool IsSummaryVisible => !IsConsoleVisible && !IsInUnity;

    /// <summary>Shows the summary page in place of the console.</summary>
    public RelayCommand ShowSummaryCommand { get; }

    /// <summary>Shows the console in place of the summary page.</summary>
    public RelayCommand ShowConsoleCommand { get; }

    /// <summary>The host of the virtual machine. Null when the virtual machine has no host view model.</summary>
    public HostViewModel? Host { get; }

    /// <summary>The display name of the host, for the Home list. A dash when there is no host.</summary>
    public string HostName => Host?.DisplayName ?? "-";

    /// <summary>The state of the Hyper-VMware guest agent, for the details list.</summary>
    public string GuestAgentText
    {
        get => _guestAgentText;
        set => SetProperty(ref _guestAgentText, value);
    }

    /// <summary>The Hyper-V identifier of the virtual machine.</summary>
    public string Id => _model.Id;

    /// <summary>The display name.</summary>
    public string Name => _model.Name;

    /// <summary>The tab header text. It is the same as <see cref="Name"/>.</summary>
    public string Header => _model.Name;

    /// <summary>The Segoe icon glyph for the tab header.</summary>
    public string TabGlyph => "\uE7F4";

    /// <summary>True, because a virtual machine tab can close.</summary>
    public bool IsClosable => true;

    /// <summary>The power state.</summary>
    public VmState State => _model.State;

    /// <summary>True when the virtual machine is running.</summary>
    public bool IsRunning => _model.State == VmState.Running;

    /// <summary>The power state as text, for example "Powered on".</summary>
    public string StateText => _model.State switch
    {
        VmState.Running => "Powered on",
        VmState.Off => "Powered off",
        VmState.Saved => "Suspended (saved)",
        VmState.Paused => "Paused",
        VmState.Starting => "Starting",
        VmState.ShuttingDown => "Shutting down",
        VmState.Stopping => "Stopping",
        VmState.Saving => "Saving",
        VmState.Pausing => "Pausing",
        VmState.Resuming => "Resuming",
        _ => "Unknown",
    };

    /// <summary>
    /// The text of the main power action for the current state, as in VMware Workstation.
    /// For example "Shut down this virtual machine" when it is running.
    /// </summary>
    public string PowerActionText => _model.State switch
    {
        VmState.Running => "Shut down this virtual machine",
        VmState.Saved or VmState.Paused => "Resume this virtual machine",
        _ => "Power on this virtual machine",
    };

    /// <summary>The power operation of the power link: shut down when running, power on or resume in all other states.</summary>
    public VmPowerAction PowerAction => VmPowerRules.PrimaryAction(_model.State);

    /// <summary>The Segoe icon glyph for <see cref="PowerActionText"/>: stop when running, play in all other states.</summary>
    public string PowerActionGlyph => _model.State == VmState.Running ? "\uE71A" : "\uE768";

    /// <summary>The number of virtual processors as text.</summary>
    public string ProcessorText => _model.ProcessorCount > 0 ? _model.ProcessorCount.ToString() : "-";

    /// <summary>The memory as text, for example "4 GB" or "4 GB (dynamic)".</summary>
    public string MemoryText
    {
        get
        {
            if (_model.MemoryMB <= 0)
            {
                return "-";
            }

            string size = _model.MemoryMB >= 1024 && _model.MemoryMB % 1024 == 0
                ? $"{_model.MemoryMB / 1024} GB"
                : _model.MemoryMB >= 1024
                    ? $"{_model.MemoryMB / 1024.0:0.#} GB"
                    : $"{_model.MemoryMB} MB";
            return _model.DynamicMemory ? $"{size} (dynamic)" : size;
        }
    }

    /// <summary>The generation and its firmware as text: "Generation 1 (BIOS)" or "Generation 2 (UEFI)".</summary>
    public string GenerationText => _model.Generation switch
    {
        1 => "Generation 1 (BIOS)",
        2 => "Generation 2 (UEFI)",
        > 0 => $"Generation {_model.Generation}",
        _ => "-",
    };

    /// <summary>The configuration version.</summary>
    public string ConfigurationVersion => string.IsNullOrEmpty(_model.ConfigurationVersion) ? "-" : _model.ConfigurationVersion;

    /// <summary>The uptime as text, for example "2d 03:15:42". A dash when the virtual machine is not running.</summary>
    public string UptimeText
    {
        get
        {
            TimeSpan t = _model.Uptime;
            if (t <= TimeSpan.Zero)
            {
                return "-";
            }

            return t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t:hh\\:mm\\:ss}" : t.ToString(@"hh\:mm\:ss");
        }
    }

    /// <summary>The encryption state as text, for example "Encrypted". VMware shows the same text in the VM details.</summary>
    public string ProtectionText => VmProtectionRules.Text(_model.Protection);

    /// <summary>The Hyper-V Replica role, state and health as text, for example "Primary, Replicating (Normal)".</summary>
    public string ReplicationText => VmReplicationText.Summary(_model.Replication);

    /// <summary>True when Hyper-V Replica is on for the virtual machine, as primary or as replica.</summary>
    public bool IsReplicated => _model.Replication.Mode != VmReplicationMode.None;

    /// <summary>True when the virtual machine is encrypted or shielded. The library shows a lock on its icon.</summary>
    public bool IsProtected => _model.Protection != VmProtection.None;

    /// <summary>True when the virtual machine is shielded. The host blocks its console.</summary>
    public bool IsShielded => _model.Protection == VmProtection.Shielded;

    /// <summary>The health text.</summary>
    public string Health => string.IsNullOrEmpty(_model.Health) ? "-" : _model.Health;

    /// <summary>The notes text. A placeholder when there are no notes.</summary>
    public string NotesText => string.IsNullOrWhiteSpace(_model.Notes)
        ? "Type here to enter a description of this virtual machine."
        : _model.Notes;

    /// <summary>True when the virtual machine has notes.</summary>
    public bool HasNotes => !string.IsNullOrWhiteSpace(_model.Notes);

    /// <summary>The notes text. An empty string when there are no notes.</summary>
    public string Notes => _model.Notes;

    /// <summary>The power state group for the library search.</summary>
    public LibraryStateKind StateKind => _model.State switch
    {
        VmState.Running => LibraryStateKind.On,
        VmState.Off => LibraryStateKind.Off,
        VmState.Saved => LibraryStateKind.Suspended,
        VmState.Paused => LibraryStateKind.Paused,
        VmState.Unknown or VmState.Other => LibraryStateKind.None,
        _ => LibraryStateKind.Busy,
    };

    /// <summary>The library tags, in sort order. The library sets them.</summary>
    public IReadOnlyList<string> Tags => _tags;

    /// <summary>The library tags as text, for example "prod, web". An empty string when there are no tags.</summary>
    public string TagsText => LibraryTags.Format(_tags);

    /// <summary>The library tags for the summary page. A dash when there are no tags.</summary>
    public string TagsDetailText => _tags.Count == 0 ? "-" : TagsText;

    /// <summary>True when the virtual machine has library tags.</summary>
    public bool HasTags => _tags.Count > 0;

    /// <summary>The library folder path, for example "Lab / Web". An empty string for the top level.</summary>
    public string FolderPath => _folderPath;

    /// <summary>The library folder path for the summary page. "Top level" when the virtual machine is not in a folder.</summary>
    public string FolderText => _folderPath.Length == 0 ? "Top level" : _folderPath;

    /// <summary>
    /// The picture of the desktop that was saved when the virtual machine was suspended or paused.
    /// Null when there is no picture.
    /// </summary>
    public ImageSource? Screenshot
    {
        get => _screenshot;
        set
        {
            if (SetProperty(ref _screenshot, value))
            {
                OnPropertyChanged(nameof(HasScreenshot));
            }
        }
    }

    /// <summary>
    /// True when the virtual machine is part of the multiple selection of the Home list and the library tree.
    /// The library tree shows a selection mark for it.
    /// </summary>
    public bool IsMultiSelected
    {
        get => _isMultiSelected;
        set => SetProperty(ref _isMultiSelected, value);
    }

    /// <summary>
    /// The small live picture of the desktop for the thumbnail bar. Null when the virtual machine is not in the bar,
    /// or when the host did not give a picture yet.
    /// </summary>
    public ImageSource? LiveThumbnail
    {
        get => _liveThumbnail;
        set => SetProperty(ref _liveThumbnail, value);
    }

    /// <summary>True when <see cref="Screenshot"/> has a picture.</summary>
    public bool HasScreenshot => _screenshot is not null;

    /// <summary>True when the state is suspended (saved) or paused. In these states the console shows the screenshot.</summary>
    public bool IsSuspended => _model.State is VmState.Saved or VmState.Paused;

    /// <summary>True when template mode is on. A template is the parent of linked clones, see <c>VmTemplateRules</c>.</summary>
    public bool IsTemplate => _isTemplate;

    /// <summary>The template mode as text, for the details of the summary page.</summary>
    public string TemplateText => _isTemplate ? "On: the disks are protected for linked clones" : "Off";

    /// <summary>
    /// Puts the library data of the virtual machine in this view model. The method sends change events only when the data changes.
    /// </summary>
    /// <param name="tags">The tags, in sort order.</param>
    /// <param name="folderPath">The folder path. An empty string for the top level.</param>
    /// <param name="isTemplate">True when template mode is on.</param>
    public void SetLibraryInfo(IReadOnlyList<string> tags, string folderPath, bool isTemplate = false)
    {
        if (SetProperty(ref _isTemplate, isTemplate, nameof(IsTemplate)))
        {
            OnPropertyChanged(nameof(TemplateText));
        }

        if (!_tags.SequenceEqual(tags, StringComparer.Ordinal))
        {
            _tags = tags.ToArray();
            OnPropertyChanged(nameof(Tags));
            OnPropertyChanged(nameof(TagsText));
            OnPropertyChanged(nameof(TagsDetailText));
            OnPropertyChanged(nameof(HasTags));
        }

        if (SetProperty(ref _folderPath, folderPath, nameof(FolderPath)))
        {
            OnPropertyChanged(nameof(FolderText));
        }
    }

    /// <summary>
    /// Puts new data in this view model and sends change events for all properties.
    /// </summary>
    /// <param name="model">The new data. It must have the same <see cref="VirtualMachine.Id"/>.</param>
    public void Update(VirtualMachine model)
    {
        if (model == _model)
        {
            return;
        }

        _model = model;
        Performance.SetMemoryScale(model.MemoryMB);
        if (model.State != VmState.Running)
        {
            Performance.Clear();
        }

        // An empty name tells WPF that all properties changed.
        OnPropertyChanged(string.Empty);
    }
}
