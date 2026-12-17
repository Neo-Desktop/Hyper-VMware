using HyperVmware.Networking;

namespace HyperVmware.ViewModels.Network;

/// <summary>
/// One editable row in the NAT port forwarding table.
/// </summary>
public sealed class PortForwardItemViewModel : ObservableObject
{
    private ForwardProtocol _protocol;
    private int _externalPort;
    private string _internalAddress;
    private int _internalPort;
    private string _description;

    /// <summary>
    /// Makes a row from a rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    public PortForwardItemViewModel(PortForward rule)
    {
        _protocol = rule.Protocol;
        _externalPort = rule.ExternalPort;
        _internalAddress = rule.InternalAddress;
        _internalPort = rule.InternalPort;
        _description = rule.Description;
    }

    /// <summary>
    /// Makes an empty row. The DataGrid uses this constructor when the user adds a row.
    /// </summary>
    public PortForwardItemViewModel()
        : this(new PortForward(ForwardProtocol.Tcp, 0, string.Empty, 0))
    {
    }

    /// <summary>The protocols that the user can select.</summary>
    public static IReadOnlyList<ForwardProtocol> Protocols { get; } = Enum.GetValues<ForwardProtocol>();

    /// <summary>The transport protocol.</summary>
    public ForwardProtocol Protocol
    {
        get => _protocol;
        set => SetProperty(ref _protocol, value);
    }

    /// <summary>The port on the host.</summary>
    public int ExternalPort
    {
        get => _externalPort;
        set => SetProperty(ref _externalPort, value);
    }

    /// <summary>The IPv4 address of the virtual machine.</summary>
    public string InternalAddress
    {
        get => _internalAddress;
        set => SetProperty(ref _internalAddress, value?.Trim() ?? string.Empty);
    }

    /// <summary>The port on the virtual machine.</summary>
    public int InternalPort
    {
        get => _internalPort;
        set => SetProperty(ref _internalPort, value);
    }

    /// <summary>A description for the user. Windows does not keep it.</summary>
    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value ?? string.Empty);
    }

    /// <summary>
    /// Makes a rule from the row.
    /// </summary>
    /// <returns>The rule.</returns>
    public PortForward ToModel() => new(Protocol, ExternalPort, InternalAddress, InternalPort, Description);
}
