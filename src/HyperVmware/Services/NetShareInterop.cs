using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace HyperVmware.Services;

/// <summary>
/// Makes and removes SMB shares with the Windows network management functions (netapi32).
/// The caller must be an administrator.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class NetShareInterop
{
    /// <summary>The share permission mask for "Read".</summary>
    public const int ReadAccess = 0x1200A9;

    /// <summary>The share permission mask for "Change".</summary>
    public const int ChangeAccess = 0x1301BF;

    private const uint DiskTree = 0;
    private const int NerrSuccess = 0;
    private const int NerrNetNameNotFound = 2310;
    private const int MaxPreferredLength = -1;

    /// <summary>
    /// Gives the names of all shares of this computer.
    /// </summary>
    /// <returns>The share names.</returns>
    /// <exception cref="Win32Exception">The list cannot be read.</exception>
    public static IReadOnlyList<string> EnumerateShareNames()
    {
        int resume = 0;
        int result = NetShareEnum(null, 1, out IntPtr buffer, MaxPreferredLength, out int read, out _, ref resume);
        if (result != NerrSuccess)
        {
            throw new Win32Exception(result);
        }

        try
        {
            var names = new List<string>(read);
            int size = Marshal.SizeOf<ShareInfo1>();
            for (int i = 0; i < read; i++)
            {
                var info = Marshal.PtrToStructure<ShareInfo1>(buffer + (i * size));
                names.Add(info.NetName);
            }

            return names;
        }
        finally
        {
            NetApiBufferFree(buffer);
        }
    }

    /// <summary>
    /// Makes a disk share that only one account can use.
    /// </summary>
    /// <param name="name">The share name.</param>
    /// <param name="path">The folder.</param>
    /// <param name="remark">The description.</param>
    /// <param name="account">The account that gets access.</param>
    /// <param name="accessMask"><see cref="ReadAccess"/> or <see cref="ChangeAccess"/>.</param>
    /// <exception cref="Win32Exception">The share cannot be made.</exception>
    public static void AddShare(string name, string path, string remark, SecurityIdentifier account, int accessMask)
    {
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var dacl = new RawAcl(GenericAcl.AclRevision, 1);
        dacl.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, accessMask, account, false, null));
        var descriptor = new RawSecurityDescriptor(
            ControlFlags.DiscretionaryAclPresent | ControlFlags.SelfRelative, administrators, administrators, null, dacl);
        byte[] binary = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(binary, 0);

        GCHandle pin = GCHandle.Alloc(binary, GCHandleType.Pinned);
        try
        {
            var info = new ShareInfo502
            {
                NetName = name,
                Type = DiskTree,
                Remark = remark,
                MaxUses = uint.MaxValue,
                Path = path,
                SecurityDescriptor = pin.AddrOfPinnedObject(),
            };
            int result = NetShareAdd(null, 502, ref info, out _);
            if (result != NerrSuccess)
            {
                throw new Win32Exception(result, $"Cannot make the share {name}: {new Win32Exception(result).Message}");
            }
        }
        finally
        {
            pin.Free();
        }
    }

    /// <summary>
    /// Removes a share. A share that does not exist is not an error.
    /// </summary>
    /// <param name="name">The share name.</param>
    /// <exception cref="Win32Exception">The share cannot be removed.</exception>
    public static void DeleteShare(string name)
    {
        int result = NetShareDel(null, name, 0);
        if (result != NerrSuccess && result != NerrNetNameNotFound)
        {
            throw new Win32Exception(result, $"Cannot remove the share {name}: {new Win32Exception(result).Message}");
        }
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetShareEnum(string? serverName, int level, out IntPtr buffer, int preferredMaxLength, out int entriesRead, out int totalEntries, ref int resumeHandle);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetShareAdd(string? serverName, int level, ref ShareInfo502 buffer, out int parameterError);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetShareDel(string? serverName, string netName, int reserved);

    [DllImport("netapi32.dll")]
    private static extern int NetApiBufferFree(IntPtr buffer);

    /// <summary>SHARE_INFO_1: the name, type and remark of a share.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShareInfo1
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string NetName;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Remark;
    }

    /// <summary>SHARE_INFO_502: a share with its path and security descriptor.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShareInfo502
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string NetName;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Remark;
        public uint Permissions;
        public uint MaxUses;
        public uint CurrentUses;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Path;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Password;
        public uint Reserved;
        public IntPtr SecurityDescriptor;
    }
}
