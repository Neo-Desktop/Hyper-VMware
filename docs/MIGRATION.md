# Migrate Virtual Machines

This document is written in ASD-STE100 Simplified Technical English. It gives the details of the Migrate function. For the overview, see [USER-GUIDE.md](USER-GUIDE.md) section 4.23 and [ARCHITECTURE.md](ARCHITECTURE.md) section 18.

## 1. Function

The Migrate dialog moves a virtual machine to a different Hyper-V host, to a different folder on its host, or both. It is similar to the Migrate wizard of VMware vSphere (vMotion and Storage vMotion). Hyper-V does the move. The application uses the same WMI methods as the `Move-VM` and `Move-VMStorage` PowerShell commands.

The power state of the virtual machine sets how it moves:

| State | Mode | Result |
|---|---|---|
| Powered on or paused | Live migration | The virtual machine moves while it runs. The guest does not stop. |
| Suspended | Saved state | The saved state moves with the virtual machine. You can resume it on the new host. |
| Powered off | Offline | Only the configuration and the files move. |
| Starting, saving or other change | - | Migration is not available. Wait until the state change is complete. |

## 2. Migration types

| Type | Function | Destination |
|---|---|---|
| Change the host and the storage | Copies the virtual hard disks and the configuration to a folder on the new host. No shared storage is necessary (shared-nothing live migration). This is the default. | A host and a folder on that host |
| Change the host only | Moves only the running state and the configuration. The files stay where they are, so the new host must be able to open them, for example on an SMB share or a cluster shared volume. | A host |
| Change the storage only | Moves the files to a new folder. The virtual machine stays on its host. | A folder on the same host |

When the storage moves, the configuration, the snapshots and the smart paging file go to the destination folder. The virtual hard disks go to the "Virtual Hard Disks" subfolder. When two disks have the same file name, the second disk gets a number, for example `data (2).vhdx`.

## 3. Procedures

### 3.1 Migrate a virtual machine

1. Connect to the source host and to the destination host (File > Connect to Server). Both hosts must be connected.
2. Select the virtual machine. Click VM > Manage > Migrate. You can also right-click the virtual machine and click Manage > Migrate.
3. Select the migration type.
4. Select the destination host, and type the destination folder. The folder is a path on the host that gets the files, for example `D:\Hyper-V\Web01`.
5. Optional: Click Check Compatibility. The source host does a check of the move and does not change anything. The dialog shows the problems, for example a processor that is not compatible.
6. Click Migrate. The dialog shows the progress. To stop the move, click Stop. Hyper-V then keeps the virtual machine on the source host.

### 3.2 Drag a virtual machine to a different host

Drag the virtual machine from the library or the Home list, and drop it on the node of a different connected host. The Migrate dialog opens with that host selected.

### 3.3 Keep a copy of the disks

Select "Keep the virtual hard disks in the old location" to keep the source disks after the storage moves. Hyper-V then does not delete the old disks. You must delete them manually when you do not need them.

## 4. After the move

- The virtual machine keeps its GUID.
- The library of the new host gets the tags of the virtual machine. If the new host has a folder with the same path (for example "Lab / Web"), the virtual machine goes into that folder. If not, it goes to the top level.
- The library of the old host forgets the virtual machine. It is also removed from the start order of the teams on the old host. See [TEAMS.md](TEAMS.md).
- The lists of all hosts refresh.

## 5. Host requirements

| Requirement | Necessary for |
|---|---|
| Live migration is on, on both hosts (Edit > Hyper-V Settings > Live Migrations > Enable incoming and outgoing live migrations). The Migrate dialog shows when it is off and can turn it on. | A move to a different host |
| The two hosts are in the same domain, or in trusted domains. | A move to a different host |
| Kerberos authentication with constrained delegation from the source host to the destination host (services "Microsoft Virtual System Migration Service" and "cifs"). CredSSP works only from a session on the source host, and this application connects to the source host through WMI. | A move to a different host, when this application runs on a different computer than the source host |
| The two hosts have compatible processors, or the virtual machine has processor compatibility on (VM > Settings > Processors). | Live migration and saved-state migration |
| The destination host has the virtual switches that the virtual machine uses, with the same names. | A move to a different host |
| The destination host can open the files (shared storage). | "Change the host only" |
| Your account is a member of "Hyper-V Administrators" (or "Administrators") on both hosts. | All types |

## 6. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Live migration is off on ..." | The source host or the destination host does not accept migrations. | Click Turn On Live Migration in the Migrate dialog. It opens Hyper-V Settings for each host with live migration off. See [HOST-SETTINGS.md](HOST-SETTINGS.md#4-turn-on-live-migration-from-the-migrate-dialog). |
| "The destination host is the host of the virtual machine." | You selected the same host. | Select a different host, or select "Change the storage only". |
| A check or a move fails with "Access denied" or a Kerberos error | Constrained delegation is not set up. | Set up constrained delegation for the source host in Active Directory, or start the move from a session on the source host. |
| "Hyper-V cannot move the virtual machine with these settings." | The processor, the virtual switch or the configuration version is not compatible. | Turn on processor compatibility, make the virtual switch on the destination host, or update the configuration version. |

## 7. Limits

- The two hosts must both be connected in the library. The destination host name in the dialog is the name that you typed for the connection. The source host must be able to find the destination host with that name.
- The dialog does not move ISO images that are in a DVD drive. Eject them first, or make sure that the destination host can open them.
- Migration of a virtual machine in a failover cluster (cluster role) is not supported. Use Failover Cluster Manager for those virtual machines.
- The Browse button is available only when the destination folder is on this computer.
