# Hyper-V Replica: design

This file tells how the Hyper-V Replica functions work, and which functions are not done yet. For the user procedures, see [REPLICATION.md](REPLICATION.md).

## 1. Parts

| Part | Folder | Contents |
|---|---|---|
| Status | `Models/VmReplication.cs` | `VmReplicationMode`, `VmReplicationState`, `VmReplicationHealth` (the WMI values) and `VmReplicationStatus`. `VirtualMachine.Replication` has the status. |
| Rules | `Models/Replication` | `ReplicationRules`: which operation each role and state permits (`ActionProblem`), and the checks of the settings, the initial copy and the Replica server settings. `ReplicationActionText` has the texts of the operations. Each check gives null or the text for the user. |
| Services | `Services/Replication` | `IReplicationService`, `ReplicationServiceBase`, `WmiReplicationService`, `DemoReplicationService` and `DemoReplicaWorld`. |
| WMI values | `Services/Replication/ReplicationWmiValues.cs` | The WMI property names and types of the records. It does not use WMI, so the unit tests check it on Linux. |
| Planned failover | `Services/Replication/PlannedFailover.cs` | The steps across two hosts. |
| View models | `ViewModels/Replication` | `ReplicationViewModel`, `ReplicationActionViewModel`, `ReplicaServerSettingsViewModel` and `AuthorizationEntryViewModel`. |
| Views | `Views/Replication` | `ReplicationDialog` and `ReplicaServerSettingsDialog`. |
| Tests | `tests/HyperVmware.Replication.Tests` | Rules, WMI values, demo service, planned failover and view models. They run on Linux and Windows. |

## 2. Class design

- `ReplicationServiceBase` does the checks for all hosts. It reads the replication data, applies `ReplicationRules.ActionProblem`, does the host work in an abstract "Core" method, and reads the data again. `ServiceGuard` changes unexpected errors to `HyperVServiceException`. Thus the WMI service and the demo service have only the host work.
- One method, `RunAsync(vmId, action)`, does all the operations without values. Only `EnableAsync` and `ReverseAsync` take settings. A new operation needs a `ReplicationAction` value, a rule, the texts and one case in each subclass.
- The dialogs use the same rules as the services. A button is disabled for the same reason that the service refuses the operation, and its tooltip shows that reason.
- `HostOperationsViewModelBase` runs one host operation at a time with progress, result, error and stop. The Replication dialogs and the Virtual Disk Utilities dialog use it. Before this change, the disk dialog had its own copy of this code.

## 3. WMI methods

All the classes are in `root\virtualization\v2`.

| Operation | WMI |
|---|---|
| Read the status | `Msvm_ComputerSystem`: `ReplicationMode`, `ReplicationState`, `ReplicationHealth`, `LastReplicationTime`. The VM list reads them in its existing query, so the summary page needs no extra query. |
| Read the settings | `Msvm_ReplicationSettingData WHERE VirtualSystemIdentifier = <GUID>`. The instance of an extended replication (InstanceID ends with `\1`) is ignored. |
| Enable | `Msvm_ReplicationService.CreateReplicationRelationship`, then `StartReplication` (InitialReplicationType 1, network; with a StartTime for a scheduled copy). `IncludedDisks` gets all the virtual hard disks. |
| Pause, resume, prepare planned failover | `Msvm_ComputerSystem.RequestReplicationStateChange` with RequestedState 7, 3 and 4. |
| Remove | `RemoveReplicationRelationship` |
| Test failover | `TestReplicaSystem` without a snapshot (latest recovery point). |
| Stop test failover | Find the test virtual machine (`ReplicationMode = 3`, name "[name] - Test"), turn it off, then `Msvm_VirtualSystemManagementService.DestroySystem`. |
| Failover | `InitiateFailover` without a snapshot. |
| Complete failover | `CommitFailover` |
| Cancel failover | `RevertFailover` |
| Reverse replication | `ReverseReplicationRelationship` with the settings of the virtual machine; the Replica server is the original primary server. |
| Replica server settings | `Msvm_ReplicationServiceSettingData` and `ModifyServiceSettings`. `AllowedAuthenticationType` is a bit field: 1 Kerberos, 2 certificate. |
| Authorization entries | `Msvm_ReplicationAuthorizationSettingData`, `AddAuthorizationEntry` and `RemoveAuthorizationEntry`. A changed entry is removed and added again. `*` permits all authenticated servers. |

