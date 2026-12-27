# Console Sessions: Design Details

This page gives the design of the console features in [CONSOLE.md](CONSOLE.md).

## Session type

`RdpVmConsole` connects the tab with one of two endpoints from `RdpEndpoint.VmConnect`:

- Basic session: port 2179 of the host, with the virtual machine GUID as the pre-connection blob (PCB).
- Enhanced session: the same, with `;EnhancedMode=1` added to the PCB.

`VmDisplaySettings.EnhancedSession` keeps the session type of each virtual machine. The default is a basic session, because a basic session works with each guest. When an enhanced session in the tab disconnects with an error, the console connects a basic session and shows a notice. Full screen on more than one monitor always uses an enhanced session. When it ends, the console goes back to the session type of the tab.

`VmConsoleBase` owns the session settings (`SessionSettings`, `UseSessionSettings`, `ToggleEnhancedSessionCommand`). A subclass that supports enhanced sessions overrides `SupportsEnhancedSession` and `OnSessionSettingsChanged`. The picture console (`ThumbnailVmConsole`) does not support them, so the command is disabled for it.

## Status and message boxes

The console bar shows `VmConsoleBase.StateText` (one word) with a colored dot, and `StatusText` in its tooltip. The right-side items come first in the `DockPanel`, so that the buttons and not the state get less space. `WidthToVisibilityConverter` hides the button labels below 1150 pixels (secondary buttons) and 700 pixels (Summary, Ctrl+Alt+Del, Unity). Other text that can be cut off uses `TrimmedTextToolTip`, which shows the full text in a tooltip only when the text is cut off.

`ConsoleNoticeList` keeps the messages of a console: newest first, one box for each text, at most 3 boxes. Information boxes close after 8 seconds. A new `ErrorText` adds an error box when the console is disconnected and a warning box when it is connected. A new connection removes the error boxes. Type Clipboard Text and Send Key show their results in these boxes, not in a message box.

`ConsoleNoticeArea` shows the boxes in a `Popup`, because the Remote Desktop control is a child window that covers all WPF content in its area. The popup shows only while the main window is active and not minimized, and it moves with the window. The colors come from the palette brushes, so the boxes follow the light and dark themes.

## Local resources

`ConsoleResources` holds the resources of an enhanced session. Its defaults are the defaults of VMConnect: clipboard, printers and smart cards on; drives and microphone off; sound on this computer.

`RdpClientDriver.ConfigureResources` sets these properties of the Remote Desktop ActiveX control:

| Resource | Control property | .rdp file setting |
|---|---|---|
| Clipboard | `AdvancedSettings.RedirectClipboard` | `redirectclipboard` |
| Printers | `AdvancedSettings.RedirectPrinters` | `redirectprinters` |
| Smart cards | `AdvancedSettings.RedirectSmartCards` | `redirectsmartcards` |
| Drives | `AdvancedSettings.RedirectDrives` | `drivestoredirect` |
| Microphone | `AdvancedSettings.AudioCaptureRedirectionMode` | `audiocapturemode` |
| Sound | `SecuredSettings2.AudioRedirectionMode` | `audiomode` |
| Windows keys | `SecuredSettings2.KeyboardHookMode` | `keyboardhook` |

A basic session sets all redirection properties to off, because only the Remote Desktop server of the guest can use them. An older control that does not have an optional property skips it, and the session connects without it.

The same resources apply to full screen on more than one monitor, to Unity mode (`SeamlessSession.Resources`) and to the .rdp file (`RemoteConsoleFile.Build`).

## Resolution and Autofit Guest

`SessionResolution` holds a resolution of an enhanced session. The display control protocol (MS-RDPEDISP) accepts 200 to 8192 pixels, and the width must be an even number. `SessionResolution.Fit` applies these limits.

- With a fixed resolution, the control gets `DesktopWidth` and `DesktopHeight` before it connects.
- With "Fit the resolution to the console", the control gets the size of the console area.
- With Autofit Guest, each size change of the console area starts a 600 ms timer. When the timer ends, the console calls `UpdateSessionDisplaySettings` on the control. The timer gives one change for one drag of the window border.

A basic session cannot change the guest resolution: the guest sets it.

## Scale modes

`VmDisplaySettings.ScaleMode` keeps the `DisplayScaleMode` of each virtual machine. `DisplayScaling.Place` calculates the rectangle of the picture in the console area. It has no user interface code, so its tests run on each platform.

The Remote Desktop control has these limits, which were measured with version 10.0.26100:

