using System.Diagnostics;
using System.IO;
using HyperVmware.ViewModels.Preferences;

namespace HyperVmware.Views;

/// <summary>
/// Opens web addresses in the default web browser and folders in File Explorer.
/// </summary>
/// <remarks>
/// The launcher opens only https addresses and folders that exist, so that a bad value cannot start a program.
/// </remarks>
public sealed class ShellLauncher : IUrlLauncher
{
    /// <inheritdoc />
    public void Open(string target)
    {
        if (Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        else if (Directory.Exists(target))
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { target }, UseShellExecute = true });
        }
    }
}
