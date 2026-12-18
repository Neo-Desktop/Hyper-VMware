using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Power;

/// <summary>
/// Changes the power state of Hyper-V virtual machines through WMI (namespace root\virtualization\v2).
/// It uses Msvm_ComputerSystem.RequestStateChange for power on, suspend, pause, power off and reset,
/// and Msvm_ShutdownComponent.InitiateShutdown for a shut down of the guest. All the work runs on a background thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiVmPowerService : VmPowerServiceBase
{
    /// <summary>The RequestedState value of RequestStateChange that starts or resumes a virtual machine.</summary>
    private const ushort RequestRunning = 2;

    /// <summary>The RequestedState value of RequestStateChange that turns a virtual machine off.</summary>
    private const ushort RequestOff = 3;

    /// <summary>The RequestedState value of RequestStateChange that saves the state of a virtual machine.</summary>
    private const ushort RequestSaved = 6;

    /// <summary>The RequestedState value of RequestStateChange that pauses a virtual machine.</summary>
    private const ushort RequestPaused = 9;

    /// <summary>The RequestedState value of RequestStateChange that resets a virtual machine.</summary>
    private const ushort RequestReset = 11;

    private readonly HostConnection _connection;
    private readonly object _scopeLock = new();
    private ManagementScope? _scope;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmPowerService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task ChangeStateCoreAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            if (action == VmPowerAction.ShutDown)
            {
                ShutDown(scope, vmId, cancellationToken);
                return;
            }

            ushort requested = action switch
            {
                VmPowerAction.PowerOn => RequestRunning,
                VmPowerAction.Suspend => RequestSaved,
                VmPowerAction.Reset => RequestReset,
                VmPowerAction.Pause => RequestPaused,
                _ => RequestOff,
            };

            using ManagementObject system =
                WmiSession.First(scope, $"SELECT * FROM Msvm_ComputerSystem WHERE Name = '{vmId}'")
                ?? throw new HyperVServiceException("The virtual machine does not exist. Another user or program possibly deleted it.");

            WmiMethodRunner.Invoke(
                system,
                "RequestStateChange",
                new Dictionary<string, object?> { ["RequestedState"] = requested },
                Capitalize(VmPowerRules.Verb(action)),
                null,
                0,
                100,
                cancellationToken).Dispose();
        }, cancellationToken);

    /// <summary>
    /// Asks the guest operating system to shut down through the shutdown integration service.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The guest does not have the shutdown integration service, or the request failed.</exception>
    private static void ShutDown(ManagementScope scope, string vmId, CancellationToken cancellationToken)
    {
        using ManagementObject component =
            WmiSession.First(scope, $"SELECT * FROM Msvm_ShutdownComponent WHERE SystemName = '{vmId}'")
            ?? throw new HyperVServiceException(
                "The guest operating system does not answer shut down requests. Turn on the shutdown integration service, or use Power Off.");

        WmiMethodRunner.Invoke(
            component,
            "InitiateShutdown",
            new Dictionary<string, object?> { ["Force"] = false, ["Reason"] = "Shut down from Hyper-VMware" },
            "Shut down",
            null,
            0,
            100,
            cancellationToken).Dispose();
    }

    /// <summary>
    /// Makes the first letter of a text upper case.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with an upper case first letter.</returns>
    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>
    /// Connects to the virtualization namespace of the host one time and keeps the scope.
    /// </summary>
    /// <returns>The connected scope.</returns>
    private ManagementScope Scope()
    {
        lock (_scopeLock)
        {
            return _scope ??= WmiConnector.Connect(_connection, WmiConnector.VirtualizationNamespace);
        }
    }
}
