using System.Globalization;
using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.ViewModels.NewVm;

/// <summary>
/// The New Virtual Machine wizard, with the pages of the VMware Workstation "Typical" path:
/// installer disc, Easy Install information, name, disk, hardware and summary.
/// </summary>
/// <remarks>
/// The wizard keeps its data in <see cref="NewVmDraft"/>. Each page shows a part of the draft.
/// Finish makes a <see cref="NewVmPlan"/> and gives it to the <see cref="IVmProvisioner"/>.
/// </remarks>
public sealed class NewVmWizardViewModel : ObservableObject
{
    private readonly List<WizardPageViewModel> _pages;
    private readonly HashSet<string> _existingNames;
    private WizardPageViewModel _currentPage;
    private string? _errorText;
    private bool _isCreating;
    private bool _isDone;
    private CancellationTokenSource? _creation;
    private readonly string? _preferredLocation;

    /// <summary>
    /// Makes the wizard.
    /// </summary>
    /// <param name="provisioner">The provisioner of the connected host.</param>
    /// <param name="hostName">The host name to show.</param>
    /// <param name="existingNames">The names of the virtual machines on the host, to suggest a unique name.</param>
    /// <param name="preferredLocation">
    /// The default folder for virtual machines from Edit > Preferences, or null to use the default folder of the host.
    /// </param>
    public NewVmWizardViewModel(IVmProvisioner provisioner, string hostName, IEnumerable<string> existingNames, string? preferredLocation = null)
    {
        _preferredLocation = string.IsNullOrWhiteSpace(preferredLocation) ? null : preferredLocation.Trim();
        Provisioner = provisioner;
        HostName = hostName;
        _existingNames = new HashSet<string>(existingNames, StringComparer.CurrentCultureIgnoreCase);

        Draft = new NewVmDraft
        {
            Locale = GuestLocale.FromHost(CultureInfo.CurrentCulture, TimeZoneInfo.Local),
            FullName = Environment.UserName,
        };

        Progress = new ProgressPageViewModel(this);
        _pages = new List<WizardPageViewModel>
        {
            new InstallSourcePageViewModel(this),
            new EasyInstallPageViewModel(this),
            new NamePageViewModel(this),
            new DiskPageViewModel(this),
            new HardwarePageViewModel(this),
            new SummaryPageViewModel(this),
        };
        _currentPage = _pages[0];
        SuggestName();

        BackCommand = new RelayCommand(_ => GoBack(), _ => CanGoBack);
        NextCommand = new RelayCommand(_ => GoNext(), _ => CanGoNext);
        FinishCommand = new RelayCommand(async _ => await FinishAsync(), _ => CanFinish);
        CancelCommand = new RelayCommand(_ => Cancel());
    }

    /// <summary>Asks the view to close. The value is true when a virtual machine was created.</summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>The wizard data.</summary>
    public NewVmDraft Draft { get; }

    /// <summary>The provisioner of the host.</summary>
    public IVmProvisioner Provisioner { get; }

    /// <summary>The host name.</summary>
    public string HostName { get; }

    /// <summary>The virtual switches of the host.</summary>
    public IReadOnlyList<string> Switches { get; private set; } = Array.Empty<string>();

    /// <summary>True after the user typed a name. Then the wizard does not change the name.</summary>
    public bool NameEdited { get; set; }

    /// <summary>The progress page.</summary>
    public ProgressPageViewModel Progress { get; }

    /// <summary>The GUID of the new virtual machine, after a successful creation.</summary>
    public string? CreatedVmId { get; private set; }

