using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.ViewModels.Network;

/// <summary>
/// One physical adapter in the team list of a bridged switch. The check box adds the adapter to the SET team.
/// </summary>
public sealed class TeamMemberViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _isMember;

    /// <summary>
    /// Makes the row.
    /// </summary>
    /// <param name="adapter">The physical adapter.</param>
    /// <param name="isMember">True when the adapter is in the team.</param>
    /// <param name="changed">Called after the user changes the check box.</param>
    public TeamMemberViewModel(PhysicalAdapter adapter, bool isMember, Action changed)
    {
        Adapter = adapter;
        _isMember = isMember;
        _changed = changed;
    }

    /// <summary>The physical adapter.</summary>
    public PhysicalAdapter Adapter { get; }

    /// <summary>True when the adapter is in the team.</summary>
    public bool IsMember
    {
        get => _isMember;
        set
        {
            if (SetProperty(ref _isMember, value))
            {
                _changed();
            }
        }
    }
}

/// <summary>
/// One extension in the extension list of a switch. The check box turns the extension on or off.
/// </summary>
public sealed class SwitchExtensionItemViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _enabled;

    /// <summary>
    /// Makes the row.
    /// </summary>
    /// <param name="model">The extension as the host has it.</param>
    /// <param name="changed">Called after the user changes the check box.</param>
    public SwitchExtensionItemViewModel(SwitchExtension model, Action changed)
    {
        Model = model;
        _enabled = model.Enabled;
        _changed = changed;
    }

    /// <summary>The extension as the host has it.</summary>
    public SwitchExtension Model { get; }

    /// <summary>The display name.</summary>
    public string Name => Model.Name;

    /// <summary>The type text, for example "Filter".</summary>
    public string KindText => Model.Kind.ToString();

    /// <summary>The vendor and the version.</summary>
    public string VendorText => string.IsNullOrEmpty(Model.Version) ? Model.Vendor : $"{Model.Vendor} {Model.Version}";

    /// <summary>True when the extension is on.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                _changed();
            }
        }
    }

    /// <summary>
    /// Makes the extension with the state of the check box.
    /// </summary>
    /// <returns>The extension.</returns>
    public SwitchExtension ToModel() => Model with { Enabled = _enabled };
}

/// <summary>
/// One editable row in the reservation table of the DHCP settings.
/// </summary>
public sealed class DhcpReservationRowViewModel : ObservableObject
{
    private string _macText;
    private string _addressText;
    private string _hostName;

    /// <summary>
    /// Makes a row from a reservation.
    /// </summary>
    /// <param name="reservation">The reservation.</param>
    public DhcpReservationRowViewModel(DhcpReservation reservation)
    {
        _macText = MacAddress.Format(reservation.MacAddress);
        _addressText = reservation.Address == 0 ? string.Empty : Ipv4Subnet.FormatAddress(reservation.Address);
        _hostName = reservation.HostName;
    }

    /// <summary>
    /// Makes an empty row. The DataGrid uses this constructor.
    /// </summary>
    public DhcpReservationRowViewModel()
        : this(new DhcpReservation(string.Empty, 0))
    {
    }

    /// <summary>The MAC address text, with or without separators.</summary>
    public string MacText
    {
        get => _macText;
        set => SetProperty(ref _macText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The IPv4 address text.</summary>
    public string AddressText
    {
        get => _addressText;
        set => SetProperty(ref _addressText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The optional host name.</summary>
    public string HostName
    {
        get => _hostName;
        set => SetProperty(ref _hostName, value?.Trim() ?? string.Empty);
    }

    /// <summary>
    /// Makes the reservation from the row.
    /// </summary>
    /// <param name="error">The problem when the address text is not an IPv4 address; otherwise null.</param>
    /// <returns>The reservation. The address is zero when the text is not correct.</returns>
    public DhcpReservation ToModel(out string? error)
    {
        error = Ipv4Subnet.TryParseAddress(_addressText, out uint address)
            ? null
            : $"the reservation address \"{_addressText}\" for {_macText} is not a correct IPv4 address";
        return new DhcpReservation(MacAddress.Normalize(_macText), address, _hostName);
    }
}

/// <summary>
/// One editable row in the custom option table of the DHCP settings.
/// </summary>
public sealed class DhcpOptionRowViewModel : ObservableObject
{
    private string _codeText;
    private DhcpOptionFormat _format;
    private string _value;

    /// <summary>
    /// Makes a row from an option.
    /// </summary>
    /// <param name="option">The option.</param>
    public DhcpOptionRowViewModel(DhcpCustomOption option)
    {
        _codeText = option.Code == 0 ? string.Empty : option.Code.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _format = option.Format;
        _value = option.Value;
    }

    /// <summary>
    /// Makes an empty row. The DataGrid uses this constructor.
    /// </summary>
    public DhcpOptionRowViewModel()
        : this(new DhcpCustomOption(0, DhcpOptionFormat.Text, string.Empty))
    {
    }

    /// <summary>The formats that the user can select.</summary>
    public static IReadOnlyList<DhcpOptionFormat> Formats { get; } = Enum.GetValues<DhcpOptionFormat>();

    /// <summary>The option code text, from 1 to 254.</summary>
    public string CodeText
    {
        get => _codeText;
        set => SetProperty(ref _codeText, value?.Trim() ?? string.Empty);
    }

    /// <summary>The format of the value.</summary>
    public DhcpOptionFormat Format
    {
        get => _format;
        set => SetProperty(ref _format, value);
    }

    /// <summary>The value text.</summary>
    public string Value
    {
        get => _value;
        set => SetProperty(ref _value, value ?? string.Empty);
    }

    /// <summary>
    /// Makes the option from the row.
    /// </summary>
    /// <param name="error">The problem when the code is not a number from 1 to 254; otherwise null.</param>
    /// <returns>The option. The code is zero when the text is not correct.</returns>
    public DhcpCustomOption ToModel(out string? error)
    {
        bool ok = byte.TryParse(_codeText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out byte code)
            && code is > 0 and < 255;
        error = ok ? null : $"the option code \"{_codeText}\" must be a number from 1 to 254";
        return new DhcpCustomOption(ok ? code : (byte)0, _format, _value);
    }
}

/// <summary>
/// One lease in the lease list of the DHCP settings. The list is read-only.
/// </summary>
/// <param name="MacText">The MAC address of the client, with dashes.</param>
/// <param name="AddressText">The leased address.</param>
/// <param name="ExpiresText">The local end time, or the state for a declined address.</param>
public sealed record DhcpLeaseRow(string MacText, string AddressText, string ExpiresText)
{
    /// <summary>
    /// Makes a row from a lease.
    /// </summary>
    /// <param name="lease">The lease.</param>
    /// <returns>The row.</returns>
    public static DhcpLeaseRow From(DhcpLease lease) => new(
        lease.MacAddress == 0 ? "(declined)" : MacAddress.Format(lease.MacAddress.ToString("X12", System.Globalization.CultureInfo.InvariantCulture)),
        Ipv4Subnet.FormatAddress(lease.Address),
        lease.ExpiresUtc.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture));
}
