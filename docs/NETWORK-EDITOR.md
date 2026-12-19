# Virtual Network Editor

The Virtual Network Editor shows and changes the Hyper-V virtual switches of the connected host. It has a layout like the VMware Workstation Virtual Network Editor.

## 1. Open the editor

1. Connect to a host.
2. Click Edit > Virtual Network Editor.

To change switches, your account must be an administrator on the host. Membership of the "Hyper-V Administrators" group is sufficient to change the switches, but it is not sufficient to change host addresses and NAT objects.

## 2. Network types

Hyper-V and VMware use different names for the network types. The editor shows the VMware name first.

| Editor type | VMware name | Hyper-V configuration |
|---|---|---|
| Bridged (External) | Bridged | An external switch on a physical network adapter. |
| NAT | NAT | An internal switch, a static address on the host adapter (the gateway), and a Windows NAT object (`MSFT_NetNat`) for the subnet. |
| Host-only (Internal) | Host-only | An internal switch. The host has a virtual adapter on the switch. |
| Private | LAN segment | A private switch. Only the virtual machines are on the switch. |

Windows makes the "Default Switch". Windows gives NAT and DHCP to this switch. You cannot change or remove it.

A bridged network can use Switch Embedded Teaming (SET): one switch on two or more physical adapters. See section 4.5.

## 3. The editor window

| Part | Function |
|---|---|
| Network list | Shows each switch: name, type, external connection, host connection, DHCP, subnet and status. The status is "New" or "Changed" until you apply the changes. |
| Add Network | Adds a new host-only switch with a free name. |
| MAC Address Range | Shows and changes the range of dynamic MAC addresses that the host gives to virtual network adapters. See section 4.7. |
| Remove Network | Removes the selected switch from the list. The host removes it when you apply the changes. |
| Network Information | Shows the settings of the selected switch. |
| Revert | Discards the changes that are not applied and reads the switches again. |
| OK | Applies the changes and closes the editor. |
| Apply | Applies the changes. The editor stays open. |
| Cancel | Closes the editor. If there are changes that are not applied, the editor asks before it closes. |

### 3.1 Network Information

| Setting | Function |
|---|---|
| Name | The switch name. The host adapter name is "vEthernet (name)". When you rename a switch, the editor also renames the host adapter. |
| Bridged to | The physical network adapter of an external switch. Two switches cannot use the same adapter. |
| Use Switch Embedded Teaming | Puts two to eight physical adapters on one external switch. Hyper-V accepts this setting only when it makes the switch. |
| Team members and Load balancing | The adapters of a SET switch and the method that spreads the traffic: Dynamic or Hyper-V Port. You can change them on an existing switch. |
| Use DHCP to give addresses to virtual machines | Turns on the Hyper-VMware DHCP service for a NAT or host-only network. "DHCP Settings" opens the address range, the leases, the reservations and the options. See section 4.6. |
| Extensions (Advanced) | The switch extensions that Hyper-V found: filter, capture and forwarding. Turn an extension on or off, and change the order. Only one forwarding extension can be on. |
| Allow the host to share this network adapter | Gives the host a virtual adapter on an external switch. For NAT and host-only, the host always has an adapter. For private, the host has no adapter. |
| NAT Settings | Opens the port forwarding rules. See section 4.3. |
| Host (gateway) IP and Subnet mask | The static IPv4 address of the host adapter. For NAT, this address is the gateway of the virtual machines and is necessary. For host-only, it is optional. |
| Host VLAN ID | Tags the traffic of the host adapter with a VLAN ID from 1 to 4094. The virtual machine adapters are not changed. |
| SR-IOV and Bandwidth mode | Hyper-V accepts these settings only when it makes the switch. Thus, they are available only for a new switch. |
| Notes | A text that Hyper-V keeps with the switch. |

Hyper-V has no DHCP service. Thus, Hyper-VMware installs its own small DHCP service on the host for the networks that use DHCP. The service is available only when the editor is connected to the local computer.

