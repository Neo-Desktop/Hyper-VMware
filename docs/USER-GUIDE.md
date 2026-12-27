# Hyper-VMware User Guide

## 1. Requirements

- Windows 10, Windows 11 or Windows Server with the Hyper-V role.
- The .NET 8 SDK (to build) or the .NET 8 Desktop Runtime (to run a build).
- An account that is an administrator, or a member of the "Hyper-V Administrators" group.

To use the demo mode, Hyper-V is not necessary.

## 2. Build and start the application

1. Open a command prompt in the repository folder.
2. Type `dotnet build HyperVmware.sln`.
3. Type `dotnet run --project src/HyperVmware`.

When the application starts, it connects to all the hosts in the library at the same time. At the first start, the library has only this computer.

### 2.1 Command line options

| Option | Function |
|---|---|
| `--demo` | Shows sample virtual machines. The application does not connect to Hyper-V. |
| `--host NAME` | Adds the host NAME to the library, if it is not there, and connects to it. |
| `--no-elevate` | Runs the application with your usual rights. Without this option, the application asks for administrator rights at startup. |
| `--no-splash` | Does not show the splash screen at startup. |
| `--startup-trace` | Writes the time of each startup step to `startup-trace.log` in your temporary folder (`%TEMP%`). Use it to find a slow start. |

The application asks for administrator rights at each start, because Hyper-V needs them. If you do not agree to the Windows prompt, the application starts without administrator rights. Then only members of the "Hyper-V Administrators" group can manage virtual machines on this computer. With `--demo`, the application does not ask for administrator rights.

A splash screen shows while the application starts. It closes when the main window shows.

When the application already runs, a new start shows the window of the running application and does not show the prompt.

Windows does not let you drag files from File Explorer to an application that runs as administrator. To drag files to a virtual machine, start the application with `--no-elevate`, as a member of the "Hyper-V Administrators" group.

With `dotnet run`, put `--` before the options. Example: `dotnet run --project src/HyperVmware -- --demo`.

## 3. The main window

The main window has these parts:

