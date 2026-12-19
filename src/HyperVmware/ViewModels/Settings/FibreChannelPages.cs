using System.Windows.Input;
using HyperVmware.Models.Settings;
using HyperVmware.Networking.FibreChannel;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The page of a virtual Fibre Channel adapter. The user selects the virtual SAN and sets the two sets of world wide names.
/// Hyper-V adds, changes and removes the adapter only while the virtual machine is off.
/// </summary>
public sealed class FibreChannelAdapterPageViewModel : DevicePageViewModel
{
    /// <summary>The value in the SAN list for an adapter without a SAN.</summary>
    public const string NotConnected = "Not connected";

    private readonly FibreChannelAdapterSettings _adapter;
    private readonly Func<FibreChannelAdapterPageViewModel, IEnumerable<string>> _otherPortNames;
    private string _san;
    private string _nodeA;
    private string _portA;
    private string _nodeB;
    private string _portB;
    private bool _rangeFull;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="adapter">The adapter.</param>
    /// <param name="otherPortNames">Gives the port names that the other Fibre Channel pages of the dialog use.</param>
    public FibreChannelAdapterPageViewModel(
        VmHardwareSettings original, FibreChannelAdapterSettings adapter, Func<FibreChannelAdapterPageViewModel, IEnumerable<string>> otherPortNames)
        : base(original, adapter.Id)
    {
        _adapter = adapter;
        _otherPortNames = otherPortNames;
        _san = adapter.SanName.Length > 0 ? adapter.SanName : NotConnected;
        FcAddressSet addresses = adapter.Addresses;
        _nodeA = WorldWideName.Format(addresses.NodeA);
        _portA = WorldWideName.Format(addresses.PortA);
        _nodeB = WorldWideName.Format(addresses.NodeB);
        _portB = WorldWideName.Format(addresses.PortB);
        CreateAddressesCommand = new DelegateCommand(_ => CreateAddresses(), _ => IsEditable && Original.HostFibreChannel.Range is not null);
    }

    /// <inheritdoc />
    public override string Title => "Fibre Channel Adapter";

    /// <inheritdoc />
    public override string Glyph => "\uEDA2";

    /// <inheritdoc />
    public override string Summary => SanName == NotConnected ? NotConnected : SanName;

    /// <inheritdoc />
    public override int SortRank => 41;

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;

    /// <summary>The SANs that the user can select: "Not connected", the SANs of the host, and the SAN of the adapter when the host does not have it now.</summary>
    public IReadOnlyList<string> SanChoices
    {
        get
        {
            var list = new List<string> { NotConnected };
            list.AddRange(Original.HostFibreChannel.SanNames);
            if (_adapter.SanName.Length > 0 && !list.Contains(_adapter.SanName, StringComparer.Ordinal))
            {
                list.Add(_adapter.SanName);
            }

            return list;
        }
    }

    /// <summary>The selected SAN, or <see cref="NotConnected"/>.</summary>
    public string SanName
    {
        get => _san;
        set => Edit(ref _san, value);
    }

    /// <summary>The WWNN of address set A.</summary>
    public string NodeA
    {
        get => _nodeA;
        set => Edit(ref _nodeA, value);
    }

    /// <summary>The WWPN of address set A.</summary>
    public string PortA
    {
        get => _portA;
        set => Edit(ref _portA, value);
    }

    /// <summary>The WWNN of address set B.</summary>
    public string NodeB
    {
        get => _nodeB;
        set => Edit(ref _nodeB, value);
    }

    /// <summary>The WWPN of address set B.</summary>
    public string PortB
    {
        get => _portB;
        set => Edit(ref _portB, value);
    }

    /// <summary>The addresses as the page has them now.</summary>
    public FcAddressSet Addresses => new FcAddressSet(NodeA.Trim(), PortA.Trim(), NodeB.Trim(), PortB.Trim()).Normalized();

    /// <summary>Puts new addresses from the range of the host into the four fields.</summary>
    public ICommand CreateAddressesCommand { get; }

    /// <summary>The text under the addresses: the range of the host, or what happens when the fields are empty.</summary>
    public string AddressNote => Original.HostFibreChannel.Range is { } range
        ? $"Hyper-V uses set A and set B in turn during a live migration. Zone both sets on the SAN. \"Create Addresses\" uses the range of the host: WWNN {WorldWideName.Format(range.Node)}, WWPN {WorldWideName.Format(range.MinimumPort)} to {WorldWideName.Format(range.MaximumPort)}."
        : "Hyper-V uses set A and set B in turn during a live migration. Leave all four fields empty to let the host make the addresses when you apply.";

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.FibreChannelAdapters.Add(_adapter with
    {
        SanName = SanName == NotConnected ? string.Empty : SanName,
        Addresses = Addresses,
    });

    /// <summary>
    /// Gives the port names that this page uses, for the checks of the other pages.
    /// </summary>
    /// <returns>The WWPN of set A and set B, when they are not empty.</returns>
    public IEnumerable<string> PortNames()
    {
        FcAddressSet addresses = Addresses;
        return new[] { addresses.PortA, addresses.PortB }.Where(p => p.Length > 0);
    }

    /// <summary>
    /// Puts the next two free port names of the host range into the fields. The names that the host and the other pages use are not free.
    /// </summary>
    public void CreateAddresses()
    {
        if (Original.HostFibreChannel.Range is not { } range)
        {
            return;
        }

        var own = new[] { WorldWideName.Normalize(_adapter.Addresses.PortA), WorldWideName.Normalize(_adapter.Addresses.PortB) };
        IEnumerable<string> used = Original.HostFibreChannel.UsedPortNames
            .Where(p => !own.Contains(WorldWideName.Normalize(p), StringComparer.Ordinal))
            .Concat(_otherPortNames(this));
        FcAddressSet? next = range.Next(used);
        _rangeFull = next is null;
        if (next is null)
        {
            Refresh();
            return;
        }

        NodeA = WorldWideName.Format(next.NodeA);
        PortA = WorldWideName.Format(next.PortA);
        NodeB = WorldWideName.Format(next.NodeB);
        PortB = WorldWideName.Format(next.PortB);
    }

    /// <inheritdoc />
    protected override string? Validate()
    {
        if (_rangeFull)
        {
            return "The WWPN range of the host has no free names. Change the range in Edit > Virtual SAN Manager.";
        }

        FcAddressSet addresses = Addresses;
        IReadOnlyList<string> errors = addresses.Validate();
        if (errors.Count > 0)
        {
            return errors[0];
        }

        var others = _otherPortNames(this).Select(WorldWideName.Normalize).ToHashSet(StringComparer.Ordinal);
        if (others.Contains(addresses.PortA) || others.Contains(addresses.PortB))
        {
            return "Two Fibre Channel adapters cannot use the same WWPN.";
        }

        return null;
    }
}
