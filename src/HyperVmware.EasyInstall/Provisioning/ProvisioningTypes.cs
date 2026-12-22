namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// The host values that the wizard shows as defaults.
/// </summary>
/// <param name="VmLocation">The default folder for new virtual machines on the host.</param>
/// <param name="Switches">The names of the virtual switches on the host.</param>
/// <param name="DefaultSwitch">The switch to select first, for example "Default Switch". Null when there are no switches.</param>
/// <param name="Platform">The Windows version and the processors of the host. They set the limits of the wizard.</param>
/// <param name="TpmSupported">True when the host can add a virtual TPM to a new virtual machine.</param>
public sealed record ProvisioningDefaults(
    string VmLocation, IReadOnlyList<string> Switches, string? DefaultSwitch, HostPlatform Platform, bool TpmSupported);

/// <summary>
/// The progress of a virtual machine creation.
/// </summary>
/// <param name="Step">The number of the step that starts, from 1.</param>
/// <param name="TotalSteps">The number of steps.</param>
/// <param name="Text">The text of the step, for example "Creating the virtual hard disk".</param>
public sealed record ProvisioningProgress(int Step, int TotalSteps, string Text)
{
    /// <summary>The progress in percent, from 0 to 100.</summary>
    public double Percent => TotalSteps == 0 ? 100 : 100.0 * (Step - 1) / TotalSteps;
}

/// <summary>
/// The result of a virtual machine creation.
/// </summary>
/// <param name="VmId">The GUID of the new virtual machine.</param>
/// <param name="Warning">A text about a step that failed after the virtual machine started. Null when all steps were good.</param>
public sealed record ProvisioningResult(string VmId, string? Warning);

/// <summary>
/// An error during the creation of a virtual machine. The message tells the user which step failed and why.
/// </summary>
public sealed class ProvisioningException : Exception
{
    /// <summary>
    /// Makes a new exception.
    /// </summary>
    /// <param name="message">The text for the user.</param>
    /// <param name="inner">The cause, if known.</param>
    public ProvisioningException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
