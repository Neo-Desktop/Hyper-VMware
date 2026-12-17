using System.ComponentModel;
using System.DirectoryServices.AccountManagement;
using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using HyperVmware.Sharing;
using Microsoft.Win32;

namespace HyperVmware.Services;

/// <summary>
/// The elevated helper. It makes the host objects for the shared folders of one virtual machine:
/// a local account, one SMB share for each folder, and the folder permissions for the account.
/// It also registers the Hyper-V socket service of the guest agent.
/// </summary>
/// <remarks>
/// <para>Each virtual machine has its own account. The account is hidden from the sign-in screen and
/// is not a member of the Users group. Only that account has access to the shares of the virtual machine.</para>
/// <para>The helper first removes all shares of the virtual machine and all permissions of the account,
/// then makes the shares and permissions for the new list. Thus, the result is always the same for one list.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
public static class ShareProvisioner
{
    /// <summary>The registry key that hides accounts from the sign-in screen.</summary>
    private const string HiddenAccountsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList";

    /// <summary>
    /// Runs the helper for a request file and writes errors next to it. This is the entry point of "--provision-sharing FILE".
    /// </summary>
    /// <param name="requestPath">The request file.</param>
    /// <returns>The process exit code: 0 when the operation succeeded, 1 when it failed.</returns>
    public static int RunFromFile(string requestPath)
    {
        try
        {
            Apply(ShareProvisionRequest.ReadAndDelete(requestPath));
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(requestPath + ShareProvisionRequest.ErrorFileExtension, ex.Message);
            }
            catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException)
            {
                // The parent then shows a general error.
            }

            return 1;
        }
    }

    /// <summary>
    /// Gives true when this process runs as administrator.
    /// </summary>
    public static bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>
    /// Makes the host objects match the request. The caller must be an administrator.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <exception cref="InvalidOperationException">An operation failed. The message tells which one.</exception>
    public static void Apply(ShareProvisionRequest request)
    {
        RegisterAgentService();

        string accountName = ShareNaming.AccountName(request.VmId);
        RemoveShares(request.VmId);

        if (request.Folders.Count == 0)
        {
            SecurityIdentifier? old = FindAccountSid(accountName);
            if (old is not null)
            {
                RemovePermissions(old, request.PreviousHostPaths);
            }

            DeleteAccount(accountName);
            return;
        }

        foreach (SharedFolder folder in request.Folders)
        {
            if (!Directory.Exists(folder.HostPath))
            {
                throw new InvalidOperationException($"The folder \"{folder.HostPath}\" does not exist.");
            }
        }

        SecurityIdentifier sid = EnsureAccount(accountName, request.Password);
        RemovePermissions(sid, request.PreviousHostPaths.Concat(request.Folders.Select(f => f.HostPath)));

        foreach (SharedFolder folder in request.Folders)
        {
            var rights = folder.ReadOnly ? FileSystemRights.ReadAndExecute : FileSystemRights.Modify;
            var directory = new DirectoryInfo(folder.HostPath);
            DirectorySecurity security = directory.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(
                sid, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            directory.SetAccessControl(security);

            NetShareInterop.AddShare(
                ShareNaming.ShareName(request.VmId, folder.Name),
                directory.FullName,
                $"{ShareNaming.Description}: {folder.Name}",
                sid,
                folder.ReadOnly ? NetShareInterop.ReadAccess : NetShareInterop.ChangeAccess);
        }
    }

    /// <summary>
    /// Registers the Hyper-V socket service of the guest agent. Without this key, Hyper-V refuses the connections of the guests.
    /// </summary>
    public static void RegisterAgentService()
    {
        using RegistryKey key = Registry.LocalMachine.CreateSubKey($@"{HvSocket.RegistryKey}\{{{HvSocket.ServiceId}}}");
        key.SetValue("ElementName", HvSocket.ServiceElementName, RegistryValueKind.String);
    }

    /// <summary>
    /// Gives true when the Hyper-V socket service of the guest agent is registered. Any user can read this key.
    /// </summary>
    public static bool IsAgentServiceRegistered
    {
        get
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"{HvSocket.RegistryKey}\{{{HvSocket.ServiceId}}}");
            return key is not null;
        }
    }

    /// <summary>
    /// Makes or updates the local account of a virtual machine.
    /// </summary>
    /// <param name="name">The account name.</param>
    /// <param name="password">The password.</param>
    /// <returns>The account SID.</returns>
    private static SecurityIdentifier EnsureAccount(string name, string password)
    {
        using var context = new PrincipalContext(ContextType.Machine);
        UserPrincipal user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, name)
            ?? new UserPrincipal(context) { SamAccountName = name, Name = name };
        using (user)
        {
            user.SetPassword(password);
            user.Description = ShareNaming.Description;
            user.DisplayName = ShareNaming.Description;
            user.PasswordNeverExpires = true;
            user.UserCannotChangePassword = true;
            user.Enabled = true;
            user.Save();

            // A new account can be in the Users group. The shares do not need it.
            using GroupPrincipal? users = GroupPrincipal.FindByIdentity(
                context, IdentityType.Sid, new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Value);
            if (users is not null && users.Members.Contains(user))
            {
                users.Members.Remove(user);
                users.Save();
            }

            using (RegistryKey hidden = Registry.LocalMachine.CreateSubKey(HiddenAccountsKey))
            {
                hidden.SetValue(name, 0, RegistryValueKind.DWord);
            }

            return user.Sid;
        }
    }

    /// <summary>
    /// Finds the SID of a local account.
    /// </summary>
    /// <param name="name">The account name.</param>
    /// <returns>The SID, or null when the account does not exist.</returns>
    private static SecurityIdentifier? FindAccountSid(string name)
    {
        using var context = new PrincipalContext(ContextType.Machine);
        using UserPrincipal? user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, name);
        return user?.Sid;
    }

    /// <summary>
    /// Deletes the local account of a virtual machine and its sign-in screen entry. A missing account is not an error.
    /// </summary>
    /// <param name="name">The account name.</param>
    private static void DeleteAccount(string name)
    {
        using var context = new PrincipalContext(ContextType.Machine);
        using UserPrincipal? user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, name);
        user?.Delete();

        using RegistryKey? hidden = Registry.LocalMachine.OpenSubKey(HiddenAccountsKey, writable: true);
        hidden?.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <summary>
    /// Removes all SMB shares of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    private static void RemoveShares(Guid vmId)
    {
        string prefix = ShareNaming.SharePrefixFor(vmId);
        foreach (string name in NetShareInterop.EnumerateShareNames())
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                NetShareInterop.DeleteShare(name);
            }
        }
    }

    /// <summary>
    /// Removes the permissions of an account from folders. Missing folders are skipped.
    /// </summary>
    /// <param name="sid">The account.</param>
    /// <param name="paths">The folders.</param>
    private static void RemovePermissions(SecurityIdentifier sid, IEnumerable<string> paths)
    {
        foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var directory = new DirectoryInfo(path);
            if (!directory.Exists)
            {
                continue;
            }

            DirectorySecurity security = directory.GetAccessControl();
            security.PurgeAccessRules(sid);
            directory.SetAccessControl(security);
        }
    }
}
