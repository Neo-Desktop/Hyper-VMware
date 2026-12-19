# Virtual SAN and Fibre Channel Adapters

A virtual machine can connect directly to a Fibre Channel storage area network (SAN). Hyper-V gives the virtual machine a virtual Fibre Channel adapter with its own world wide names (WWN). The SAN sees the virtual machine as a separate Fibre Channel initiator. VMware calls the same feature "NPIV".

For the design and the WMI objects, see [VIRTUAL-SAN-DETAILS.md](VIRTUAL-SAN-DETAILS.md).

## 1. Requirements

- One or more Fibre Channel host bus adapters (HBA) in the host, with a driver that supports virtual Fibre Channel.
- An HBA and a Fibre Channel switch with N_Port ID Virtualization (NPIV) turned on.
- Windows Server 2012 or later as the host. Client editions of Windows do not support virtual Fibre Channel.

When the host has no supported HBA, the Virtual SAN Manager shows no ports, and the settings dialog does not show "Fibre Channel Adapter" in the Add menu.

## 2. Make a virtual SAN

1. Click Edit > Virtual SAN Manager.
2. Click Add. Type a name for the SAN, for example "Fabric A".
3. Select the host ports that connect to the same physical fabric.
4. Optional: Type notes.
5. Click OK or Apply.

A port can be in only one virtual SAN. You can type a name only for a new SAN. To rename a SAN, remove it and add it again.

## 3. Change the world wide names of the host

The host gives a WWNN and two WWPNs from its range to each new virtual Fibre Channel adapter.

1. Click Edit > Virtual SAN Manager.
2. In World Wide Names, change the WWNN or the WWPN range.
3. Click OK.

Adapters that have names keep them. Use a different range on each host, so that two hosts do not give the same names.

## 4. Add a Fibre Channel adapter to a virtual machine

1. Shut down the virtual machine.
2. Open the settings and click Add... > Fibre Channel Adapter.
3. Select the virtual SAN.
4. The dialog puts new world wide names from the host range into set A and set B. To get different names, click Create Addresses. You can also type names.
5. Click OK or Apply.
6. On the SAN, zone and mask the storage for the WWPNs of set A and set B.

A virtual machine can have at most 4 Fibre Channel adapters. Hyper-V uses set A and set B in turn during a live migration, so that the virtual machine always has a path to the SAN. Thus, zone both sets.

## 5. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "The host has no Fibre Channel adapter that Hyper-V can use." | The host has no HBA, or its driver does not support virtual Fibre Channel. | Install a supported HBA and driver. |
| "..., not available to Hyper-V" next to a port | The port has no link to the fabric, or NPIV is off. | Connect the port and turn on NPIV on the HBA and the switch. |
| "A port can be in only one virtual SAN." | Two SANs use the same host port. | Remove the port from one SAN. |
| "The WWPN range of the host has no free names." | All names of the range are in use. | Make the range larger in the Virtual SAN Manager. |
| The virtual machine does not start after you add an adapter | The fabric did not accept the WWPN of the adapter. | Make sure that NPIV is on and that the switch accepts more N_Port IDs. |
