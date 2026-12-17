# USB Passthrough

This document is written in ASD-STE100 Simplified Technical English. For the design and the license analysis, see [USB-PASSTHROUGH-DESIGN.md](USB-PASSTHROUGH-DESIGN.md).

## 1. Summary

Hyper-V cannot pass a USB device of the host to a virtual machine. Hyper-VMware uses USB/IP to do this, as the "Removable Devices" menu of VMware Workstation does:

- On this computer, **usbipd-win** shares the USB device on TCP port 3240.
- In the guest, a **USB/IP client** attaches the shared device. The guest then sees a usual USB device.

The USB device must be on the computer that runs Hyper-VMware. The Hyper-V host can be this computer or a remote computer.

## 2. Requirements

| Where | Item | Install |
|---|---|---|
| This computer | usbipd-win 4.0 or later | `winget install --exact dorssel.usbipd-win` |
| Windows guest | usbip-win2 (Windows 10 1903 or later) | `winget install --exact vadimgrn.usbip-win2`, or the installer from <https://github.com/vadimgrn/usbip-win2/releases> |
| Linux guest | The `usbip` tool and the `vhci-hcd` kernel module | Ubuntu: `sudo apt install linux-tools-generic hwdata`. Fedora: `sudo dnf install usbip`. |
| Network | The guest can connect to this computer on TCP port 3240 | The usbipd-win installer adds the firewall rule "usbipd". |

## 3. Procedures

### 3.1 Open the Removable Devices window

Do one of these steps:

- On the tab of the virtual machine, click **Connect USB devices...**.
- Select the virtual machine, then click **VM > Removable Devices (USB)...**.

The window shows all USB devices of this computer and their state. The list refreshes each 3 seconds.

### 3.2 Connect a device to a Windows guest on this computer

1. Select the device.
2. Make sure that **Guest system** is "Windows".
3. Type the user name and the password of a guest administrator account.
4. Click **Connect (Disconnect from Host)**, or double-click the device.
5. Accept the User Account Control prompt.

Hyper-VMware shares the device and runs the attach command in the guest with PowerShell Direct. The state changes to "Connected to this virtual machine".

### 3.3 Connect a device to another guest

Use this procedure for a Linux guest, for a guest on a remote Hyper-V host, or when you do not type a guest account.

1. Select the device.
2. Select the **Guest system**.
3. Make sure that **Host address** is an address that the guest can reach. The window selects the best address automatically.
4. Click **Connect (Disconnect from Host)**. Accept the User Account Control prompt.
5. Hyper-VMware puts the guest command on the clipboard. Paste it in an administrator prompt (Windows) or a terminal (Linux) in the guest.

### 3.4 Disconnect a device

1. Select the device.
2. Click **Disconnect (Connect to Host)**.

The host uses the device again. The device stays shared, so that the next connection is faster.

### 3.5 Stop the share of a device

1. Select the device.
2. Click **Stop Sharing**.

### 3.6 Connect a device that the host does not release

Some devices, for example some keyboards and security keys, stay in use by Windows. Select **Force**, then connect the device again. The device then stays unavailable to the host until you stop its share.

## 4. Troubleshooting

| Problem | Cause and correction |
|---|---|
| The window shows "USB passthrough needs usbipd-win". | usbipd-win is not installed. Click **Copy install command**, run the command, then open the window again. |
| "The administrator permission was not given." | You cancelled the User Account Control prompt. Do the step again and accept the prompt. |
| "usbip-win2 is not installed in the guest." | Install usbip-win2 in the guest. |
| "The server shows no client yet." | The guest cannot reach this computer on TCP port 3240. Select another host address, or examine the firewall. |
| PowerShell Direct fails with "access denied". | Run Hyper-VMware as administrator, or add your account to the "Hyper-V Administrators" group. Make sure that the guest account is correct. |
| A device is "In use by" another address. | Another guest or computer uses the device. Disconnect it first. |