| Part | Function |
|---|---|
| Menu bar | Gives the commands File, Edit, View, VM and Help. Edit > Preferences changes the default folder, the notification area icon, the hotkeys and the update check. VM > Install Guest Additions puts the Guest Additions CD into the virtual machine. VM > Shared Folders and Drag and Drop, VM > Copy Files to Guest and VM > Open Files from Guest are the file functions. |
| Toolbar | Gives the power buttons, the library button and the refresh button. The power buttons apply to the virtual machine of the open tab. On the Home tab, they apply to the selected virtual machine. See [4.22](#422-power-on-suspend-pause-or-power-off-a-virtual-machine). |
| Library | Shows each host with its folders and virtual machines in a tree, and a "Tags" node for each host that has tags. A colored dot shows the power state. |
| Tabs | Shows the Home tab and one tab for each virtual machine that you open. |
| Thumbnail bar | Shows a live picture of each powered-on virtual machine. Click a picture to open its tab. View > Thumbnail Bar shows or hides it. See [THUMBNAIL-BAR.md](THUMBNAIL-BAR.md). |
| Status bar | Shows the number of connected hosts, the time of the last update, the number of selected virtual machines and the number of virtual machines. |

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

The list shows the virtual machines of all connected hosts. It shows the name, host, state, generation (with the firmware type: BIOS for generation 1, UEFI for generation 2), processors, memory and uptime. The tab of each virtual machine shows the health and the configuration version. The list refreshes automatically each 5 seconds.

### 4.2 Open a virtual machine

Do one of these steps:

- Click the virtual machine in the library.
- Double-click the virtual machine in the Home list.
- Select the virtual machine in the Home list and push Enter.

The application opens a tab for the virtual machine. The tab shows the devices, the description and the details.

The first link on the tab shows the power action for the current state:

| State | Link |
|---|---|
| Powered on | Shut down this virtual machine |
| Suspended (saved) or paused | Resume this virtual machine |
| Powered off | Power on this virtual machine |

Click the link to do the action. See section 4.22.

### 4.3 See the screenshot of a suspended virtual machine

When a virtual machine is suspended (saved) or paused, the console area on its tab shows a screenshot of its desktop. The screenshot has a dark overlay and the state text.

The application keeps the screenshot as a file, so it stays after you close the application. When the virtual machine is powered off, the application deletes the screenshot.

The files are in `%LOCALAPPDATA%\HyperVmware\Screenshots`.

### 4.4 Use the live console

When a virtual machine is powered on, its tab shows the live console, as in VMware Workstation. Click in the console to use the keyboard and the mouse of the virtual machine.

The console bar has these controls:

| Control | Function |
|---|---|
| Summary | Shows the summary page. On the summary page, click "Show the console" to go back. |
| Ctrl+Alt+Del | Sends Ctrl+Alt+Del to the virtual machine. |
| Type clipboard | Types the text of the clipboard in the virtual machine, as keystrokes. |
| Basic session / Enhanced session | Switches the tab between a basic session and an enhanced session. |
| Real size / Fit to window | Shows the display at its real size, or stretches it to the tab. To select how it stretches, see [Stretch the guest display](CONSOLE.md#stretch-the-guest-display). |
| Full screen | Shows the console on the full screen. To go back, move the pointer to the center of the top edge and click "Exit full screen", or push Ctrl+Alt+Break. |
| Reconnect | Connects the console again. This control shows only when the console is disconnected. |
| State (right side) | Shows Connected, Connecting or Disconnected, with a colored dot. Hold the mouse on it to see the full status. |

The console uses the same connection as the Hyper-V Virtual Machine Connection tool (VMConnect). If the Remote Desktop control is not on the computer (for example, on Server Core), the console shows a picture of the display each second. This picture is read-only. Demo mode also uses this picture console.

The console bar also has these controls. For the details, see [Unity mode and multiple monitors](UNITY-AND-MONITORS.md).

| Control | Function |
|---|---|
| Multiple monitors | Shows the console in full screen on the monitors of the display layout. The guest gets one monitor for each host monitor. |
| Cycle button | Adds the next host monitor to the full screen. After all monitors, it goes back to one monitor. |
| Settings button | Opens the Display Layout dialog. Select the host monitors and the guest primary monitor. |
| Unity | Shows the programs of the guest as separate windows on the host desktop (Ctrl+Shift+U). |

Multiple monitors and Unity mode use an enhanced session. The guest must support enhanced sessions. Unity mode also needs the script `windows\enable-unity.ps1` of the Guest Additions in the guest.

The VM menu also has Enhanced Session, Console Session Settings (resolution and local resources such as drives, printers, sound and smart cards), Send Key (for example Ctrl+Alt+F1), Type Clipboard Text and Removable Devices (insert or eject a disc image or a floppy disk, connect or disconnect a network adapter). For the procedures, see [CONSOLE.md](CONSOLE.md).

### 4.5 Connect to a console from another computer

1. Select the virtual machine.
2. Click VM > Remote Console Access. You can also click "Connect from another computer" on the summary page.
3. To get clipboard and drive sharing, select "Enhanced session". The guest must support Enhanced Session Mode.
4. Click "Save .rdp File" and save the file.
5. Open the file on the other computer with Remote Desktop Connection (mstsc). FreeRDP with the `/vmconnect` option also works.

Sign in with an account that has Hyper-V permissions on the host. The host firewall must let TCP port 2179 through.

### 4.6 Close a virtual machine tab

1. Click the X on the tab, or click the tab with the middle mouse button.

You cannot close the Home tab.

### 4.7 Organize and find virtual machines in the library

The library has folders, tags and a search box. You can put virtual machines in folders, give them tags, and search by name, notes, tag, folder or power state. The Home list does not change when you search.

For the procedures, see [LIBRARY.md](LIBRARY.md).

### 4.8 Connect to a remote host

1. Click File > Connect to Server. You can also click the "Connect to a Remote Server" tile on the Home tab.
2. Type the server name.
3. If the host needs other credentials, type the user name (for example `DOMAIN\user`) and the password.
4. To connect automatically at the next start, select "Remember the password".
5. Click Connect.

If the connection is good, the dialog closes and the library shows the new host with its virtual machines. The other hosts stay connected. If the connection fails, the dialog shows the error and the library does not change.

To manage more than one host, do this procedure for each host. For the host menu, the error states and the saved data, see [REMOTE-HOSTS.md](REMOTE-HOSTS.md).

### 4.9 Refresh the list

1. Push F5, or click the refresh button on the toolbar.

The application reads all the hosts again. A host with an error tries to connect again immediately.

### 4.10 Show or hide the library

1. Push F9, or click View > Library.

### 4.11 Export or import a virtual machine

- To export, select a virtual machine, then click File > Export Virtual Machine.
- To import, click File > Import Virtual Machine, or the "Import a Virtual Machine" tile on the Home tab. The snapshots stay. When the host does not have a virtual switch of the virtual machine, select a different switch in the dialog.

For the procedures, the import types and the limits, see [EXPORT-IMPORT.md](EXPORT-IMPORT.md).

To import a VMware virtual machine (.vmx), an OVF or OVA package, or a VMware disk (.vmdk), click File > Import VMware or OVF Virtual Machine, or the "Import VMware or OVF" tile on the Home tab. See [VMWARE-IMPORT.md](VMWARE-IMPORT.md).

To export a virtual machine for VMware or VirtualBox, shut it down, then click File > Export to OVF. See [OVF-EXPORT.md](OVF-EXPORT.md).

### 4.12 Install the Guest Additions

1. Select the virtual machine, or open its tab.
2. Click VM > Install Guest Additions.
3. If the DVD drive contains a different disc, click Yes to replace it.
4. In the guest, run `setup.cmd` (Windows) or `sudo sh install.sh` (Linux, FreeBSD, Solaris) from the CD.

For the supported systems and the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).

### 4.13 Edit the virtual networks

1. Click Edit > Virtual Network Editor.

The editor can also give DHCP addresses on NAT and host-only networks, team physical adapters with Switch Embedded Teaming, change the switch extensions and change the MAC address range.

For the full procedures, see [NETWORK-EDITOR.md](NETWORK-EDITOR.md).

To connect virtual machines to a Fibre Channel SAN, click Edit > Virtual SAN Manager. See [VIRTUAL-SAN.md](VIRTUAL-SAN.md).

### 4.14 Change the settings of a virtual machine

1. Select the virtual machine.
2. Click VM > Settings, or push Ctrl+D.
3. On the Hardware tab or the Options tab, select an item and change its settings.
4. Click OK.

You can change memory, processors, hard disks (also shared disks and VHD Sets), physical disks, CD/DVD drives, the floppy drive, the key storage drive, network adapters (synthetic and legacy), SCSI controllers, serial ports, GPU partitions, assigned PCI devices, firmware, secure boot, TPM, integration services, snapshots, AutoProtect and the automatic start and stop actions. Some settings are read-only while the virtual machine is on. For all the settings, see [VM-SETTINGS.md](VM-SETTINGS.md).

### 4.15 Encrypt or shield a virtual machine

1. Shut down the virtual machine. It must be generation 2.
2. Click VM > Settings, then the Options tab, then Access Control.
3. Click Encrypt. To block the console and other host access too, select "Enable restrictions (shielded virtual machine)".
4. Click OK.

The library shows a lock on the icon of an encrypted virtual machine. The Home list and the Virtual Machine Details show the encryption state. For the details, see [VM-ENCRYPTION.md](VM-ENCRYPTION.md).

### 4.16 Connect to a console with VNC

1. Select the virtual machine.
2. Click VM > Remote Console Access.
3. Under VNC, select "Enable VNC access to this virtual machine", type a port and a password, then click Apply.
4. On the other computer, connect a VNC client to `<host>:<port>`.

For the full procedure and the limits, see [VNC.md](VNC.md).

### 4.17 Connect a USB device to a virtual machine

On the tab of the virtual machine, click **Connect USB devices...**. For the full procedure and the requirements, see [USB-PASSTHROUGH.md](USB-PASSTHROUGH.md).

### 4.18 Create a new virtual machine

1. Click **File > New Virtual Machine**, or push **Ctrl+N**.
2. Complete the pages of the wizard.

For the full procedure and Easy Install, see [NEW-VM-WIZARD.md](NEW-VM-WIZARD.md).

### 4.19 Share folders and copy files

You can share host folders with a virtual machine, drop files on its console or tab, and send files from the guest to the host. For the procedures, see [SHARING.md](SHARING.md).

### 4.20 Use snapshots

- To take a snapshot, select a virtual machine, then click VM > Snapshot > Take Snapshot.
- To go back to the last snapshot, click VM > Snapshot > Revert to Snapshot.
- To see the snapshot tree, and to go to, branch, delete, rename, clone or export snapshots, push Ctrl+M (VM > Snapshot > Snapshot Manager).
- To take snapshots automatically at an interval, turn on AutoProtect in VM > Settings > Options > AutoProtect.
- To revert or take a snapshot each time the virtual machine powers off, use "When powering off" in VM > Settings > Options > Snapshots.
- To see the processor, memory, disk and network use over time, click VM > Manage > Resource Metering. See [RESOURCE-METERING.md](RESOURCE-METERING.md).

For the procedures and the limits, see [SNAPSHOTS.md](SNAPSHOTS.md).

### 4.21 Clone a virtual machine

1. Select the virtual machine, then click VM > Manage > Clone. You can also click "Clone this virtual machine..." on its tab.
2. Select the clone source (the current state or a snapshot), the clone type (linked or full), the name and the location.
3. Click Finish.

A linked clone is fast and small, but it needs the source and its snapshot. A full clone is a complete copy. For the procedure, the rules for linked clones and the limits, see [CLONE.md](CLONE.md). To protect the source of linked clones, turn on VM > Manage > Template Mode. See [TEMPLATES.md](TEMPLATES.md).

### 4.22 Power on, suspend, pause or power off a virtual machine

Use the toolbar, the VM > Power menu, the Power submenu of the context menu or the power link on the virtual machine tab. The command applies to the virtual machine of the open tab. On the Home tab, it applies to the selected virtual machine. In the context menu, it applies to the virtual machine that you right-clicked.

| Command | Toolbar | Function | Available when the virtual machine is |
|---|---|---|---|
| Power On | Green play button | Starts the virtual machine. From the suspended or paused state, it resumes the virtual machine. | Powered off, suspended or paused |
| Shut Down Guest | - | Asks the guest operating system to shut down. The guest must have the shutdown integration service. | Powered on |
| Suspend | Orange pause button | Saves the state of the virtual machine to disk and stops it (Hyper-V: Save). | Powered on or paused |
| Pause (Ctrl+Shift+P) | - | Stops the processors of the virtual machine and keeps its memory in the host (Hyper-V: Pause). Use Power On to resume. | Powered on |
| Power Off | Red stop button | Stops the virtual machine immediately (Hyper-V: Turn Off). | Powered on or paused |
| Reset | Restart button | Restarts the virtual machine immediately (Hyper-V: Reset). | Powered on |

Power Off and Reset do not shut down the guest operating system. Unsaved data in the guest is lost. The application asks you to confirm these commands.

To power on or power off more than one virtual machine, select them with Ctrl+click or Shift+click first. See [MULTI-SELECT.md](MULTI-SELECT.md).

During a state change (for example "Starting" or "Saving"), the commands are not available. The list refreshes after each command.

### 4.23 Change the preferences and run in the background

Click Edit > Preferences (Ctrl+P). You can set the default folder for new virtual machines, the notification area icon, the hotkeys and the update check.

By default, the close button hides the window in the notification area. Click the icon to open the window again. To close the application, use File > Exit or Exit on the icon menu.

For the details and the Help menu, see [PREFERENCES.md](PREFERENCES.md).

### 4.24 Move a virtual machine to a different host or folder

1. Connect to the source host and to the destination host.
2. Select the virtual machine, then click VM > Manage > Migrate. You can also drag the virtual machine to the node of a different host in the library.
3. Select the migration type: change the host and the storage, change the host only, or change the storage only.
4. Select the destination host and type the destination folder. Click Check Compatibility to do a check first.
5. Click Migrate.

A running virtual machine moves while it runs (live migration). The library of the new host gets its tags and its folder. If live migration is off on a host, the dialog shows a note. Click Turn On Live Migration to turn it on. For the host requirements and the troubleshooting, see [MIGRATION.md](MIGRATION.md).

### 4.25 Power on or power off a group of virtual machines (teams)

- To power on or power off all the virtual machines of a folder, a host or a tag, right-click the node in the library and point to Power.
- To make a team, right-click a folder, then click Team Settings. A team starts its members in a start order, with a delay between two starts. It stops them in the opposite order.

For the procedures and the rules, see [TEAMS.md](TEAMS.md).

### 4.26 Select more than one virtual machine

In the Home list or in the library, use Ctrl+click to add or remove a virtual machine, and Shift+click to select a range. The power commands, Take Snapshot and Revert to Snapshot then act on all selected virtual machines. For the rules, see [MULTI-SELECT.md](MULTI-SELECT.md).

### 4.27 Rename or delete a virtual machine

- To rename a virtual machine, select it in the library or in the Home list and push F2. You can also use the context menu, VM > Manage > Rename, or the link on its tab.
- To delete a virtual machine and its disks, turn it off or suspend it, select it and push Delete. You can also use the context menu or VM > Manage > Delete from Disk. You cannot undo this operation. Disks that another virtual machine uses, for example the parent disk of a linked clone, are kept.
- To give a virtual machine the newest configuration version of its host, turn it off or suspend it, then click VM > Manage > Upgrade Configuration Version. You cannot undo this operation.

Right-click a virtual machine to see all its commands: Power, Snapshot, Capture Screen, Move to Folder, Edit Tags, Rename, Manage (Clone, Delete from Disk and Upgrade Configuration Version), Remote Console Access and Settings. For the details, see [MANAGE-VMS.md](MANAGE-VMS.md).

### 4.28 See the live performance and the IP addresses

When a virtual machine is powered on, its summary page shows CPU, memory, disk and network graphs for the last 2 minutes. The Home list also shows small CPU and memory graphs for each powered-on virtual machine. The "Virtual Machine Details" list shows the IP addresses and the operating system that the guest reports. The guest must have the data exchange integration service. For the details, see [PERFORMANCE.md](PERFORMANCE.md).

### 4.29 Save a picture of the guest screen

Click VM > Capture Screen, or the camera button on the console bar. Then type a file name and click Save. The application writes a PNG file at the display resolution of the guest. For the details, see [PERFORMANCE.md](PERFORMANCE.md).

### 4.30 Map, compact or convert a virtual disk

Click VM > Manage > Virtual Disk Utilities. You can mount a disk on the host to open its files, compact a disk to make its file smaller, and convert a disk to a different format (VHD or VHDX) or type (dynamically expanding or fixed size). You can also change the size of a disk, merge a differencing disk into its parent, and connect a parent that moved. The virtual machine must be off.

To open a disk file that no virtual machine uses, or to make a new disk, click Edit > Virtual Disk Utilities. For the procedures and the limits, see [DISK-UTILITIES.md](DISK-UTILITIES.md).

### 4.31 Change the Hyper-V settings of a host

1. Click Edit > Hyper-V Settings, or right-click a host node in the library and click Hyper-V Settings.
2. Select a setting in the list: Virtual Hard Disks, Virtual Machines, NUMA Spanning, Live Migrations, Storage Migrations or Enhanced Session Mode Policy.
3. Change the values, then click OK.

For each setting, see [HOST-SETTINGS.md](HOST-SETTINGS.md).

### 4.32 Use the dark theme

The application uses the same theme as Windows. To use the dark theme, open the Windows settings, go to Personalization > Colors and select Dark in "Choose your default app mode". The open windows change immediately. For the details, see [THEMES.md](THEMES.md).

### 4.33 Replicate a virtual machine to a second server (Hyper-V Replica)

Click Edit > Replica Server Settings on the server that keeps the copies, and enable it as a Replica server. Then select the virtual machine on the primary server and click VM > Manage > Replication to enable replication. The same dialog does test failover, planned failover, failover and reverse replication. For the procedures, see [REPLICATION.md](REPLICATION.md).

### 4.33 Control virtual machines from a script

Use `hvrun.exe`, which is next to `HyperVmware.exe`. It has the commands of VMware vmrun. For example, `hvrun start "Ubuntu Server"` powers on a virtual machine, and `hvrun snapshot "Ubuntu Server" "Before upgrade"` takes a snapshot. For all commands, see [HVRUN.md](HVRUN.md).

## 5. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Hyper-V is not installed on ..." | The host does not have the WMI namespace `root\virtualization\v2`. | Install the Hyper-V role on the host, or connect to a different host. |
| "Access to Hyper-V on ... is denied." | Your account does not have Hyper-V permissions. | Start the application as administrator, or add your account to the "Hyper-V Administrators" group. Then sign out and sign in again. |
| "... The next try is in ..." | A host that was connected is not available now. | The application tries again automatically. The wait doubles after each failure, to a maximum of 5 minutes. Push F5 to try immediately. |
| "Cannot connect to Hyper-V on ..." | The network, the firewall or the credentials are not correct. | Make sure that the host is on. Make sure that the firewall lets WMI (DCOM) through. Make sure that the user name and password are correct. |
| "Cannot connect to GitHub." or "GitHub refused the request ..." | The update check cannot read the release list. | Make sure that the computer is connected to the internet. GitHub accepts 60 requests each hour from one network without a sign-in. Try again later. |
| "The guest operating system does not answer shut down requests." | The shutdown integration service is off, or the guest does not have it. | Turn on the service in VM > Settings > Integration Services, or use Power Off. |

## 6. Limits of this version

- Import does not copy the ISO files of the DVD drives. See [EXPORT-IMPORT.md](EXPORT-IMPORT.md#31-limits-of-the-import).
