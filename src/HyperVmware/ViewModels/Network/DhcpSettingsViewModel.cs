using System.Collections.ObjectModel;
using System.Globalization;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using HyperVmware.Services;

namespace HyperVmware.ViewModels.Network;

/// <summary>
/// The view model of the DHCP Settings dialog. It is like the VMware "DHCP Settings" dialog, with the DNS, the
/// domain name, the reservations and the custom options in addition. It edits a copy: the switch gets the settings
/// only when the user clicks OK.
/// </summary>
public sealed class DhcpSettingsViewModel : ObservableObject
{
    private readonly Ipv4Subnet _subnet;
    private readonly bool _isNat;
    private string _startText = string.Empty;
    private string _endText = string.Empty;
    private string _defaultLeaseText = string.Empty;
    private string _maxLeaseText = string.Empty;
    private bool _giveRouter;
    private string _routerText = string.Empty;
    private bool _useHostDns;
    private string _dnsText = string.Empty;
    private string _domainName = string.Empty;
    private string? _errorText;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="networkName">The switch name, for the title.</param>
    /// <param name="subnet">The host address and prefix of the network.</param>
    /// <param name="isNat">True for a NAT network. The defaults then give the gateway and the host DNS servers.</param>
    /// <param name="settings">The settings to edit, or null for the defaults.</param>
    public DhcpSettingsViewModel(string networkName, Ipv4Subnet subnet, bool isNat, DhcpScopeSettings? settings)
    {
        NetworkName = networkName;
        _subnet = subnet;
        _isNat = isNat;
        Load(settings ?? DhcpScopeSettings.DefaultFor(subnet, isNat));
    }

    /// <summary>The switch name.</summary>
    public string NetworkName { get; }

    /// <summary>The subnet text, for example "192.168.100.0/24 (mask 255.255.255.0)".</summary>
    public string SubnetText => $"{_subnet.NetworkText} (mask {_subnet.MaskText})";

    /// <summary>The host address. The DHCP service uses it as its address.</summary>
    public string ServerText => _subnet.AddressText;

