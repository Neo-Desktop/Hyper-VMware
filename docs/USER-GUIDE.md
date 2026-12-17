# Hyper-VMware User Guide

This guide is written in ASD-STE100 Simplified Technical English.

## 1. Requirements

- Windows 10, Windows 11 or Windows Server with the Hyper-V role.
- The .NET 8 SDK (to build) or the .NET 8 Desktop Runtime (to run a build).
- An account that is an administrator, or a member of the "Hyper-V Administrators" group.

To use the demo mode, Hyper-V is not necessary.

## 2. Build and start the application

1. Open a command prompt in the repository folder.
2. Type `dotnet build HyperVmware.sln`.
3. Type `dotnet run --project src/HyperVmware`.

The application connects to this computer when it starts.

### 2.1 Command line options

| Option | Function |
|---|---|
| `--demo` | Shows sample virtual machines. The application does not connect to Hyper-V. |
| `--host NAME` | Connects to the host NAME when the application starts. |

With `dotnet run`, put `--` before the options. Example: `dotnet run --project src/HyperVmware -- --demo`.

## 3. The main window

The main window has these parts:

| Part | Function |
|---|---|
| Menu bar | Gives the commands File, View, VM and Help. VM > Install Guest Additions puts the Guest Additions CD into the virtual machine. |
| Toolbar | Gives the power buttons, the library button and the refresh button. The power buttons are not available in this version. |
| Library | Shows the host and its virtual machines in a tree. A colored dot shows the power state. |
| Tabs | Shows the Home tab and one tab for each virtual machine that you open. |
| Status bar | Shows the connection, the time of the last update and the number of virtual machines. |

### 3.1 State colors

| Color | State |
|---|---|
| Green | Powered on. |
| Gray | Powered off. |
| Amber | Saved or paused. |
| Blue | The state changes (for example, starting or saving). |
| Red | The state is not known. |

## 4. Procedures

### 4.1 See all virtual machines

1. Click the Home tab.
2. Read the list under "Virtual Machines".

The list shows the name, state, generation, processors, memory, uptime, health and configuration version. The list refreshes automatically each 5 seconds.

### 4.2 Open a virtual machine

Do one of these steps:

- Click the virtual machine in the library.
- Double-click the virtual machine in the Home list.
- Select the virtual machine in the Home list and push Enter.

The application opens a tab for the virtual machine. The tab shows the devices, the description and the details.

### 4.3 Close a virtual machine tab

1. Click the X on the tab.

You cannot close the Home tab.

### 4.4 Find a virtual machine in the library

1. Type part of the name in the search box at the top of the library.

The library shows only the virtual machines with names that contain the text. The Home list does not change.

### 4.5 Connect to a remote host

1. Click File > Connect to Server. You can also click the "Connect to a Remote Server" tile on the Home tab.
2. Type the server name.
3. If the host needs other credentials, type the user name (for example `DOMAIN\user`) and the password.
4. Click Connect.

If the connection is good, the dialog closes and the application shows the virtual machines of the new host. If the connection fails, the dialog shows the error. The old connection stays.

### 4.6 Refresh the list

1. Push F5, or click the refresh button on the toolbar.

### 4.7 Show or hide the library

1. Push F9, or click View > Library.

### 4.8 Install the Guest Additions

1. Select the virtual machine, or open its tab.
2. Click VM > Install Guest Additions.
3. If the DVD drive contains a different disc, click Yes to replace it.
4. In the guest, run `setup.cmd` (Windows) or `sudo sh install.sh` (Linux, FreeBSD, Solaris) from the CD.

For the supported systems and the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).

## 5. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Hyper-V is not installed on ..." | The host does not have the WMI namespace `root\virtualization\v2`. | Install the Hyper-V role on the host, or connect to a different host. |
| "Access to Hyper-V on ... is denied." | Your account does not have Hyper-V permissions. | Start the application as administrator, or add your account to the "Hyper-V Administrators" group. Then sign out and sign in again. |
| "Cannot connect to Hyper-V on ..." | The network, the firewall or the credentials are not correct. | Make sure that the host is on. Make sure that the firewall lets WMI (DCOM) through. Make sure that the user name and password are correct. |

## 6. Limits of this version

- Power control (power on, suspend, power off, restart) is not available.
- Settings, snapshots and the virtual machine console are not available.
- The guest operating system name is not shown.
