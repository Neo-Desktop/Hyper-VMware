using System.Net.NetworkInformation;
using System.Text;
using HyperVmware.Displays;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// Makes a Remote Desktop (.rdp) file that connects another computer to the console of a virtual machine.
/// The file uses the same protocol as VMConnect.exe: port 2179 of the host, with the virtual machine GUID as the PCB.
/// </summary>
public static class RemoteConsoleFile
{
    /// <summary>
    /// Gives the host name that another computer uses. For this computer, the name has the DNS domain when there is one.
    /// </summary>
    /// <param name="connection">The host connection.</param>
    /// <returns>The host name.</returns>
    public static string HostNameFor(HostConnection connection)
    {
        if (!connection.IsLocal)
        {
            return connection.Host;
        }

        string domain = IPGlobalProperties.GetIPGlobalProperties().DomainName;
        return string.IsNullOrEmpty(domain) ? Environment.MachineName : $"{Environment.MachineName}.{domain}";
    }

    /// <summary>
    /// Makes the text of the .rdp file.
    /// </summary>
    /// <param name="host">The host name or address.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="enhancedSession">True to ask for an enhanced session (clipboard, drives, any resolution).
    /// The guest must support Enhanced Session Mode.</param>
    /// <param name="resources">The local resources of an enhanced session, as the console uses them.
    /// Null for <see cref="ConsoleResources.Default"/>. A basic session writes only the Windows key setting.</param>
    /// <returns>The file text.</returns>
    public static string Build(string host, string vmId, bool enhancedSession, ConsoleResources? resources = null)
    {
        var text = new StringBuilder();
        text.AppendLine($"full address:s:{host}");
        text.AppendLine($"server port:i:{RdpVmConsole.ConsolePort}");
        text.AppendLine(enhancedSession ? $"pcb:s:{vmId}{RdpEndpoint.EnhancedModeSuffix}" : $"pcb:s:{vmId}");
        text.AppendLine("negotiate security layer:i:0");
        text.AppendLine("enablecredsspsupport:i:1");
        text.AppendLine("prompt for credentials:i:1");
        text.AppendLine("authentication level:i:0");
        text.AppendLine("screen mode id:i:1");
        text.AppendLine("smart sizing:i:1");
        ConsoleResources used = resources ?? ConsoleResources.Default;
        if (enhancedSession)
        {
            used.AppendRdpSettings(text);
        }
        else
        {
            text.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"keyboardhook:i:{(int)used.WindowsKeys}");
        }

        return text.ToString();
    }
}
