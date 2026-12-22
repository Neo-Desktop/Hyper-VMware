using HyperVmware.Manage;

namespace HyperVmware.Services;

/// <summary>
/// The error that an import gives when the host does not have a virtual switch of the configuration.
/// The import has not changed the host. Start it again with <see cref="Models.VmImportOptions.SwitchSelection"/>.
/// </summary>
public sealed class MissingSwitchException : HyperVServiceException
{
    /// <summary>
    /// Makes the exception.
    /// </summary>
    /// <param name="missing">The switches that are not on the host.</param>
    /// <param name="available">The names of the switches of the host.</param>
    public MissingSwitchException(IReadOnlyList<MissingSwitch> missing, IReadOnlyList<string> available)
        : base("The host does not have all the virtual switches of this virtual machine. Select a switch for each one in \"Networks\", then click Import again.")
    {
        Missing = missing;
        Available = available;
    }

    /// <summary>The switches that are not on the host.</summary>
    public IReadOnlyList<MissingSwitch> Missing { get; }

    /// <summary>The names of the switches of the host.</summary>
    public IReadOnlyList<string> Available { get; }
}
