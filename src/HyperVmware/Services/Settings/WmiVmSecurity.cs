using System.Management;
using System.Runtime.Versioning;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Changes the security settings of a virtual machine through Msvm_SecurityService: the key protector, the virtual TPM and the policy.
/// The settings dialog and the New Virtual Machine wizard use it.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiVmSecurity
{
    /// <summary>
    /// Adds a new local key protector, as Set-VMKeyProtector -NewLocalKeyProtector does.
    /// Hyper-V needs a key protector before the TPM or shielding can go on.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the virtual machine.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The host cannot make a key protector, or the step failed.</exception>
    public static void AddLocalKeyProtector(ManagementScope scope, ManagementObject systemSettings, CancellationToken cancellationToken)
    {
        byte[] protector = WmiHostGuardian.CreateLocalKeyProtector(scope);
        using ManagementObject service = GetService(scope);
        using ManagementObject current = GetSettings(systemSettings);
        Call(
            scope,
            service,
            "SetKeyProtector",
            p =>
            {
                p["SecuritySettingData"] = Text(current);
                p["KeyProtector"] = protector;
            },
            "Add the key protector",
            cancellationToken);
    }

    /// <summary>
    /// Changes the security settings.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the virtual machine.</param>
    /// <param name="fill">Puts the new values into the Msvm_SecuritySettingData object.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The step failed.</exception>
    public static void Modify(ManagementScope scope, ManagementObject systemSettings, Action<ManagementBaseObject> fill, CancellationToken cancellationToken)
    {
        using ManagementObject service = GetService(scope);
        using ManagementObject settings = GetSettings(systemSettings);
        fill(settings);
        Call(scope, service, "ModifySecuritySettings", p => p["SecuritySettingData"] = Text(settings), "Change the security settings", cancellationToken);
    }

    /// <summary>
    /// Gets the security service of the host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The Msvm_SecurityService object. The caller must release it.</returns>
    private static ManagementObject GetService(ManagementScope scope) =>
        Single(scope, "SELECT * FROM Msvm_SecurityService", "the security service");

    /// <summary>
    /// Gets the security settings of a virtual machine.
    /// </summary>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the virtual machine.</param>
    /// <returns>The Msvm_SecuritySettingData object. The caller must release it.</returns>
    /// <exception cref="HyperVServiceException">The host has no security settings for the virtual machine.</exception>
    private static ManagementObject GetSettings(ManagementObject systemSettings)
    {
        using ManagementObjectCollection items = systemSettings.GetRelated("Msvm_SecuritySettingData");
        return items.Cast<ManagementObject>().FirstOrDefault()
            ?? throw new HyperVServiceException("The host has no security settings for this virtual machine.");
    }
}
