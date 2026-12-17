# USB Passthrough: Design

This document is written in ASD-STE100 Simplified Technical English. For the user procedures, see [USB-PASSTHROUGH.md](USB-PASSTHROUGH.md).

## 1. Selected method

Hyper-V has no USB passthrough. Discrete Device Assignment (DDA) can give a full PCIe USB controller to one virtual machine, but only on Windows Server, and the host then cannot use any device on that controller. Enhanced session mode (Remote Desktop) can redirect some device classes, but only to Windows guests and only through a Remote Desktop session.

Thus, Hyper-VMware uses USB/IP. USB/IP sends USB requests over TCP. It works with each guest that has a USB/IP client, and with each device class.

| Part | Program | Where | License | How Hyper-VMware uses it |
|---|---|---|---|---|
| Server | [usbipd-win](https://github.com/dorssel/usbipd-win) | This computer | GPL-3.0 | Starts `usbipd.exe` as a separate program. The user installs it. |
| Windows client | [usbip-win2](https://github.com/vadimgrn/usbip-win2) | Windows guest | BSD-2-Clause | Starts `usbip.exe` in the guest through PowerShell Direct, or gives the command to the user. |
| Linux client | `usbip` of the Linux kernel tools | Linux guest | GPL-2.0 | Gives the command to the user. |

## 2. License analysis

- Hyper-VMware does not include, link or change usbipd-win. It only starts `usbipd.exe` and reads its JSON output. The GPL-3.0 calls this "aggregation" of separate programs. Thus, the GPL-3.0 does not apply to Hyper-VMware.
- Hyper-VMware does not use the `Usbipd.Automation` library or the `Usbipd.Powershell` module, because they are GPL-3.0 too. `UsbipdStateParser` reads the JSON form without them.
- usbip-win2 has the BSD-2-Clause license. A later version can put it on the Guest Additions disc, with its copyright notice.
- Do not put usbipd-win in the Hyper-VMware release files. If a later version must install it, start the official installer (`winget install --exact dorssel.usbipd-win`).

## 3. Code

| Item | Function |
|---|---|
| `src/HyperVmware.Usb` | A `net8.0` library without WPF, so that the tests run on each operating system. |
| `IUsbHostService` | Share, stop the share, disconnect, list devices, read the server status. |
| `UsbHostServiceBase` | Abstract base class. It checks bus IDs, sorts the list and changes errors to `UsbPassthroughException`. |
| `UsbipdHostService` | Runs `usbipd --version`, `usbipd state`, `usbipd bind --busid X [--force]`, `usbipd unbind --busid X` and `usbipd detach --busid X`. The last three run elevated (User Account Control) when the application is not elevated. |
| `DemoUsbHostService` | Sample devices for `--demo`. |
| `UsbipdStateParser` | Reads `usbipd state` in one pass with `Utf8JsonReader`. Names are compared without case. Unknown properties are ignored. |
| `UsbGuestClient` | Abstract base class with one subclass for each guest family. It makes the attach and list commands. |
| `IGuestUsbAttacher` | Runs the attach in the guest. `PowerShellDirectAttacher` uses `Invoke-Command -VMId` (Windows guests, local host only). `DemoGuestAttacher` simulates the attach. |
| `HostAddressSelector` | Sorts the addresses of this computer. An address in the subnet of the guest comes first, then Hyper-V switch adapters, then IPv4. |
| `UsbPassthroughController` | The connect flow: share, attach in the guest or give the command, then read the state until the server shows a client. |
| `src/HyperVmware/Usb` | `UsbContext` (the services of the application) and `WmiGuestAddressSource` (guest addresses from `Msvm_GuestNetworkAdapterConfiguration`). |
| `ViewModels/Usb`, `Views/UsbDevicesDialog` | The Removable Devices window. |

## 4. Security

- The application puts bus IDs, IP addresses and the VM GUID in command lines and in the PowerShell script. It accepts a bus ID only in the form `bus-port` with numbers from 1 to 99, an IP address only as an `IPAddress`, and a VM ID only as a GUID. Thus, these values cannot change the commands.
- The guest password goes to PowerShell through the standard input. It is not in a command line, a file or a log. `GuestCredential.ToString` does not show it.
- `usbipd bind` makes the device available to each computer that can reach TCP port 3240 of this computer. The firewall rule of usbipd-win allows only local subnets. Stop the share of devices that you do not use.

## 5. Performance

The device list is small (normally fewer than 30 devices). The main cost is the start of `usbipd.exe` (approximately 50 to 150 ms), not the JSON parse. A synthetic test with 50 devices on .NET 8 gave these results:

| Parser | Time for each parse | Memory for each parse |
|---|---|---|
| `Utf8JsonReader`, pooled UTF-8 buffer, names compared as bytes (selected) | 21 µs | 12.8 KB |
| `JsonDocument` | 28 µs | 12.9 KB |

The window reads the list each 3 seconds only while it is open, and it does not read the list while an operation runs.

## 6. Limits and next steps

- The guest must reach this computer over the network. A guest on a private switch without a host adapter cannot use USB passthrough.
- PowerShell Direct works only for Windows guests on this computer. For other guests, the user runs the command in the guest.
- Hyper-VMware does not connect devices automatically when a virtual machine starts. A next step is a list of devices for each virtual machine and a guest agent (for example in the Guest Additions) that attaches them.
- Isochronous devices (webcams, audio) can work badly over USB/IP, because of the network latency.
