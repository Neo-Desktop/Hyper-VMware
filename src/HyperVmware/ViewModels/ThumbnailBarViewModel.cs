using System.Collections.ObjectModel;
using System.Windows.Media;
using HyperVmware.Library;
using HyperVmware.Models;

namespace HyperVmware.ViewModels;

/// <summary>
/// The thumbnail bar at the bottom of the main window, as in VMware Workstation: a small live picture of each
/// powered-on virtual machine of all hosts. A click on a picture opens the tab of that virtual machine.
/// </summary>
public sealed class ThumbnailBarViewModel : ObservableObject
{
    /// <summary>The age of a picture before it gets a new one.</summary>
    public static readonly TimeSpan PictureInterval = TimeSpan.FromSeconds(4);

    /// <summary>The largest number of pictures for each refresh of the bar.</summary>
    public const int PicturesPerRefresh = 4;

    private readonly Action<VmItemViewModel> _open;
    private readonly ThumbnailSchedule _schedule;
    private readonly List<VmItemViewModel> _scratch = new();
    private readonly HashSet<VmItemViewModel> _scratchSet = new(ReferenceEqualityComparer.Instance);
    private bool _isEnabled = true;
    private bool _isRefreshing;
    private object? _tab;
    private VmItemViewModel? _selected;

    /// <summary>
    /// Makes the thumbnail bar.
    /// </summary>
    /// <param name="open">Opens the tab of a virtual machine.</param>
    /// <param name="schedule">The picture schedule. Null to use <see cref="PictureInterval"/> and <see cref="PicturesPerRefresh"/>.</param>
    public ThumbnailBarViewModel(Action<VmItemViewModel> open, ThumbnailSchedule? schedule = null)
    {
        _open = open;
        _schedule = schedule ?? new ThumbnailSchedule(PictureInterval, PicturesPerRefresh);
        ToggleCommand = new RelayCommand(_ => IsEnabled = !IsEnabled);
    }

    /// <summary>The powered-on virtual machines, in the order of the Home list.</summary>
    public ObservableCollection<VmItemViewModel> Items { get; } = new();

    /// <summary>True when the user wants the bar (View > Thumbnail Bar).</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
            {
                OnPropertyChanged(nameof(IsShown));
            }
        }
    }

    /// <summary>True when the bar shows: the user wants it and at least one virtual machine is on.</summary>
    public bool IsShown => _isEnabled && Items.Count > 0;

    /// <summary>Shows or hides the bar.</summary>
    public RelayCommand ToggleCommand { get; }

    /// <summary>
    /// The virtual machine of the open tab, when it is in the bar. The bar marks it.
    /// When the user selects a different picture, its tab opens.
    /// </summary>
    public VmItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (value is not null && !ReferenceEquals(value, _selected))
            {
                _open(value);
            }

            UpdateSelected();
        }
    }

    /// <summary>
    /// Tells the bar that the open tab changed, so that the bar marks its virtual machine.
    /// </summary>
    /// <param name="tab">The open tab: the Home tab or a virtual machine.</param>
    public void OnTabChanged(object? tab)
    {
        _tab = tab;
        UpdateSelected();
    }

    /// <summary>
    /// Makes the bar agree with the virtual machines of all hosts: it shows the powered-on virtual machines in the same order.
    /// A virtual machine that leaves the bar loses its picture, so that it gets a new picture when it comes back.
    /// </summary>
    /// <param name="all">All virtual machines of all hosts.</param>
    public void Sync(IEnumerable<VmItemViewModel> all)
    {
        _scratch.Clear();
        _scratchSet.Clear();
        foreach (VmItemViewModel vm in all)
        {
            if (VmPowerRules.IsPoweredOn(vm.State) && _scratchSet.Add(vm))
            {
                _scratch.Add(vm);
            }
        }

        foreach (VmItemViewModel old in Items)
        {
            if (!_scratchSet.Contains(old))
            {
                old.LiveThumbnail = null;
                _schedule.Reset(old.Id);
            }
        }

        bool wasShown = IsShown;
        if (CollectionSync.Apply(Items, _scratch))
        {
            UpdateSelected();
        }

        if (wasShown != IsShown)
        {
            OnPropertyChanged(nameof(IsShown));
        }
    }

    /// <summary>
    /// Gets new pictures for the virtual machines whose pictures are old (see <see cref="ThumbnailSchedule"/>).
    /// A running virtual machine gets a new picture after each interval. A paused or changing virtual machine gets one picture only,
    /// because its screen does not change. The method does nothing while the bar is hidden or a refresh is in progress.
    /// </summary>
    /// <param name="capture">Gets a picture of a virtual machine from its host, or null when the host gives none. It must not throw.</param>
    /// <param name="now">The time now.</param>
    /// <returns>A task that completes when the pictures are done.</returns>
    public async Task RefreshAsync(Func<VmItemViewModel, Task<ImageSource?>> capture, DateTime now)
    {
        if (!IsShown || _isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
            var byId = new Dictionary<string, VmItemViewModel>(StringComparer.OrdinalIgnoreCase);
            var ids = new List<string>(Items.Count);
            foreach (VmItemViewModel vm in Items)
            {
                if ((vm.IsRunning || vm.LiveThumbnail is null) && byId.TryAdd(vm.Id, vm))
                {
                    ids.Add(vm.Id);
                }
            }

            foreach (string id in _schedule.Due(ids, now))
            {
                VmItemViewModel vm = byId[id];
                _schedule.MarkTaken(id, now);
                ImageSource? picture = await capture(vm);

                // The virtual machine can leave the bar during the request.
                if (picture is not null && Items.Contains(vm))
                {
                    vm.LiveThumbnail = picture;
                }
            }
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    /// <summary>
    /// Sets <see cref="Selected"/> to the virtual machine of the open tab when it is in the bar, or else to null.
    /// </summary>
    private void UpdateSelected()
    {
        VmItemViewModel? selected = _tab is VmItemViewModel vm && Items.Contains(vm) ? vm : null;
        if (!ReferenceEquals(selected, _selected))
        {
            _selected = selected;
        }

        // Always send the event: a list box that changed its own selection must go back to the open tab.
        OnPropertyChanged(nameof(Selected));
    }
}
