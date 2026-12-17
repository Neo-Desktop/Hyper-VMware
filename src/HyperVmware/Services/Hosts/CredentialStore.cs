using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace HyperVmware.Services.Hosts;

/// <summary>
/// Keeps the passwords of remote hosts. The host list file does not hold passwords.
/// </summary>
public interface ICredentialStore
{
    /// <summary>
    /// Reads the saved password for a host and a user.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="userName">The user name.</param>
    /// <returns>The password, or null when no password is saved.</returns>
    string? Read(string host, string userName);

    /// <summary>
    /// Saves the password for a host and a user. It replaces a password that is saved for the same host.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password.</param>
    void Write(string host, string userName, string password);

    /// <summary>
    /// Deletes the saved password of a host. The method does nothing when no password is saved.
    /// </summary>
    /// <param name="host">The host name.</param>
    void Delete(string host);
}

/// <summary>
/// The common part of the credential stores: the name of the item for a host.
/// </summary>
public abstract class CredentialStoreBase : ICredentialStore
{
    /// <summary>The prefix of each item name.</summary>
    public const string TargetPrefix = "HyperVmware:";

    /// <summary>
    /// Gives the item name for a host. All the names of one host give the same item (see <see cref="HostConnection.Key"/>).
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The item name, for example "HyperVmware:server1".</returns>
    public static string TargetFor(string host) => TargetPrefix + HostConnection.KeyOf(host);

    /// <inheritdoc />
    public abstract string? Read(string host, string userName);

    /// <inheritdoc />
    public abstract void Write(string host, string userName, string password);

    /// <inheritdoc />
    public abstract void Delete(string host);
}

/// <summary>
/// Keeps the passwords in memory only. The demo mode and the tests use this store.
/// </summary>
public sealed class MemoryCredentialStore : CredentialStoreBase
{
    private readonly Dictionary<string, (string User, string Password)> _items = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public override string? Read(string host, string userName)
        => _items.TryGetValue(TargetFor(host), out var item) && item.User.Equals(userName, StringComparison.OrdinalIgnoreCase)
            ? item.Password
            : null;

    /// <inheritdoc />
    public override void Write(string host, string userName, string password) => _items[TargetFor(host)] = (userName, password);

    /// <inheritdoc />
    public override void Delete(string host) => _items.Remove(TargetFor(host));
}

/// <summary>
/// Keeps the passwords in the Windows Credential Manager, as generic credentials of the current user.
/// Windows encrypts them with the user's logon data. The user can see them in Control Panel, Credential Manager.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCredentialStore : CredentialStoreBase
{
    private const int CredTypeGeneric = 1;
    private const int CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    /// <inheritdoc />
    public override string? Read(string host, string userName)
    {
        if (!CredRead(TargetFor(host), CredTypeGeneric, 0, out IntPtr pointer))
        {
            return null;
        }

        try
        {
            var cred = Marshal.PtrToStructure<NativeCredential>(pointer);
            string? savedUser = Marshal.PtrToStringUni(cred.UserName);
            if (!string.Equals(savedUser, userName, StringComparison.OrdinalIgnoreCase) || cred.CredentialBlob == IntPtr.Zero)
            {
                return null;
            }

            return Marshal.PtrToStringUni(cred.CredentialBlob, (int)cred.CredentialBlobSize / 2);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    /// <inheritdoc />
    /// <exception cref="Win32Exception">Windows refused to save the credential.</exception>
    public override void Write(string host, string userName, string password)
    {
        byte[] blob = Encoding.Unicode.GetBytes(password);
        IntPtr blobPointer = Marshal.AllocHGlobal(blob.Length);
        IntPtr targetPointer = Marshal.StringToHGlobalUni(TargetFor(host));
        IntPtr userPointer = Marshal.StringToHGlobalUni(userName);
        try
        {
            Marshal.Copy(blob, 0, blobPointer, blob.Length);
            var cred = new NativeCredential
            {
                Type = CredTypeGeneric,
                TargetName = targetPointer,
                UserName = userPointer,
                CredentialBlob = blobPointer,
                CredentialBlobSize = (uint)blob.Length,
                Persist = CredPersistLocalMachine,
            };

            if (!CredWrite(ref cred, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        finally
        {
            // Clear the password bytes before the memory is released.
            Marshal.Copy(new byte[blob.Length], 0, blobPointer, blob.Length);
            Array.Clear(blob);
            Marshal.FreeHGlobal(blobPointer);
            Marshal.FreeHGlobal(targetPointer);
            Marshal.FreeHGlobal(userPointer);
        }
    }

    /// <inheritdoc />
    /// <exception cref="Win32Exception">Windows refused to delete the credential.</exception>
    public override void Delete(string host)
    {
        if (!CredDelete(TargetFor(host), CredTypeGeneric, 0))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound)
            {
                throw new Win32Exception(error);
            }
        }
    }

    /// <summary>The CREDENTIALW structure of advapi32.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    /// <summary>Reads a credential. Release the result with <see cref="CredFree"/>.</summary>
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    /// <summary>Writes a credential.</summary>
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref NativeCredential credential, int flags);

    /// <summary>Deletes a credential.</summary>
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, int type, int flags);

    /// <summary>Releases a buffer that <see cref="CredRead"/> gave.</summary>
    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);
}
