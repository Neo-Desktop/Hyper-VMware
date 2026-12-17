# Unity Mode and Multiple Monitors

This document is written in ASD-STE100 Simplified Technical English. It gives the details of two console functions:

- **Unity mode**: the programs of the guest show on the host desktop as separate windows, as in VMware Workstation Unity.
- **Multiple monitors**: the console uses more than one host monitor in full screen. The guest gets one monitor for each host monitor.

For the summary, see the [User Guide](USER-GUIDE.md) and the [Architecture](ARCHITECTURE.md).

## 1. Requirements

Both functions use an **enhanced session**. An enhanced session is Remote Desktop over VMBus to the Remote Desktop server of the guest. VMConnect.exe uses the same session when you select "Enhanced session".

| Item | Requirement |
|---|---|
| Host | "Allow enhanced session mode" is on in the Hyper-V settings of the host. |
| Guest | Windows 8.1, Windows Server 2012 R2 or later. The edition must have a Remote Desktop server: Pro, Enterprise, Education or Server. Home editions do not have one. |
| Guest service | The "Remote Desktop Services" service (TermService) is not disabled. |
| Guest user | You can sign in to the guest. A basic session shows the guest before sign-in. An enhanced session starts at the sign-in screen of Remote Desktop. |
| Unity only | The guest lets RemoteApp start programs that are not in its allow list. The script `guest-additions/windows/enable-unity.ps1` sets this permission. |

Linux guests: xrdp gives enhanced sessions to some distributions. Multiple monitors can work. Unity mode does not work, because xrdp does not support RemoteApp in a usable way.

## 2. Unity mode

### 2.1 Prepare the guest (one time)

1. In the guest, open the Guest Additions disc.
2. Right-click `windows\enable-unity.ps1` and click "Run with PowerShell" as administrator. You can also type this command in an administrator command prompt:
   `powershell -ExecutionPolicy Bypass -File D:\windows\enable-unity.ps1`
3. Read the result lines. Each line must show `[OK]`.

To remove the permission, run the script with `-Undo`.

### 2.2 Enter Unity mode

1. Sign out of the guest desktop. The guest has one session for each user. A RemoteApp session cannot use a desktop session that is open.
2. Open the tab of the virtual machine. The virtual machine must be on.
3. Do one of these steps:
   - Click **Unity** on the console bar.
   - Click **VM > Unity**.
   - Push **Ctrl+Shift+U**.
   - Click **Enter Unity** on the summary page.
4. Sign in to the guest when Remote Desktop asks for credentials.

The tab console closes. The **Unity bar** shows at the top of the screen. The guest taskbar and Start menu show on the host desktop. Each program that you start opens in its own window. The host taskbar shows each guest window.

### 2.3 The Unity bar

| Control | Function |
|---|---|
| Name | Shows the virtual machine. Drag the name to move the bar. |
| Start Menu | Starts a program of the guest: the guest taskbar and Start menu, Command Prompt, Windows PowerShell, Notepad and the programs that you started before. |
| Command box and Run | Starts a program from a guest path, for example `"%ProgramFiles%\App\app.exe" -x`. Push Enter or click Run. A path with spaces must be in double quotation marks. |
| Status | Shows "Starting Unity...", "Unity" or the last error. |
| Exit Unity | Ends Unity mode. Ctrl+Shift+U also ends Unity mode when the bar has the focus. |

The application keeps the last 8 programs for each virtual machine.

### 2.4 Exit Unity mode

Do one of these steps:

- Click **Exit Unity** on the Unity bar or on the tab.
- Push **Ctrl+Shift+U** in the main window.
- Click **VM > Unity** again.

The guest windows close on the host. The programs continue to run in the disconnected guest session. The tab console connects again and shows the guest desktop.

Unity mode also ends when you sign out in the guest, when the virtual machine stops, or when the connection fails.

## 3. Multiple monitors

### 3.1 Select the monitors

1. Click **VM > Display Layout**, or click the settings button on the console bar.
2. Select one option:
   - **Use all monitors**: the console uses each host monitor. The host primary monitor is the guest primary monitor.
   - **Use the selected monitors**: click a monitor to add it or to remove it. Right-click a monitor to make it the guest primary monitor.
3. Click **OK**.

The dialog shows a warning when the selected monitors do not touch. The guest desktop then has a gap between the monitors.

The application keeps the layout for each virtual machine.

### 3.2 Use full screen on the monitors

1. Click **Multiple monitors** on the console bar, or click **VM > Full Screen on Multiple Monitors**.

The console connects again with an enhanced session, in full screen, on the monitors of the layout. To go back, click the restore button on the connection bar at the top of the screen, or push Ctrl+Alt+Break. The console then connects again with a basic session in the tab.

When the layout has one monitor, this command is the same as **Full screen**.

### 3.3 Cycle multiple monitors

1. Click the cycle button on the console bar, or click **VM > Cycle Multiple Monitors**.

