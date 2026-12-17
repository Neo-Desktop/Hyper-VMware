using System.Net;
using System.Net.Sockets;

namespace HyperVmware.Sharing;

/// <summary>
/// The constants of Hyper-V sockets (AF_HYPERV). A Hyper-V socket connects a guest and its host
/// through the VMBus. It does not need a network adapter.
/// </summary>
/// <remarks>
/// Windows guests (Windows 10, Windows Server 2016 and later) connect with AF_HYPERV to
/// <see cref="ParentVmId"/> and <see cref="ServiceId"/>. Linux guests connect with AF_VSOCK to
/// CID 2 and port <see cref="LinuxVsockPort"/>. Hyper-V changes that port to <see cref="ServiceId"/>,
/// because the first part of the GUID is the port and the other parts are the vsock template.
/// </remarks>
public static class HvSocket
{
    /// <summary>The address family of Hyper-V sockets on Windows.</summary>
    public const AddressFamily AddressFamilyHyperV = (AddressFamily)34;

    /// <summary>The protocol of a Hyper-V stream socket (HV_PROTOCOL_RAW).</summary>
    public const ProtocolType ProtocolRaw = (ProtocolType)1;

    /// <summary>The vsock port of the Hyper-VMware agent service: 0x48564D57, the ASCII text "HVMW".</summary>
    public const uint LinuxVsockPort = 0x48564D57;

    /// <summary>The service GUID of the Hyper-VMware agent. It has the Linux vsock template, so Linux guests can connect.</summary>
    public static readonly Guid ServiceId = ServiceIdFromVsockPort(LinuxVsockPort);

    /// <summary>The VM ID that a listener binds to, to accept connections from all partitions (HV_GUID_WILDCARD).</summary>
    public static readonly Guid WildcardVmId = Guid.Empty;

    /// <summary>The VM ID that a guest connects to, to reach its host (HV_GUID_PARENT).</summary>
    public static readonly Guid ParentVmId = new("a42e7cda-d03f-480c-9cc2-a4de20abb878");

    /// <summary>The registry key of the host where each Hyper-V socket service must be registered.</summary>
    public const string RegistryKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization\GuestCommunicationServices";

    /// <summary>The display name of the service in the registry.</summary>
    public const string ServiceElementName = "Hyper-VMware Guest Agent";

    /// <summary>
    /// Gives the service GUID that Hyper-V uses for a Linux vsock port: the port in the first 32 bits,
    /// followed by the template 00000000-facb-11e6-bd58-64006a7986d3.
    /// </summary>
    /// <param name="port">The vsock port.</param>
    /// <returns>The service GUID.</returns>
    public static Guid ServiceIdFromVsockPort(uint port) =>
        new(unchecked((int)port), unchecked((short)0xfacb), 0x11e6, 0xbd, 0x58, 0x64, 0x00, 0x6a, 0x79, 0x86, 0xd3);
}

/// <summary>
/// The address of a Hyper-V socket (SOCKADDR_HV): a VM ID and a service ID.
/// </summary>
/// <remarks>
/// The layout is: the address family (2 bytes), a reserved field (2 bytes), the VM GUID (16 bytes) and
/// the service GUID (16 bytes). .NET uses <see cref="Serialize"/> for Bind and Connect, and
/// <see cref="Create"/> for the remote address of an accepted socket.
/// </remarks>
public sealed class HvSocketEndPoint : EndPoint
{
    /// <summary>The size of SOCKADDR_HV in bytes.</summary>
    public const int Size = 36;

    /// <summary>
    /// Makes an address.
    /// </summary>
    /// <param name="vmId">The VM GUID, or one of the special values in <see cref="HvSocket"/>.</param>
    /// <param name="serviceId">The service GUID.</param>
    public HvSocketEndPoint(Guid vmId, Guid serviceId)
    {
        VmId = vmId;
        ServiceId = serviceId;
    }

    /// <summary>The VM GUID. For an accepted socket, this identifies the guest that connected.</summary>
    public Guid VmId { get; }

    /// <summary>The service GUID.</summary>
    public Guid ServiceId { get; }

    /// <inheritdoc />
    public override AddressFamily AddressFamily => HvSocket.AddressFamilyHyperV;

    /// <inheritdoc />
    /// <remarks>Only Windows supports this address family, so this method works only on Windows.</remarks>
    public override SocketAddress Serialize()
    {
        Span<byte> bytes = stackalloc byte[Size];
        WriteTo(bytes);
        var address = new SocketAddress(AddressFamily, Size);
        for (int i = 2; i < Size; i++)
        {
            address[i] = bytes[i];
        }

        return address;
    }

    /// <summary>
    /// Writes the SOCKADDR_HV bytes: the family (little-endian), the reserved field, the VM GUID and the service GUID.
    /// </summary>
    /// <param name="destination">The destination, <see cref="Size"/> bytes or more.</param>
    internal void WriteTo(Span<byte> destination)
    {
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)AddressFamily);
        destination[2] = 0;
        destination[3] = 0;
        VmId.TryWriteBytes(destination.Slice(4, 16));
        ServiceId.TryWriteBytes(destination.Slice(20, 16));
    }

    /// <summary>
    /// Reads an address from SOCKADDR_HV bytes.
    /// </summary>
    /// <param name="source">The bytes, <see cref="Size"/> bytes or more.</param>
    /// <returns>The address.</returns>
    internal static HvSocketEndPoint ReadFrom(ReadOnlySpan<byte> source) =>
        new(new Guid(source.Slice(4, 16)), new Guid(source.Slice(20, 16)));

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The address is not a Hyper-V socket address.</exception>
    public override EndPoint Create(SocketAddress socketAddress)
    {
        if (socketAddress.Family != HvSocket.AddressFamilyHyperV || socketAddress.Size < Size)
        {
            throw new ArgumentException("The address is not a Hyper-V socket address.", nameof(socketAddress));
        }

        Span<byte> bytes = stackalloc byte[Size];
        for (int i = 0; i < Size; i++)
        {
            bytes[i] = socketAddress[i];
        }

        return ReadFrom(bytes);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) =>
        obj is HvSocketEndPoint other && other.VmId == VmId && other.ServiceId == ServiceId;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(VmId, ServiceId);

    /// <inheritdoc />
    public override string ToString() => $"hvsock://{VmId}/{ServiceId}";
}
