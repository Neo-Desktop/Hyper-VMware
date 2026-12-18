using System.Collections.ObjectModel;
using HyperVmware.Models;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.HostSettings;

/// <summary>
/// The pages of the "Hyper-V Settings" dialog, in the order of the list. The Migrate dialog uses
/// <see cref="LiveMigrations"/> to open the dialog on the Live Migrations page.
/// </summary>
public enum HostSettingsPageKind
{
    /// <summary>The default folder for virtual hard disks.</summary>
    VirtualHardDisks,

    /// <summary>The default folder for virtual machines.</summary>
    VirtualMachines,

    /// <summary>NUMA spanning.</summary>
    NumaSpanning,

    /// <summary>Live migrations: on or off, simultaneous count, networks, authentication and performance.</summary>
    LiveMigrations,

    /// <summary>The number of simultaneous storage migrations.</summary>
    StorageMigrations,

    /// <summary>The enhanced session mode policy.</summary>
    EnhancedSessionMode,
}

/// <summary>
/// The base class of the pages of the "Hyper-V Settings" dialog. Each page puts its values into the host settings.
/// </summary>
public abstract class HostSettingsPageViewModel : SettingsPageBase
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="kind">The page.</param>
    protected HostSettingsPageViewModel(HostSettingsPageKind kind)
    {
        Kind = kind;
    }

    /// <summary>The page.</summary>
    public HostSettingsPageKind Kind { get; }

    /// <summary>
    /// Puts the values of the page into the settings.
    /// </summary>
    /// <param name="settings">The settings with the values of the pages before this page.</param>
    /// <returns>The settings with the values of this page.</returns>
    public abstract HostHyperVSettings Contribute(HostHyperVSettings settings);
}

/// <summary>
/// A page with one default folder: the folder for virtual hard disks or the folder for virtual machines.
/// The two pages differ only in their texts and the setting that they change, so one class makes both.
/// </summary>
public sealed class HostFolderPageViewModel : HostSettingsPageViewModel
{
    private readonly Func<HostHyperVSettings, string, HostHyperVSettings> _contribute;
    private readonly string _what;
    private string _path;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="kind">The page.</param>
    /// <param name="title">The title, for example "Virtual Hard Disks".</param>
    /// <param name="what">The name of the folder for the messages, for example "folder for virtual hard disks".</param>
    /// <param name="note">The explanation text of the page.</param>
    /// <param name="path">The folder that the host has now.</param>
    /// <param name="canBrowse">True when the host is this computer, so that Browse can open the local folder dialog.</param>
    /// <param name="contribute">Puts a folder into the settings.</param>
    public HostFolderPageViewModel(
        HostSettingsPageKind kind,
        string title,
        string what,
        string note,
        string path,
        bool canBrowse,
        Func<HostHyperVSettings, string, HostHyperVSettings> contribute)
        : base(kind)
    {
        Title = title;
        _what = what;
        Note = note;
        _path = path;
        CanBrowse = canBrowse;
        _contribute = contribute;
    }

    /// <summary>
    /// Makes the page for the default folder of virtual hard disks.
    /// </summary>
    /// <param name="settings">The settings that the host has now.</param>
    /// <param name="canBrowse">True when the host is this computer.</param>
    /// <returns>The page.</returns>
    public static HostFolderPageViewModel ForVirtualHardDisks(HostHyperVSettings settings, bool canBrowse) => new(
        HostSettingsPageKind.VirtualHardDisks,
        "Virtual Hard Disks",
        "folder for virtual hard disks",
        "Specify the default folder for new virtual hard disks. The folder is on the host.",
        settings.VirtualHardDiskPath,
        canBrowse,
        (s, path) => s with { VirtualHardDiskPath = path.Trim() });

    /// <summary>
    /// Makes the page for the default folder of virtual machines.
    /// </summary>
    /// <param name="settings">The settings that the host has now.</param>
    /// <param name="canBrowse">True when the host is this computer.</param>
    /// <returns>The page.</returns>
    public static HostFolderPageViewModel ForVirtualMachines(HostHyperVSettings settings, bool canBrowse) => new(
        HostSettingsPageKind.VirtualMachines,
        "Virtual Machines",
        "folder for virtual machines",
        "Specify the default folder for the configuration files of new virtual machines. The folder is on the host.",
        settings.VirtualMachinePath,
        canBrowse,
        (s, path) => s with { VirtualMachinePath = path.Trim() });

    /// <inheritdoc />
    public override string Title { get; }

    /// <inheritdoc />
    public override string Glyph => Kind == HostSettingsPageKind.VirtualHardDisks ? "\uEDA2" : "\uE8B7";

    /// <inheritdoc />
    public override string Summary => _path;

    /// <summary>The explanation text of the page.</summary>
    public string Note { get; }

