namespace HyperVmware.ViewModels.Preferences;

/// <summary>
/// Opens a web address or a folder in the default program of Windows. The view models use it, so that tests can replace it.
/// </summary>
public interface IUrlLauncher
{
    /// <summary>
    /// Opens a web address in the default web browser, or a folder in File Explorer.
    /// </summary>
    /// <param name="target">The web address or the folder path.</param>
    void Open(string target);
}