    /// <summary>The page that shows.</summary>
    public WizardPageViewModel CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                ErrorText = null;
                value.OnShown();
                OnPropertyChanged(nameof(IsLastPage));
                OnPropertyChanged(nameof(CancelText));
            }
        }
    }

    /// <summary>The error of the current page. Null when there is no error.</summary>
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
    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>True when the current page is the summary page. Then Finish is the default button.</summary>
    public bool IsLastPage => _currentPage is SummaryPageViewModel;

    /// <summary>The text of the cancel button: "Cancel", or "Close" after the creation.</summary>
    public string CancelText => _isDone ? "Close" : "Cancel";

    /// <summary>Goes to the previous page.</summary>
    public RelayCommand BackCommand { get; }

    /// <summary>Checks the page and goes to the next page.</summary>
    public RelayCommand NextCommand { get; }

    /// <summary>Creates the virtual machine.</summary>
    public RelayCommand FinishCommand { get; }

    /// <summary>Closes the wizard, or stops the creation.</summary>
    public RelayCommand CancelCommand { get; }

    private bool CanGoBack => !_isCreating && !_isDone && (_currentPage == Progress || ShownIndex(_currentPage) > 0);

    private bool CanGoNext => !_isCreating && _currentPage != Progress && !IsLastPage;

    private bool CanFinish => !_isCreating && !_isDone && _currentPage != Progress;

    /// <summary>
    /// Reads the host defaults: the folder, the switches and the number of processors.
    /// The folder from Edit > Preferences, when there is one, replaces the default folder of the host.
    /// </summary>
    /// <returns>A task that completes when the defaults are read.</returns>
    public async Task LoadAsync()
    {
        try
        {
            ProvisioningDefaults defaults = await Provisioner.GetDefaultsAsync();
            Switches = defaults.Switches;
            Draft.Location = _preferredLocation ?? defaults.VmLocation;
            Draft.SwitchName = defaults.DefaultSwitch;
            Draft.Platform = defaults.Platform;
            Draft.TpmSupported = defaults.TpmSupported;
            Draft.Processors = Math.Min(Draft.Processors, Draft.MaxProcessors);
            CurrentPage.OnShown();
        }
        catch (ProvisioningException ex)
        {
            ErrorText = ex.Message;
        }
    }

    /// <summary>
    /// Sets a name from the operating system, as VMware Workstation does, until the user types a name.
    /// The wizard adds a number when the host has a virtual machine with the same name.
    /// </summary>
    public void SuggestName()
    {
        if (string.IsNullOrWhiteSpace(Draft.UserName) || !NameRules.IsValidLinuxUserName(Draft.UserName) && Draft.Profile.Family != GuestOsFamily.Windows)
        {
            Draft.UserName = Draft.Profile.Family == GuestOsFamily.Windows
                ? Environment.UserName
                : NameRules.MakeLinuxUserName(Draft.FullName);
        }

        if (NameEdited)
        {
            return;
        }

        string baseName = Draft.Profile.Family is GuestOsFamily.Windows or GuestOsFamily.Other || Draft.Detection is null
            ? Draft.Profile.DisplayName
            : CleanName(Draft.Detection.VersionText);
        string name = baseName;
        for (int i = 2; _existingNames.Contains(name); i++)
        {
            name = $"{baseName} ({i})";
        }

        Draft.Name = name;
    }

    /// <summary>
    /// Checks that the host has no virtual machine with the name.
    /// </summary>
    /// <returns>The error text, or null when the name is new.</returns>
    public string? ValidateUniqueName() =>
        _existingNames.Contains(Draft.Name.Trim()) ? "A virtual machine with this name is already on the host. Type a different name." : null;

    /// <summary>
    /// Goes to the previous shown page. On the progress page after an error, goes back to the summary.
    /// </summary>
    private void GoBack()
    {
        if (_currentPage == Progress)
        {
            CurrentPage = _pages[^1];
            return;
        }

        int index = _pages.IndexOf(_currentPage) - 1;
        while (index > 0 && !_pages[index].IsShown)
        {
            index--;
        }

        CurrentPage = _pages[Math.Max(0, index)];
    }

    /// <summary>
    /// Checks the current page, then goes to the next shown page.
    /// </summary>
    private void GoNext()
    {
        string? error = _currentPage.Validate();
        if (error is not null)
        {
            ErrorText = error;
            return;
        }

        int index = _pages.IndexOf(_currentPage) + 1;
        while (index < _pages.Count - 1 && !_pages[index].IsShown)
        {
            index++;
        }

        CurrentPage = _pages[Math.Min(index, _pages.Count - 1)];
    }

    /// <summary>
    /// Checks all the pages, makes the plan and creates the virtual machine. The progress page shows the steps.
    /// </summary>
    /// <returns>A task that completes when the creation ends.</returns>
    private async Task FinishAsync()
    {
        // Finish on an earlier page (as in VMware) checks the pages that follow, and shows the first page with an error.
        foreach (WizardPageViewModel page in _pages.Where(p => p.IsShown))
        {
            if (page.Validate() is { } error)
            {
                CurrentPage = page;
                ErrorText = error;
                return;
            }
        }

        NewVmPlan plan;
        try
        {
            plan = Draft.BuildPlan();
        }
        catch (ArgumentException ex)
        {
            ErrorText = ex.Message;
            return;
        }

        _isCreating = true;
        Progress.Failed = false;
        Progress.ResultText = null;
        Progress.Percent = 0;
        CurrentPage = Progress;
        _creation = new CancellationTokenSource();
        var progress = new Progress<ProvisioningProgress>(p =>
        {
            Progress.StepText = $"Step {p.Step} of {p.TotalSteps}: {p.Text}...";
            Progress.Percent = p.Percent;
        });

        try
        {
            ProvisioningResult result = await Provisioner.CreateAsync(plan, progress, _creation.Token);
            CreatedVmId = result.VmId;
            Progress.Percent = 100;
            _isDone = true;
            if (result.Warning is null)
            {
                Progress.StepText = plan.StartAfterCreate ? "The virtual machine is created and started." : "The virtual machine is created.";
                CloseRequested?.Invoke(this, true);
                return;
            }

            Progress.StepText = "The virtual machine is created.";
            Progress.ResultText = result.Warning;
        }
        catch (OperationCanceledException)
        {
            Progress.Failed = true;
            Progress.StepText = "Stopped.";
            Progress.ResultText = "The creation was cancelled. The parts that were made are removed.";
        }
        catch (ProvisioningException ex)
        {
            Progress.Failed = true;
            Progress.StepText = "The virtual machine was not created.";
            Progress.ResultText = ex.Message + " The parts that were made are removed. Click Back to change the settings.";
        }
        finally
        {
            _isCreating = false;
            _creation.Dispose();
            _creation = null;
            OnPropertyChanged(nameof(CancelText));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Stops a running creation, or closes the wizard.
    /// </summary>
    private void Cancel()
    {
        if (_isCreating)
        {
            _creation?.Cancel();
            return;
        }

        CloseRequested?.Invoke(this, _isDone);
    }

    /// <summary>
    /// Gives the position of a page among the shown pages.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The position, from 0.</returns>
    private int ShownIndex(WizardPageViewModel page) => _pages.Where(p => p.IsShown).ToList().IndexOf(page);

    /// <summary>
    /// Makes a virtual machine name from a volume label: removes the architecture words and the characters
    /// that Windows does not accept in a folder name.
    /// </summary>
    /// <param name="label">The volume label, for example "Ubuntu-Server 24.04.1 LTS amd64".</param>
    /// <returns>The name, for example "Ubuntu-Server 24.04.1 LTS".</returns>
    private static string CleanName(string label)
    {
        string[] noise = { "amd64", "x86_64", "x64", "arm64", "aarch64", "dvd", "dvd1", "boot" };
        var words = label.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !noise.Contains(w, StringComparer.OrdinalIgnoreCase));
        string name = new string(string.Join(' ', words).Where(c => !"\\/:*?\"<>|".Contains(c)).ToArray()).Trim(' ', '.');
        return name.Length is 0 or > 60 ? "New Virtual Machine" : name;
    }
}