    /// <summary>True when the host is this computer, so that Browse can open the local folder dialog.</summary>
    public bool CanBrowse { get; }

    /// <summary>The folder.</summary>
    public string Path
    {
        get => _path;
        set => Edit(ref _path, value ?? string.Empty);
    }

    /// <inheritdoc />
    public override HostHyperVSettings Contribute(HostHyperVSettings settings) => _contribute(settings, _path);

    /// <inheritdoc />
    protected override string? Validate() => HostSettingsRules.CheckFolder(_path, _what);
}

/// <summary>
/// A page with one on or off setting: NUMA spanning or the enhanced session mode policy.
/// The two pages differ only in their texts and the setting that they change, so one class makes both.
/// </summary>
public sealed class HostTogglePageViewModel : HostSettingsPageViewModel
{
    private readonly Func<HostHyperVSettings, bool, HostHyperVSettings> _contribute;
    private readonly string _onText;
    private readonly string _offText;
    private bool _isOn;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="kind">The page.</param>
    /// <param name="title">The title.</param>
    /// <param name="glyph">The Segoe icon glyph.</param>
    /// <param name="label">The text of the check box.</param>
    /// <param name="note">The explanation text of the page.</param>
    /// <param name="onText">The summary when the setting is on.</param>
    /// <param name="offText">The summary when the setting is off.</param>
    /// <param name="isOn">The value that the host has now.</param>
    /// <param name="contribute">Puts the value into the settings.</param>
    public HostTogglePageViewModel(
        HostSettingsPageKind kind,
        string title,
        string glyph,
        string label,
        string note,
        string onText,
        string offText,
        bool isOn,
        Func<HostHyperVSettings, bool, HostHyperVSettings> contribute)
        : base(kind)
    {
        Title = title;
        Glyph = glyph;
        Label = label;
        Note = note;
        _onText = onText;
        _offText = offText;
        _isOn = isOn;
        _contribute = contribute;
    }

    /// <summary>
    /// Makes the NUMA spanning page.
    /// </summary>
    /// <param name="settings">The settings that the host has now.</param>
    /// <returns>The page.</returns>
    public static HostTogglePageViewModel ForNumaSpanning(HostHyperVSettings settings) => new(
        HostSettingsPageKind.NumaSpanning,
        "NUMA Spanning",
        "\uE950",
        "Allow virtual machines to span physical NUMA nodes",
        "When NUMA spanning is on, a virtual machine can use memory and processors of more than one NUMA node. Thus, the host can start more virtual machines, but the performance can be lower. "
            + "After a change, restart the Hyper-V Virtual Machine Management service.",
        "Allowed",
        "Not allowed",
        settings.NumaSpanningEnabled,
        (s, on) => s with { NumaSpanningEnabled = on });

    /// <summary>
    /// Makes the enhanced session mode policy page.
    /// </summary>
    /// <param name="settings">The settings that the host has now.</param>
    /// <returns>The page.</returns>
    public static HostTogglePageViewModel ForEnhancedSessionMode(HostHyperVSettings settings) => new(
        HostSettingsPageKind.EnhancedSessionMode,
        "Enhanced Session Mode Policy",
        "\uE7F4",
        "Allow enhanced session mode",
        "Enhanced session mode lets the console of a virtual machine use local devices and resources: the clipboard, drives, printers, audio and the screen size. "
            + "The guest operating system must support it.",
        "Allowed",
        "Not allowed",
        settings.EnhancedSessionModeEnabled,
        (s, on) => s with { EnhancedSessionModeEnabled = on });

    /// <inheritdoc />
    public override string Title { get; }

    /// <inheritdoc />
    public override string Glyph { get; }

    /// <inheritdoc />
    public override string Summary => _isOn ? _onText : _offText;

    /// <summary>The text of the check box.</summary>
    public string Label { get; }

    /// <summary>The explanation text of the page.</summary>
    public string Note { get; }

    /// <summary>True when the setting is on.</summary>
    public bool IsOn
    {
        get => _isOn;
        set => Edit(ref _isOn, value);
    }

    /// <inheritdoc />
    public override HostHyperVSettings Contribute(HostHyperVSettings settings) => _contribute(settings, _isOn);
}

/// <summary>
/// The Storage Migrations page: how many storage migrations can run at the same time.
/// </summary>
public sealed class StorageMigrationsPageViewModel : HostSettingsPageViewModel
{
    private int _maximum;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="settings">The settings that the host has now.</param>
    public StorageMigrationsPageViewModel(HostHyperVSettings settings)
        : base(HostSettingsPageKind.StorageMigrations)
    {
        _maximum = settings.MaximumStorageMigrations;
    }

    /// <inheritdoc />
    public override string Title => "Storage Migrations";

