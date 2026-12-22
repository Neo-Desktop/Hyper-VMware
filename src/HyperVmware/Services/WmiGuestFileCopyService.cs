using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// Copies files into a guest through WMI: Msvm_GuestFileService.CopyFilesToGuest, the method that Copy-VMFile uses.
/// </summary>
/// <remarks>
/// <para>The source file must be on a disk of the host. For a remote host, the service copies each file to
/// C:\ProgramData\Hyper-VMware\Transfer on the host through \\HOST\C$ first, and deletes it after the copy.</para>
/// <para>Windows guests need the "Hyper-V Guest Service Interface" service. Linux guests need the
/// hv_fcopy daemon, which the Guest Additions install.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiGuestFileCopyService : GuestFileCopyServiceBase
{
    /// <summary>The folder on a remote host for files on their way to a guest.</summary>
    private const string RemoteTransferDirectory = @"C:\ProgramData\Hyper-VMware\Transfer";

    /// <summary>The EnabledState value of an integration service that is on.</summary>
    private const ushort Enabled = 2;

    /// <summary>The longest time for the copy of one file. A large file needs much more time than a settings change.</summary>
    private static readonly TimeSpan CopyTimeout = TimeSpan.FromHours(24);

    private readonly WmiVmContext _context;

    /// <summary>
    /// Makes a service for one host. The service connects at the first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials to use.</param>
    public WmiGuestFileCopyService(HostConnection connection)
    {
        _context = new WmiVmContext(connection);
    }

    /// <inheritdoc />
    protected override bool EnsureGuestServices(string vmId)
    {
        return _context.Run("Turn on the Guest Service Interface", () =>
        {
            using ManagementObject settings = _context.GetSystemSettings(vmId);
            ManagementObject? component = settings.GetRelated("Msvm_GuestServiceInterfaceComponentSettingData")
                .Cast<ManagementObject>()
                .FirstOrDefault();
            if (component is null)
            {
                throw new HyperVServiceException(
                    "This virtual machine has no Guest Service Interface. Upgrade its configuration version to copy files.");
            }

            using (component)
            {
                if (Convert.ToUInt16(component["EnabledState"]) == Enabled)
                {
                    return false;
                }

                component["EnabledState"] = Enabled;
                using ManagementObject service = WmiHost.GetManagementService(_context.Scope);
                WmiHost.InvokeAndWait(_context.Scope, service, "ModifyResourceSettings",
                    input => input["ResourceSettings"] = new[] { component.GetText(TextFormat.WmiDtd20) },
                    "Turn on the Guest Service Interface");
                return true;
            }
        });
    }

    /// <inheritdoc />
    protected override void CopyOne(string vmId, FileCopyItem item)
    {
        string hostSource = item.SourcePath;
        string? staged = null;
        if (!_context.Connection.IsLocal)
        {
            staged = Path.Combine(RemoteTransferDirectory, Guid.NewGuid().ToString("N"), Path.GetFileName(item.SourcePath));
            try
            {
                _context.CopyToHost(item.SourcePath, staged, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new HyperVServiceException($"Cannot copy the file to {_context.HostDisplayName}: {ex.Message}", ex);
            }

            hostSource = staged;
        }

        try
        {
            _context.Run("Copy the file to the guest", () =>
            {
                using ManagementObject fileService = _context.GetBySystemName("Msvm_GuestFileService", vmId)
                    ?? throw new HyperVServiceException(
                        "The guest does not answer the file copy request. Start the virtual machine, and make sure that the guest has the integration services (Windows) or the hv_fcopy daemon (Linux).");

                using var settingClass = new ManagementClass(_context.Scope, new ManagementPath("Msvm_CopyFileToGuestSettingData"), null);
                using ManagementObject setting = settingClass.CreateInstance();
                setting["SourcePath"] = hostSource;
                setting["DestinationPath"] = item.GuestPath;
                setting["OverwriteExisting"] = item.Overwrite;
                setting["CreateFullPath"] = true;

                WmiHost.InvokeAndWait(_context.Scope, fileService, "CopyFilesToGuest",
                    input => input["CopyFileToGuestSettings"] = new[] { setting.GetText(TextFormat.WmiDtd20) },
                    $"Copy {Path.GetFileName(item.SourcePath)}",
                    CopyTimeout);
                return true;
            });
        }
        finally
        {
            if (staged is not null)
            {
                TryDeleteStaged(staged);
            }
        }
    }

    /// <inheritdoc />
    protected override string? ReadGuestOsName(string vmId)
    {
        return _context.Run("Read the guest data", () =>
        {
            using ManagementObject? kvp = _context.GetBySystemName("Msvm_KvpExchangeComponent", vmId);
            return kvp?["GuestIntrinsicExchangeItems"] is string[] items ? KvpItems.Find(items, KvpItems.OsName) : null;
        });
    }

    /// <summary>
    /// Deletes a staged file and its folder on the remote host. Errors are ignored.
    /// </summary>
    /// <param name="hostPath">The staged path on the host.</param>
    private void TryDeleteStaged(string hostPath)
    {
        try
        {
            string directory = _context.ToAdminShare(Path.GetDirectoryName(hostPath)!);
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder stays in C:\ProgramData\Hyper-VMware\Transfer. It is safe to delete by hand.
        }
    }
}
