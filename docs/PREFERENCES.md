# Preferences, Notification Area Icon and Help Menu

This document tells how to use Edit > Preferences, the icon in the notification area and the Help menu. For the design, see [ARCHITECTURE.md](ARCHITECTURE.md#18-preferences-notification-area-icon-and-updates).

## 1. Open the preferences

Click Edit > Preferences, or push Ctrl+P. You can also right-click the notification area icon and click Preferences.

The dialog has three pages. Click OK to keep the changes. Click Cancel to discard them.

The application keeps the preferences in `%LOCALAPPDATA%\HyperVmware\preferences.json`. Demo mode (`--demo`) does not read or write this file.

## 2. Workspace page

| Setting | Function | Default |
|---|---|---|
| Default location for virtual machines | The parent folder for new virtual machines and clones on this computer. Leave it empty to use the default folder of Hyper-V. Remote hosts always use their own default folder. | Empty |
| Show tray icon | When the icon shows in the notification area: Always, When a virtual machine is powered on, or Never. | Always |
| Keep Hyper-VMware running in the background when the window closes | The close button hides the window in the notification area. It is not available when "Show tray icon" is Never. | On |
| Show a notification when a virtual machine changes its power state | Shows a notification when a virtual machine goes on, off, suspended or paused. Notifications show only while the window is hidden. | On |
| Write unexpected errors to a log file | Writes each unexpected error, with its stack trace, to `%LOCALAPPDATA%\HyperVmware\Logs\errors-YYYY-MM-DD.log`. The folder keeps the newest 10 files. | On in Debug builds. Off in other builds. |

The Clone wizard uses the folder of the last clone first. Then it uses the default location.

The application always catches unexpected errors, in all builds. An error on the UI thread shows a message, and the application continues to run. The message gives the path of the log file when the log is on. An error on a background thread stops the application, but the log gets the error first.

## 3. Hotkeys page

Select the modifier keys of the console hotkeys: Ctrl+Alt, Ctrl+Shift+Alt or Ctrl+Shift. To enter or exit full screen, push these keys and Enter. Push Esc to exit full screen.

Select Ctrl+Shift+Alt when a guest program needs Ctrl+Alt+Enter.

The page also shows all the keyboard shortcuts. Help > Keyboard Shortcuts shows the same list.

## 4. Updates page

| Setting | Function | Default |
|---|---|---|
| Check for product updates on startup | Looks for a newer version when the application starts. The check runs at most one time each day. | On |
| Update channel | Stable releases, or nightly builds and release candidates. | The channel of the running build |

Click Check Now to look for a newer version at once. When there is a newer version, click Download to get the zip file for this computer (x64 or ARM64) in your web browser. The application does not install the update. To install it, close Hyper-VMware, extract the zip file and start the new `HyperVmware.exe`. Your virtual machines and settings do not change.

The check reads the public release list of the project on GitHub. It sends no personal data. For the release types, see [RELEASES.md](RELEASES.md).

When the automatic check finds a newer version, the Software Updates dialog opens. Click Skip This Version to stop the automatic messages for that version. Help > Check for Updates always shows the newest version.

## 5. Notification area icon

The icon shows the number of virtual machines that are on. Click the icon to open the window. Right-click the icon for these commands:

| Command | Function |
|---|---|
| Open Hyper-VMware | Shows the main window. |
| (A powered-on virtual machine) | Shows the main window and opens the tab of the virtual machine. |
| Check for Updates | Opens the Software Updates dialog. |
| Preferences | Opens Edit > Preferences. |
| Exit | Closes Hyper-VMware. The virtual machines continue to run in Hyper-V. |

When the window is hidden, the icon always shows, so that you can open the window again.

To close the application when the background mode is on, use File > Exit or Exit on the icon menu.

## 6. Help menu

| Command | Function |
|---|---|
| Help Topics (F1) | Opens the user guide in your web browser. |
| Online Documentation | Opens the documentation folder of the project. |
| Keyboard Shortcuts | Shows all the keyboard shortcuts. |
| Check for Updates | Looks for a newer version. |
| Release Notes | Opens the Releases page of the project. |
| Report a Problem | Opens a new GitHub issue in your web browser. The issue contains the version and system data. You must write the problem and submit the issue. |
| Open Settings Folder | Opens `%LOCALAPPDATA%\HyperVmware` in File Explorer. This folder has the preferences, the saved hosts and the library. |
| About Hyper-VMware | Shows the version, the build type, the commit and the system data. Click Copy Details to copy them for a problem report. |