Reference: [Hyper-V replication API](https://learn.microsoft.com/windows/win32/hyperv_v2/hyper-v-replication-api-reference).

CAUTION: The WMI service was written from the Microsoft documentation, and the demo service and the unit tests check the logic. Test the WMI service on two real hosts before a release.

## 4. Planned failover across two hosts

`PlannedFailover` gets the replication service of the primary server and, when the application is connected to the Replica server, the replication service and the power service of that server. `MainWindow.FindReplicaPeer` finds the connected host with `ReplicationRules.SameServer`, which accepts a short name for a full name ("hv-dr01" and "hv-dr01.contoso.lab").

1. Prepare the primary virtual machine (not again when it is prepared).
2. Fail over the Replica virtual machine. Hyper-V gives it the same GUID.
3. Reverse the replication to the original primary server (optional).
4. Start the virtual machine on the Replica server (optional).

If a step fails, the steps before it stay done. The error tells which step failed; the user continues in the Replication dialog of the host of that step.

## 5. Demo mode

`DemoReplicaWorld.Shared` keeps the replication data of all demo hosts by host key (the name without its domain, in lower case). It makes the Replica copies and the test virtual machines, and `DemoHyperVService` shows them in the VM list of their host. The copies have the same GUID as the primary virtual machine, as in Hyper-V. `DemoVmPowerService` gets the host, so that a power operation on a copy does not change the primary virtual machine.

## 6. Performance

The status needs no extra WMI query: `WmiHyperVService` reads three more properties from the `Msvm_ComputerSystem` objects that it already has, each 5 seconds. The dialogs read the replication data only when they open, after an operation, and on Refresh. No benchmark was added, because no new code runs in a loop.

## 7. Plan for the remaining functions

These functions are not done. They are in order of value.

| Function | WMI | Work |
|---|---|---|
| Change the settings of a replicating virtual machine | `ModifyReplicationSettings` | A `ChangeSettingsAsync` in the service, and the Enable fields in edit mode in the dialog. |
| Initial copy by export and import | `StartReplication` type 2, `ImportInitialReplica` on the Replica server | The service already writes the export (`InitialReplicationMethod.Export`). Add an Import Initial Copy operation with a folder prompt on the Replica virtual machine, then show the export option in the dialog. |
| Replication statistics | `GetReplicationStatisticsEx` | Average and maximum size, latency, errors and successful cycles in the status group, as "View Replication Health" in Hyper-V Manager. |
| Resynchronize | `Resynchronize` | An operation for the state "Resynchronization required", with a schedule. |
| Failover to an earlier recovery point | `InitiateFailover` and `TestReplicaSystem` with a `SnapshotSettingData` | A list of the recovery points (the Replica snapshots) in the failover confirmation. |
| Failover TCP/IP settings | `SetFailoverNetworkAdapterSettings`, `Msvm_FailoverNetworkAdapterSettingData` | A page in the VM settings dialog for the IP addresses on the Replica network. |
| Certificate picker | `GetSystemCertificates` | A list of the host certificates in place of the thumbprint text box. |
| Firewall rules | `root\StandardCimv2` `MSFT_NetFirewallRule` | A check box in the Replica Server Settings dialog that turns on the listener rule. |
| Extended replication | `CreateReplicationRelationship` on the Replica server, `RemoveReplicationRelationshipEx` | Enable on a Replica virtual machine to a third server. |
| Failover clusters | Hyper-V Replica Broker | Find the broker name and use it as the Replica server. |