| Behavior of the control | Solution |
|---|---|
| `SmartSizing` makes a picture smaller, but not larger than the guest resolution. | `RdpClientDriver.Configure` sets the extended property `EnableZoom` before the connection starts. |
| The picture always stretches to the full window of the control, and its shape changes. | `RdpConsoleSurface` gives the control a smaller window and shows black bars around it. |
| After a change of the guest resolution, the picture does not scale until the window of the control changes size. | On the event `OnRemoteDesktopSizeChange`, the console surface changes the height of the control by one pixel and then does its layout. |
| The full-screen window of the control has no option for the aspect ratio. | `ContainerHandledFullScreen` is on, and the console shows its own window, `RdpFullScreenForm`. |

`RdpFullScreenForm` moves the console surface from the tab to a window on the same monitor, and moves it back when it closes. The session stays connected. The control raises `OnRequestGoFullScreen` and `OnRequestLeaveFullScreen` for the commands of the application and for Ctrl+Alt+Break. The bar shows for 4 seconds, and then only when the pointer is at the top edge. Because the surface has the size of the monitor in full screen, Autofit Guest also applies there.

Full screen on more than one monitor continues to use the window of the control, because only that window can use the monitors of the session.

## PS/2 mouse input

A basic session sets `RelativeMouseMode` on the control. For a guest with only the emulated PS/2 mouse, the host gives the relative movements to the guest with the vertical direction reversed. Absolute mode does not help: such a guest then gets no mouse input.

When `VmDisplaySettings.HostMouseInput` is true, `HostMouseCapture` sends the mouse of a connected basic session through `Msvm_Ps2Mouse` instead:

- The basic session uses absolute mouse mode. A mouse event that reaches the control then does not move the guest pointer, so the guest never gets the reversed movement. The control can read the mouse with raw input, so a thread message filter cannot see the clicks.
- Low-level mouse and keyboard hooks run on their own thread with its own message loop. Windows skips a low-level hook that does not return in time and removes it after some time-outs, so the busy UI thread must not run them.
- A left click in the control or one of its child windows (`WindowFromPoint`) starts the capture when the console window is in front. The click does not go to the control. When another window is in front, the click goes on and brings the console window to the front, and the next mouse event starts the capture.
- During the capture, the hook stops each mouse event, so that the local pointer stays at the center of the console and the control gets no mouse input. The hook adds the movement (the hook position minus the current pointer position), the buttons and the wheel steps to a `RelativePointerQueue`.
- The queue joins movements that wait for the host into one event. A button change or a wheel step is always a separate event, so that no click is lost. One send at a time, on the thread pool, takes the queue to `IVmInputService.SendRelativePointerAsync`.
- `SetRelativePosition` takes signed bytes, and a positive vertical value moves the guest pointer up. The service divides a movement into steps of at most 127 pixels and negates the vertical value.
- Ctrl+Alt releases the capture. The capture also stops when another window comes to the front, when the session disconnects or changes to an enhanced session, and when the setting is cleared.

When the console enters or leaves full screen on one monitor, the capture stops and must start again with a click, because the console is then in another window.

## Keyboard input

Type Clipboard Text and Send Key use the Hyper-V keyboard device (`Msvm_Keyboard`) through `IVmInputService`, not the Remote Desktop control. Thus they work in each session type and before the guest operating system starts.

- `GuestKeyboardText.Plan` changes the text into steps in one pass. Printable ASCII characters go into `TypeText` steps of at most 256 characters. Line breaks (CR LF, CR or LF) become one `TypeKey` step with VK_RETURN, and tabs become VK_TAB. The service runs all steps in one background action, so that VNC input does not go between them.
- `GuestKeyCombo` gives set 1 scan codes for `TypeScancodes`. The keys are pushed in order and released in the opposite order. An extended key has the 0xE0 prefix on its push and on its release.

## Removable devices

`RemovableDevices` makes a changed copy of `VmHardwareSettings`. The menu gives the original and the copy to `IVmSettingsService.ApplyAsync`, as the settings dialog does. The service changes only the DVD media path, the floppy disk (`WithFloppyMedia`, which can also ask for a new blank .vfd file) or the switch connection, and Hyper-V accepts these changes while the virtual machine runs. Before the change, the service converts a floppy image of another format to a .vfd file (see [FLOPPY-IMAGES.md](FLOPPY-IMAGES.md)). The menu reads the settings each time it opens.

## Pause

`VmPowerAction.Pause` calls `Msvm_ComputerSystem.RequestStateChange` with RequestedState 9 (Paused). Power On resumes a paused virtual machine with RequestedState 2.

## Items not in this version

| Item | Reason |
|---|---|
| Zoom levels (25% to 200%) of VMConnect | The scale modes cover the usual cases. The `ZoomLevel` property of the control cannot be used together with `SmartSizing`. |
| Resize the guest in a basic session | The basic session has no display control channel. A later version can set the resolution of a generation 2 guest with `Msvm_SyntheticDisplayControllerSettingData`, but that needs a restart of the guest. |
| Selected drives and Plug and Play devices | The control needs the non-scriptable drive and device collections. USB devices use VM > Removable Devices > USB Devices. |
