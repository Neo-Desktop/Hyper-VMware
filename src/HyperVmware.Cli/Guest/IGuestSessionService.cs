using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Guest;

/// <summary>
/// A program to run in a guest.
/// </summary>
/// <param name="Path">The full path of the program in the guest.</param>
/// <param name="Arguments">The arguments, one item for each argument, without quotes.</param>
/// <param name="Wait">True to wait until the program ends. False returns when the program has started.</param>
public sealed record GuestProgram(string Path, IReadOnlyList<string> Arguments, bool Wait = true);

/// <summary>
/// The result of a program that ran in a guest.
/// </summary>
/// <param name="ExitCode">The exit code. Zero when hvrun did not wait for the program.</param>
/// <param name="Output">The standard output text. Empty when hvrun did not wait.</param>
/// <param name="Error">The standard error text. Empty when hvrun did not wait.</param>
public sealed record GuestProgramResult(int ExitCode, string Output, string Error);

/// <summary>
/// Signs in to a guest with a guest account, to run programs and to read files.
/// </summary>
public interface IGuestSessionService
{
    /// <summary>
    /// Runs a program in the guest.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="credential">The guest account.</param>
    /// <param name="program">The program.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result of the program.</returns>
    /// <exception cref="Services.HyperVServiceException">The sign-in failed or the program did not start.</exception>
    Task<GuestProgramResult> RunProgramAsync(
        string vmId, GuestCredential credential, GuestProgram program, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies one file from the guest to this computer. An existing file is replaced.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="credential">The guest account.</param>
    /// <param name="guestPath">The full path of the file in the guest.</param>
    /// <param name="hostPath">The full path of the new file on this computer.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the file is copied.</returns>
    /// <exception cref="Services.HyperVServiceException">The sign-in or the copy failed.</exception>
    Task CopyFromGuestAsync(
        string vmId, GuestCredential credential, string guestPath, string hostPath, CancellationToken cancellationToken = default);
}
