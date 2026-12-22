using HyperVmware.Services;
using HyperVmware.Services.HostFiles;
using HyperVmware.Services.Wmi;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that gives the files of a remote host to the Browse buttons.
/// </summary>
public partial class App
{
    /// <summary>
    /// Gives the files of a host for <see cref="HostFilePicker"/>. With --demo, a remote host has sample files.
    /// </summary>
    /// <param name="connection">The host, or null for this computer.</param>
    /// <returns>The files, or null for this computer, because the Windows dialogs show its files.</returns>
    public static RemoteFiles? CreateRemoteFiles(HostConnection? connection) =>
        connection is null || connection.IsLocal
            ? null
            : new RemoteFiles(IsDemo ? new DemoHostFileBrowser() : new WmiHostFileBrowser(connection), connection.DisplayName);
}
