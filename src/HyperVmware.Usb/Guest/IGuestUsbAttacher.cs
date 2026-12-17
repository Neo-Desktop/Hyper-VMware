using System.Net;

namespace HyperVmware.Usb.Guest;

/// <summary>
/// The sign-in data for a guest account.
/// </summary>
/// <param name="UserName">The user name, for example "Administrator" or ".\User".</param>
/// <param name="Password">The password.</param>
public sealed record GuestCredential(string UserName, string Password)
{
    /// <summary>
    /// Hides the password, so that logs and debuggers do not show it.
    /// </summary>
    /// <returns>A text with the user name only.</returns>
    public override string ToString() => $"GuestCredential {{ UserName = {UserName} }}";
}

/// <summary>
/// The data for one attach in a guest.
/// </summary>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="Server">The address of this computer, as the guest sees it.</param>
/// <param name="BusId">The bus ID of the shared device.</param>
/// <param name="Credential">The guest account, or null when the attacher does not need one.</param>
public sealed record GuestAttachRequest(string VmId, IPAddress Server, string BusId, GuestCredential? Credential);

/// <summary>
/// Runs the USB/IP attach command in a guest, so that the user does not type it.
/// </summary>
public interface IGuestUsbAttacher
{
    /// <summary>The name of the method, for the user. For example "PowerShell Direct".</summary>
    string Name { get; }

    /// <summary>True when the attacher needs a guest account in <see cref="GuestAttachRequest.Credential"/>.</summary>
    bool NeedsCredential { get; }

    /// <summary>
    /// Gives true when the attacher can work for a guest.
    /// </summary>
    /// <param name="os">The guest operating system family.</param>
    /// <param name="hostIsLocal">True when the Hyper-V host is this computer.</param>
    /// <returns>True when <see cref="AttachAsync"/> can work.</returns>
    bool Supports(GuestOs os, bool hostIsLocal);

    /// <summary>
    /// Attaches a shared device in the guest.
    /// </summary>
    /// <param name="request">The attach data.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the guest command ends.</returns>
    /// <exception cref="UsbPassthroughException">The attach failed.</exception>
    Task AttachAsync(GuestAttachRequest request, CancellationToken cancellationToken = default);
}