## 4. Procedures

### 4.1 Make a NAT network

1. Click Add Network.
2. Type a name.
3. Select NAT. The editor gives a free subnet, for example 192.168.100.1 with mask 255.255.255.0. You can change it.
4. Click Apply.

The host makes the switch, sets the gateway address on "vEthernet (name)" and makes the NAT object. In each virtual machine on the switch, set an address in the subnet, the gateway address and a DNS server.

### 4.2 Bridge a network to a physical adapter

1. Select a network, or add a network.
2. Select Bridged (External).
3. Select the physical adapter in "Bridged to".
4. Click Apply.

CAUTION: WHEN THE HOST MAKES OR CHANGES AN EXTERNAL SWITCH, THE NETWORK CONNECTION OF THE PHYSICAL ADAPTER STOPS FOR SOME SECONDS. IF YOU ARE CONNECTED TO A REMOTE HOST THROUGH THIS ADAPTER, YOU CAN LOSE THE CONNECTION.

### 4.3 Forward a host port to a virtual machine

1. Select a NAT network.
2. Click NAT Settings.
3. Click Add. Set the type (TCP or UDP), the host port, the virtual machine address and the virtual machine port.
4. Click OK.
5. Click Apply.

The virtual machine address must be in the NAT subnet. Two rules cannot use the same type and host port.

### 4.4 Remove a network

1. Select the network.
2. Click Remove Network.
3. Click Apply. The editor asks you to confirm.

The virtual machines on the switch lose their network connection. For a NAT network, the host also removes the NAT object and its rules.

### 4.5 Make a SET team

1. Click Add Network, then select Bridged (External).
2. Select "Use Switch Embedded Teaming".
3. Select two or more adapters in the team list. Select the load balancing method.
4. Click Apply.

To add or remove an adapter later, change the team list and click Apply. You cannot turn SET on or off on an existing switch.

### 4.6 Give addresses with DHCP

1. Select a NAT or host-only network that has a host IP address.
2. Select "Use DHCP to give addresses to virtual machines".
3. Optional: Click DHCP Settings. Change the address range, the lease times, the DNS servers, the reservations and the options.
4. Click Apply.

The editor writes the settings and starts the "Hyper-VMware DHCP Service". The Leases tab shows the addresses that the service gave.

### 4.7 Change the MAC address range

1. Click MAC Address Range.
2. Type the first and the last address, or click Default.
3. Click OK.

The first three bytes of the two addresses must be the same. The new range applies to adapters that get an address after the change.

## 5. Order of operations

When you click Apply, the editor first checks all the switches. If a check fails, the editor shows the problems and changes nothing. If all checks pass, the editor does the operations in this order:

1. Removes the switches that you removed.
2. Makes the new switches.
3. Changes the switches that changed. For each switch, the editor does only the necessary operations.

If an operation fails, the editor stops, shows the error, and reads the switches again. The list then shows the host as it is.

## 6. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Access to root\StandardCimv2 ... is denied." | Your account is not an administrator on the host. | Start the application as administrator. |
| "... the subnet ... overlaps ..." | Two switches with a host adapter use the same addresses. | Use a different subnet. |
| "The host adapter ... did not appear." | Hyper-V did not make the host adapter in 15 seconds. | Click Revert, then try again. |
| An error from MSFT_NetNat | Some Windows versions accept only one NAT object. | Remove the other NAT network, or use the same NAT network for all the virtual machines. |
| "The DHCP service runs only on this computer..." | The editor is connected to a remote host. | Connect to the host locally, or use static addresses. |
| A virtual machine gets no DHCP address | The service is stopped, or a firewall blocks UDP port 67. | Look at `%ProgramData%\Hyper-VMware\DHCP\service.log`. |

## 7. Design

The design, the DHCP service and the benchmarks are in [NETWORK-EDITOR-DETAILS.md](NETWORK-EDITOR-DETAILS.md).
