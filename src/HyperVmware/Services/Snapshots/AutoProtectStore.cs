using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Reads and writes the AutoProtect settings of each virtual machine.
/// </summary>
public interface IAutoProtectStore : IVmStore<AutoProtectSettings>
{
}

/// <summary>
/// Keeps the AutoProtect settings of each virtual machine as JSON files. The folder is
/// %LOCALAPPDATA%\HyperVmware\AutoProtect\&lt;host&gt;\&lt;vm id&gt;.json.
/// </summary>
public sealed class AutoProtectStore : VmJsonFileStore<AutoProtectSettings>, IAutoProtectStore
{
    /// <summary>
    /// Makes a store in the default folder of the current user.
    /// </summary>
    public AutoProtectStore()
        : this(DefaultRoot("AutoProtect"))
    {
    }

    /// <summary>
    /// Makes a store in a specified folder.
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    public AutoProtectStore(string root)
        : base(root)
    {
    }
}

/// <summary>
/// Keeps the AutoProtect settings in memory. Demo mode and the unit tests use it.
/// </summary>
public sealed class MemoryAutoProtectStore : MemoryVmStore<AutoProtectSettings>, IAutoProtectStore
{
}