    /// <inheritdoc />
    public override string Glyph => "\uE8DE";

    /// <inheritdoc />
    public override string Summary => $"{_maximum} at a time";

    /// <summary>How many storage migrations can run at the same time.</summary>
    public int MaximumMigrations
    {
        get => _maximum;
        set => Edit(ref _maximum, value);
    }

    /// <inheritdoc />
    public override HostHyperVSettings Contribute(HostHyperVSettings settings) => settings with { MaximumStorageMigrations = _maximum };

    /// <inheritdoc />
    protected override string? Validate() => HostSettingsRules.CheckSimultaneous(_maximum, "storage migrations");
}

/// <summary>
/// The Live Migrations page: live migration on or off, the simultaneous count, the networks, the authentication and the performance.
/// It has the values of the Live Migrations page and of its Advanced Features page in Hyper-V Manager.
/// </summary>
public sealed class LiveMigrationsPageViewModel : HostSettingsPageViewModel
{
    private bool _enabled;
    private int _maximum;
    private bool _useAnyNetwork;
    private MigrationAuthentication _authentication;
    private MigrationPerformance _performance;
    private MigrationNetwork? _selectedNetwork;
    private string _newNetwork = string.Empty;
    private string? _newNetworkError;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="settings">The settings to show first.</param>
    public LiveMigrationsPageViewModel(HostHyperVSettings settings)
        : base(HostSettingsPageKind.LiveMigrations)
    {
        LiveMigrationSettings live = settings.LiveMigration;
        _enabled = live.Enabled;
        _maximum = live.MaximumMigrations;
        _useAnyNetwork = live.UseAnyNetwork;
        _authentication = live.Authentication;
        _performance = live.Performance;
        Networks = new ObservableCollection<MigrationNetwork>(live.Networks);

        AddNetworkCommand = new DelegateCommand(_ => AddNetwork(), _ => !_useAnyNetwork && _newNetwork.Trim().Length > 0);
        RemoveNetworkCommand = new DelegateCommand(_ => RemoveNetwork(), _ => !_useAnyNetwork && _selectedNetwork is not null);
        MoveUpCommand = new DelegateCommand(_ => MoveNetwork(-1), _ => CanMove(-1));
        MoveDownCommand = new DelegateCommand(_ => MoveNetwork(1), _ => CanMove(1));
    }

    /// <inheritdoc />
    public override string Title => "Live Migrations";

    /// <inheritdoc />
    public override string Glyph => "\uE8AB";

    /// <inheritdoc />
    public override string Summary => HostSettingsRules.LiveMigrationSummary(Build());

