using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// Makes new virtual machines on one host. The New Virtual Machine wizard uses this interface.
/// </summary>
public interface IVmProvisioner
{
    /// <summary>
    /// Reads the host defaults: the virtual machine folder, the switches and the number of processors.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The defaults.</returns>
    /// <exception cref="ProvisioningException">The host cannot give the values.</exception>
    Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads an installer disc image on the host and finds its operating system.
    /// </summary>
    /// <param name="isoPath">The path of the disc image on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The detection, or null when the file is not a disc image.</returns>
    /// <exception cref="ProvisioningException">The file cannot be read.</exception>
    Task<GuestOsDetection?> InspectIsoAsync(string isoPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a virtual machine. When a step fails before the virtual machine starts, the method removes
    /// the parts that it made.
    /// </summary>
    /// <param name="plan">The plan. It must be valid.</param>
    /// <param name="progress">Receives a report at the start of each step. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The new virtual machine.</returns>
    /// <exception cref="ProvisioningException">A step failed. The message tells which step.</exception>
    Task<ProvisioningResult> CreateAsync(NewVmPlan plan, IProgress<ProvisioningProgress>? progress = null, CancellationToken cancellationToken = default);
}