Each click adds one more monitor and shows the console in full screen on the new layout. The next monitor is the monitor that touches the current monitors and is nearest to them. After the layout with all monitors, the next click goes back to one monitor. This is the same as "Cycle multiple monitors" in VMware Workstation. The application keeps the new layout.

## 4. Design

### 4.1 Classes

| Class | Folder | Function |
|---|---|---|
| `DisplayRect`, `HostMonitor` | `Displays` | Monitor positions in physical desktop pixels. |
| `MonitorLayout` | `Displays` | An immutable list of monitor IDs. The first ID is the guest primary monitor. It reads and writes the Remote Desktop "SelectedMonitors" text, and it calculates the next cycle step. |
| `RdpEndpoint` | `Displays` | The address and protocol settings of a session: basic (`PCB = <vm id>`), enhanced (`PCB = <vm id>;EnhancedMode=1`) or guest network (port 3389). |
| `SeamlessProgram` | `Displays` | A guest program for RemoteApp, with the command-line parser. |
| `VmDisplaySettings`, `VmDisplaySettingsStore` | `Displays` | The layout and the recent programs of each virtual machine, in `%LOCALAPPDATA%\HyperVmware\Displays\<host>\<vm id>.json`. |
| `RdpClientDriver` | `Consoles` | Drives one Remote Desktop ActiveX control: properties, connect, disconnect, state, full-screen exit and RemoteApp start. The live console and the Unity session both use it. |
| `RdpVmConsole` | `Consoles` | The tab console. It uses a basic session, and an enhanced session for full screen on more than one monitor. |
| `SeamlessSession` | `Consoles` | The Unity session: an enhanced session with `RemoteProgramMode = true`. |
| `HostMonitors` | `Services` | Reads the host monitors with `EnumDisplayMonitors` and `GetMonitorInfo`. |
| `UnitySessionViewModel`, `UnityBar` | `ViewModels`, `Views` | The Unity bar. |
| `DisplayLayoutDialog` | `Views` | The monitor layout dialog. |

The classes in `Displays` do not use WPF or Windows functions. The project `tests/HyperVmware.Display.Tests` compiles them directly and tests them on Linux and Windows.

### 4.2 Unity mode

1. `MainViewModel.ToggleUnity` closes the tab console, because the guest has one session.
2. It makes a `SeamlessSession` through `IConsoleFactory.CreateUnity`, and shows the `UnityBar`. The bar holds the ActiveX control in a host of one pixel. The control must be in a window to exist. In RemoteApp mode it shows no desktop.
3. The session connects with `RemoteProgram.RemoteProgramMode = true`.
4. When the session connects, it calls `RemoteProgram.ServerStartProgram` with `%SystemRoot%\explorer.exe`. In a RemoteApp session with no shell, Explorer starts as the shell. Thus the guest taskbar and Start menu show on the host desktop. A RemoteApp session ends after a time-out when no program starts.
5. The Remote Desktop control makes a host window for each guest window (RAIL). The application does not draw these windows.
6. When the session ends, `SeamlessSession.Ended` occurs once. The bar closes, `MainViewModel` releases the session, and `UpdateConsoles` opens the tab console again.

### 4.3 Multiple monitors

1. `VmConsoleBase.MultiMonitorCommand` reads the host monitors and resolves the layout. A monitor that is not connected now is ignored.
2. When the layout has more than one monitor, `RdpVmConsole` disconnects and connects again with:
   - the enhanced endpoint,
   - `IMsRdpClientNonScriptable5.UseMultimon = true`,
   - the extended property `SelectedMonitors = "<ids>"`, primary first,
   - `FullScreen = true`.
3. `RdpClientDriver` reads `FullScreen` each 0.5 seconds. When it changes to false, the console connects again with a basic session.
4. If the enhanced session fails, the console connects again with a basic session and shows the cause in the status text.

Consoles that do not use Remote Desktop (the picture console) open one full-screen window over the bounding box of the monitors.

### 4.4 Monitor IDs

The ID of a monitor is its position in the order of `EnumDisplayMonitors`, from 0. The Remote Desktop property `SelectedMonitors` uses the IDs that `mstsc /l` shows. On a typical computer the two orders are the same. Do a check on a computer with three or more monitors before a release.

## 5. Troubleshooting

| Problem | Cause | Remedy |
|---|---|---|
| Unity ends at once with a disconnect reason. | Enhanced sessions are off on the host, or the guest has no Remote Desktop server. | Turn on "Allow enhanced session mode" in the Hyper-V settings. Use a Pro, Enterprise, Education or Server edition in the guest. |
| Unity shows the full guest desktop in one window, or no window. | The guest does not permit RemoteApp programs that are not in the allow list. | Run `windows\enable-unity.ps1` in the guest as administrator. |
| Unity connects, but no taskbar shows. | A desktop session of the same user is open in the guest. | Sign out of the guest desktop, then enter Unity mode again. |
| "Full screen on more than one monitor needs an enhanced session." | The enhanced session failed. | Do the remedies of the first row. |
| The guest monitors are in the wrong order. | The monitor IDs of the host changed (for example, after a monitor was connected). | Open **VM > Display Layout** and select the monitors again. |
