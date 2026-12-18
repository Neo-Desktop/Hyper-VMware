using HyperVmware.Models;
using HyperVmware.Services.HostSettings;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.HostSettings;

/// <summary>
/// The view model of the "Hyper-V Settings" dialog of one host. It shows the host settings as a list of pages, as the
/// Server part of Hyper-V Settings in Hyper-V Manager. <see cref="SettingsDialogViewModelBase{TSettings}"/> reads and applies
/// the settings through an <see cref="IHostSettingsService"/>.
/// </summary>
public sealed class HostSettingsDialogViewModel : SettingsDialogViewModelBase<HostHyperVSettings>
{
    private readonly IHostSettingsService _service;
    private readonly bool _canBrowse;
    private readonly HostSettingsPageKind _startPage;
    private bool _turnOnLiveMigration;
    private IReadOnlyList<HostSettingsPageViewModel> _pages = Array.Empty<HostSettingsPageViewModel>();
    private HostSettingsPageViewModel? _selectedPage;
    private string? _noteText;

    /// <summary>
    /// Makes the view model. Call <see cref="SettingsDialogViewModelBase{TSettings}.LoadAsync"/> to read the settings.
    /// </summary>
    /// <param name="service">The host settings service of the host.</param>
    /// <param name="canBrowse">True when the host is this computer, so that Browse can open the local folder dialog.</param>
    /// <param name="startPage">The page to show first.</param>
    /// <param name="turnOnLiveMigration">
    /// True to show live migration on when the settings load, for example when the Migrate dialog opens this dialog.
    /// The host changes only when the user clicks OK or Apply.
    /// </param>
    public HostSettingsDialogViewModel(
        IHostSettingsService service,
        bool canBrowse,
        HostSettingsPageKind startPage = HostSettingsPageKind.VirtualHardDisks,
        bool turnOnLiveMigration = false)
    {
        _service = service;
        _canBrowse = canBrowse;
        _startPage = startPage;
        _turnOnLiveMigration = turnOnLiveMigration;
    }

    /// <summary>The display name of the host.</summary>
    public string HostName => _service.HostDisplayName;

    /// <summary>The window title, for example "Hyper-V Settings for HV01".</summary>
    public string Title => $"Hyper-V Settings for {HostName}";

    /// <summary>The pages, in the order of the list. Empty until the settings load.</summary>
    public IReadOnlyList<HostSettingsPageViewModel> Pages
    {
        get => _pages;
        private set => SetProperty(ref _pages, value);
    }

    /// <summary>The page that the dialog shows.</summary>
    public HostSettingsPageViewModel? SelectedPage
    {
        get => _selectedPage;
        set => SetProperty(ref _selectedPage, value);
    }

    /// <summary>
    /// A note for the user, or null: what the dialog changed for the Migrate dialog, or what to do after a change
    /// (for example, restart the management service after a change of NUMA spanning).
    /// </summary>
    public string? NoteText
    {
        get => _noteText;
        private set
        {
            if (SetProperty(ref _noteText, value))
            {
                OnPropertyChanged(nameof(HasNote));
            }
        }
    }

    /// <summary>True when <see cref="NoteText"/> has a value.</summary>
    public bool HasNote => _noteText is not null;

    /// <summary>
    /// The settings that the host has after the last load. The Migrate dialog reads them to know if live migration is on now.
    /// </summary>
    public HostHyperVSettings? Current => Original;

    /// <summary>
    /// Gets the page of a kind.
    /// </summary>
    /// <typeparam name="TPage">The page type.</typeparam>
    /// <param name="kind">The page.</param>
    /// <returns>The page, or null before the settings load.</returns>
    public TPage? Page<TPage>(HostSettingsPageKind kind)
        where TPage : HostSettingsPageViewModel =>
        _pages.FirstOrDefault(p => p.Kind == kind) as TPage;

    /// <summary>
    /// Makes the settings from the values of all the pages.
    /// </summary>
    /// <returns>The edited settings.</returns>
    /// <exception cref="InvalidOperationException">The settings did not load.</exception>
    public HostHyperVSettings Build() =>
        Original is { } original
            ? _pages.Aggregate(original, (settings, page) => page.Contribute(settings))
            : throw new InvalidOperationException("The settings did not load.");

    /// <inheritdoc />
    protected override string? SelectedPageTitle => _selectedPage?.Title;

    /// <inheritdoc />
    protected override Task<HostHyperVSettings> ReadAsync(CancellationToken cancellationToken) => _service.GetAsync(cancellationToken);

    /// <inheritdoc />
    protected override void OnLoaded(HostHyperVSettings settings)
    {
        HostHyperVSettings shown = settings;
        if (_turnOnLiveMigration)
        {
            // Only the first load turns live migration on. A reload after Apply shows the host as it is.
            _turnOnLiveMigration = false;
            if (!settings.LiveMigration.Enabled)
            {
                shown = HostSettingsRules.WithLiveMigrationEnabled(settings);
                NoteText = $"Live migration is turned on below. Click OK to save the change on {HostName}. Do the same on the other host.";
            }
        }

        var pages = new List<HostSettingsPageViewModel>
        {
            HostFolderPageViewModel.ForVirtualHardDisks(shown, _canBrowse),
            HostFolderPageViewModel.ForVirtualMachines(shown, _canBrowse),
            HostTogglePageViewModel.ForNumaSpanning(shown),
            new LiveMigrationsPageViewModel(shown),
            new StorageMigrationsPageViewModel(shown),
            HostTogglePageViewModel.ForEnhancedSessionMode(shown),
        };
        foreach (HostSettingsPageViewModel page in pages)
        {
            page.Refresh();
        }

        Pages = pages;
        SelectedPage = pages.FirstOrDefault(p => p.Kind == _startPage) ?? pages[0];
    }

    /// <inheritdoc />
    protected override IReadOnlyList<string> ValidatePages() => SettingsPageBase.ValidateAll(_pages);

    /// <inheritdoc />
    protected override void SelectFirstError() => SelectedPage = _pages.FirstOrDefault(p => p.HasError) ?? _selectedPage;

    /// <inheritdoc />
    protected override HostHyperVSettings BuildEdited() => Build();

    /// <inheritdoc />
    protected override bool HasChanges(HostHyperVSettings original, HostHyperVSettings edited) =>
        HostSettingsRules.Compare(original, edited) != HostSettingsChange.None;

    /// <inheritdoc />
    protected override async Task WriteAsync(HostHyperVSettings original, HostHyperVSettings edited, CancellationToken cancellationToken)
    {
        HostSettingsChange change = await _service.ApplyAsync(original, edited, cancellationToken);
        NoteText = HostSettingsRules.AfterApplyText(change);
    }

    /// <inheritdoc />
    protected override void SelectPage(string title) =>
        SelectedPage = _pages.FirstOrDefault(p => p.Title == title) ?? _selectedPage;
}