    /// <summary>The start address text.</summary>
    public string StartText
    {
        get => _startText;
        set => SetProperty(ref _startText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The end address text.</summary>
    public string EndText
    {
        get => _endText;
        set => SetProperty(ref _endText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The default lease time in minutes.</summary>
    public string DefaultLeaseText
    {
        get => _defaultLeaseText;
        set => SetProperty(ref _defaultLeaseText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The maximum lease time in minutes.</summary>
    public string MaxLeaseText
    {
        get => _maxLeaseText;
        set => SetProperty(ref _maxLeaseText, value?.Trim() ?? string.Empty);
    }

    /// <summary>True to give a default gateway.</summary>
    public bool GiveRouter
    {
        get => _giveRouter;
        set => SetProperty(ref _giveRouter, value);
    }

    /// <summary>The default gateway text.</summary>
    public string RouterText
    {
        get => _routerText;
        set => SetProperty(ref _routerText, value?.Trim() ?? string.Empty);
    }

    /// <summary>True to give the DNS servers of the host.</summary>
    public bool UseHostDns
    {
        get => _useHostDns;
        set => SetProperty(ref _useHostDns, value);
    }

    /// <summary>More DNS servers, separated by commas.</summary>
    public string DnsText
    {
        get => _dnsText;
        set => SetProperty(ref _dnsText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The DNS domain name.</summary>
    public string DomainName
    {
        get => _domainName;
        set => SetProperty(ref _domainName, value?.Trim() ?? string.Empty);
    }

    /// <summary>The fixed addresses.</summary>
    public ObservableCollection<DhcpReservationRowViewModel> Reservations { get; } = new();

    /// <summary>The custom options.</summary>
    public ObservableCollection<DhcpOptionRowViewModel> Options { get; } = new();

    /// <summary>The current leases. Read-only.</summary>
    public ObservableCollection<DhcpLeaseRow> Leases { get; } = new();

    /// <summary>The problems after the last <see cref="TryBuild"/>, or null.</summary>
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

    /// <summary>
    /// Sets all the fields to the VMware defaults for the network.
    /// </summary>
    public void ResetToDefaults() => Load(DhcpScopeSettings.DefaultFor(_subnet, _isNat));

    /// <summary>
    /// Reads the leases of the network from the host.
    /// </summary>
    /// <param name="service">The network service.</param>
    /// <param name="switchId">The switch identifier. Empty for a new switch, which has no leases.</param>
    /// <returns>A task that completes when the list is filled.</returns>
    public async Task LoadLeasesAsync(INetworkService service, string switchId)
    {
        Leases.Clear();
        if (string.IsNullOrEmpty(switchId))
        {
            return;
        }

        foreach (DhcpLease lease in await service.GetDhcpLeasesAsync(switchId))
        {
            Leases.Add(DhcpLeaseRow.From(lease));
        }
    }

    /// <summary>
    /// Makes the settings from the fields and checks them.
    /// </summary>
    /// <param name="settings">The settings, when the method gives true.</param>
    /// <returns>True when the fields are correct. Otherwise <see cref="ErrorText"/> has the problems.</returns>
    public bool TryBuild(out DhcpScopeSettings? settings)
    {
        var errors = new List<string>();
        settings = null;

        uint start = ParseAddress(_startText, "the start address", errors);
        uint end = ParseAddress(_endText, "the end address", errors);
        int defaultLease = ParseMinutes(_defaultLeaseText, "the default lease time", errors);
        int maxLease = ParseMinutes(_maxLeaseText, "the maximum lease time", errors);
        uint? router = _giveRouter ? ParseAddress(_routerText, "the gateway", errors) : null;

        List<uint> dns = new();
        if (_dnsText.Length > 0 && !DhcpOptionEncoder.TryParseAddressList(_dnsText, out dns))
        {
            errors.Add($"\"{_dnsText}\" is not a list of IPv4 addresses.");
        }

        var reservations = new List<DhcpReservation>();
        foreach (DhcpReservationRowViewModel row in Reservations)
        {
            reservations.Add(row.ToModel(out string? error));
            AddError(errors, error);
        }

        var options = new List<DhcpCustomOption>();
        foreach (DhcpOptionRowViewModel row in Options)
        {
            options.Add(row.ToModel(out string? error));
            AddError(errors, error);
        }

        if (errors.Count == 0)
        {
            var built = new DhcpScopeSettings
            {
                RangeStart = start,
                RangeEnd = end,
                DefaultLeaseSeconds = defaultLease,
                MaxLeaseSeconds = maxLease,
                Router = router,
                UseHostDnsServers = _useHostDns,
                DnsServers = dns,
                DomainName = _domainName,
                Reservations = reservations,
                Options = options,
            };
            errors.AddRange(DhcpScopeValidator.Validate($"Network \"{NetworkName}\"", _subnet, built));
            if (errors.Count == 0)
            {
                settings = built;
            }
        }

        ErrorText = errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
        return settings is not null;
    }

    /// <summary>
    /// Fills the fields from settings.
    /// </summary>
    /// <param name="settings">The settings.</param>
    private void Load(DhcpScopeSettings settings)
    {
        StartText = Ipv4Subnet.FormatAddress(settings.RangeStart);
        EndText = Ipv4Subnet.FormatAddress(settings.RangeEnd);
        DefaultLeaseText = (settings.DefaultLeaseSeconds / 60).ToString(CultureInfo.InvariantCulture);
        MaxLeaseText = (settings.MaxLeaseSeconds / 60).ToString(CultureInfo.InvariantCulture);
        GiveRouter = settings.Router is not null;
        RouterText = Ipv4Subnet.FormatAddress(settings.Router ?? _subnet.Address);
        UseHostDns = settings.UseHostDnsServers;
        DnsText = string.Join(", ", settings.DnsServers.Select(Ipv4Subnet.FormatAddress));
        DomainName = settings.DomainName;

        Reservations.Clear();
        foreach (DhcpReservation reservation in settings.Reservations)
        {
            Reservations.Add(new DhcpReservationRowViewModel(reservation));
        }

        Options.Clear();
        foreach (DhcpCustomOption option in settings.Options)
        {
            Options.Add(new DhcpOptionRowViewModel(option));
        }

        ErrorText = null;
    }

    /// <summary>
    /// Parses an address field.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="what">The field name for the error text.</param>
    /// <param name="errors">The list that gets the problem.</param>
    /// <returns>The address, or zero when the text is not correct.</returns>
    private static uint ParseAddress(string text, string what, List<string> errors)
    {
        if (Ipv4Subnet.TryParseAddress(text, out uint value))
        {
            return value;
        }

        errors.Add($"Type a correct IPv4 address for {what}.");
        return 0;
    }

    /// <summary>
    /// Parses a time field in minutes.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="what">The field name for the error text.</param>
    /// <param name="errors">The list that gets the problem.</param>
    /// <returns>The time in seconds, or zero when the text is not correct.</returns>
    private static int ParseMinutes(string text, string what, List<string> errors)
    {
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes <= DhcpScopeValidator.MaxLeaseSeconds / 60)
        {
            return minutes * 60;
        }

        errors.Add($"Type {what} as a number of minutes.");
        return 0;
    }

    /// <summary>
    /// Adds a row problem to the list, with a capital first letter.
    /// </summary>
    /// <param name="errors">The list.</param>
    /// <param name="error">The problem, or null.</param>
    private static void AddError(List<string> errors, string? error)
    {
        if (!string.IsNullOrEmpty(error))
        {
            errors.Add(char.ToUpperInvariant(error[0]) + error[1..] + ".");
        }
    }
}