    /// <summary>True when the host sends and receives live migrations.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Edit(ref _enabled, value);
    }

    /// <summary>How many live migrations can run at the same time.</summary>
    public int MaximumMigrations
    {
        get => _maximum;
        set => Edit(ref _maximum, value);
    }

    /// <summary>True to use any available network.</summary>
    public bool UseAnyNetwork
    {
        get => _useAnyNetwork;
        set
        {
            if (Edit(ref _useAnyNetwork, value))
            {
                OnPropertyChanged(nameof(UseSelectedNetworks));
                RaiseNetworkCommands();
            }
        }
    }

    /// <summary>True to use only the networks in <see cref="Networks"/>. The opposite of <see cref="UseAnyNetwork"/>, for the second radio button.</summary>
    public bool UseSelectedNetworks
    {
        get => !_useAnyNetwork;
        set
        {
            if (value)
            {
                UseAnyNetwork = false;
            }
        }
    }

    /// <summary>The networks for live migration, in order of priority.</summary>
    public ObservableCollection<MigrationNetwork> Networks { get; }

    /// <summary>The selected network in the list.</summary>
    public MigrationNetwork? SelectedNetwork
    {
        get => _selectedNetwork;
        set
        {
            if (SetProperty(ref _selectedNetwork, value))
            {
                RaiseNetworkCommands();
            }
        }
    }

    /// <summary>The text of the network to add, for example "10.0.10.0/24".</summary>
    public string NewNetwork
    {
        get => _newNetwork;
        set
        {
            if (SetProperty(ref _newNetwork, value ?? string.Empty))
            {
                NewNetworkError = null;
                AddNetworkCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The problem of the last network that the user tried to add, or null.</summary>
    public string? NewNetworkError
    {
        get => _newNetworkError;
        private set => SetProperty(ref _newNetworkError, value);
    }

    /// <summary>True to use CredSSP.</summary>
    public bool UseCredSsp
    {
        get => _authentication == MigrationAuthentication.CredSsp;
        set => SetAuthentication(value, MigrationAuthentication.CredSsp);
    }

    /// <summary>True to use Kerberos.</summary>
    public bool UseKerberos
    {
        get => _authentication == MigrationAuthentication.Kerberos;
        set => SetAuthentication(value, MigrationAuthentication.Kerberos);
    }

    /// <summary>True to send the memory directly over TCP/IP.</summary>
    public bool UseTcpIp
    {
        get => _performance == MigrationPerformance.TcpIp;
        set => SetPerformance(value, MigrationPerformance.TcpIp);
    }

    /// <summary>True to compress the memory.</summary>
    public bool UseCompression
    {
        get => _performance == MigrationPerformance.Compression;
        set => SetPerformance(value, MigrationPerformance.Compression);
    }

    /// <summary>True to send the memory over SMB.</summary>
    public bool UseSmb
    {
        get => _performance == MigrationPerformance.Smb;
        set => SetPerformance(value, MigrationPerformance.Smb);
    }

    /// <summary>Adds <see cref="NewNetwork"/> to the list.</summary>
    public DelegateCommand AddNetworkCommand { get; }

    /// <summary>Removes the selected network.</summary>
    public DelegateCommand RemoveNetworkCommand { get; }

    /// <summary>Gives the selected network a higher priority.</summary>
    public DelegateCommand MoveUpCommand { get; }

    /// <summary>Gives the selected network a lower priority.</summary>
    public DelegateCommand MoveDownCommand { get; }

    /// <summary>
    /// Makes the live migration settings from the values of the page.
    /// </summary>
    /// <returns>The settings.</returns>
    public LiveMigrationSettings Build() =>
        new(_enabled, _authentication, _maximum, _useAnyNetwork, Networks.ToList(), _performance);

    /// <inheritdoc />
    public override HostHyperVSettings Contribute(HostHyperVSettings settings) => settings with { LiveMigration = Build() };

    /// <inheritdoc />
    protected override string? Validate() => HostSettingsRules.ValidateLiveMigration(Build()).FirstOrDefault();

    /// <summary>
    /// Adds the typed network. A text that is not a network, or a network that is already in the list, gives <see cref="NewNetworkError"/>.
    /// </summary>
    private void AddNetwork()
    {
        if (!MigrationNetwork.TryParse(_newNetwork, out MigrationNetwork? network) || network is null)
        {
            NewNetworkError = "Type a subnet, for example 10.0.10.0/24, or an IP address.";
            return;
        }

        if (Networks.Contains(network))
        {
            NewNetworkError = $"The network {network} is already in the list.";
            return;
        }

        Networks.Add(network);
        SelectedNetwork = network;
        NewNetwork = string.Empty;
        Refresh();
    }

    /// <summary>
    /// Removes the selected network.
    /// </summary>
    private void RemoveNetwork()
    {
        if (_selectedNetwork is { } network && Networks.Remove(network))
        {
            SelectedNetwork = null;
            Refresh();
        }
    }

    /// <summary>
    /// Gives true when the selected network can move in a direction.
    /// </summary>
    /// <param name="offset">-1 for up, 1 for down.</param>
    /// <returns>True when the move is possible.</returns>
    private bool CanMove(int offset)
    {
        int index = _selectedNetwork is null ? -1 : Networks.IndexOf(_selectedNetwork);
        return !_useAnyNetwork && index >= 0 && index + offset >= 0 && index + offset < Networks.Count;
    }

    /// <summary>
    /// Moves the selected network up or down in the list.
    /// </summary>
    /// <param name="offset">-1 for up, 1 for down.</param>
    private void MoveNetwork(int offset)
    {
        if (!CanMove(offset))
        {
            return;
        }

        int index = Networks.IndexOf(_selectedNetwork!);
        Networks.Move(index, index + offset);
        RaiseNetworkCommands();
        Refresh();
    }

    /// <summary>
    /// Sets the authentication from a radio button. A cleared radio button does not change the value.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="value">The authentication of the radio button.</param>
    private void SetAuthentication(bool isChecked, MigrationAuthentication value)
    {
        if (isChecked && Edit(ref _authentication, value, nameof(UseCredSsp)))
        {
            OnPropertyChanged(nameof(UseKerberos));
        }
    }

    /// <summary>
    /// Sets the performance option from a radio button. A cleared radio button does not change the value.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="value">The performance option of the radio button.</param>
    private void SetPerformance(bool isChecked, MigrationPerformance value)
    {
        if (isChecked && Edit(ref _performance, value, nameof(UseTcpIp)))
        {
            OnPropertyChanged(nameof(UseCompression));
            OnPropertyChanged(nameof(UseSmb));
        }
    }

    /// <summary>
    /// Tells the network buttons to do their checks again.
    /// </summary>
    private void RaiseNetworkCommands()
    {
        AddNetworkCommand.RaiseCanExecuteChanged();
        RemoveNetworkCommand.RaiseCanExecuteChanged();
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
    }
}
