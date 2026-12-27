# Console Sessions, Send Key and Removable Devices

This page tells you how to use the console features that come from Hyper-V Virtual Machine Connection (VMConnect) and VMware Workstation. For the design, see [CONSOLE-DETAILS.md](CONSOLE-DETAILS.md).

All commands apply to the virtual machine of the open tab. On the Home tab, they apply to the selected virtual machine.

## Read the console status and messages

The right side of the console bar shows the state of the console: Connected, Connecting or Disconnected. Hold the mouse on the state to see the full status, for example the session type.

Messages of the console show in boxes at the bottom-right corner of the console, as in VMware Workstation:

| Box | Example | Closes |
|---|---|---|
| Information (blue edge) | "12 characters were not typed." | After 8 seconds, or when you click its close button. |
| Warning (yellow edge) | "The console uses a basic session." | When you click its close button. |
| Error (red edge) | "Remote Desktop disconnect reason 2308." | When you click its close button, or when the console connects again. |

The console shows at most 3 boxes. The boxes show only while the application window is active.

When the window is narrow, the buttons of the console bar show only their icons. Hold the mouse on a button to see what it does.

## Use a basic or an enhanced session

The console of the tab has two session types:

| Session | Function | Requirements |
|---|---|---|
| Basic | Shows the virtual display. It works with each guest, also before the guest operating system starts. | None |
| Enhanced | Uses Remote Desktop in the guest. It gives the local resources of this computer to the guest and can use any resolution. | The guest must support enhanced sessions. You must sign in to the guest. |

To change the session type, click VM > Enhanced Session, or click the "Basic session" or "Enhanced session" button on the console bar. The application keeps the session type for each virtual machine.

If the enhanced session cannot connect, the console goes back to a basic session and shows a notice on the console bar.

## Change the resolution and the local resources

1. Click VM > Console Session Settings.
2. Select or clear "Use an enhanced session".
3. Under Display, select one of these options:
   - "Fit the resolution to the console". To change the guest resolution each time the window changes size, select "Autofit guest" (VMware: Autofit Guest).
   - "Use this resolution", then select a resolution.
4. Under Local resources, select the sound setting, the microphone, the Windows key setting and the items to share: clipboard, printers, smart cards and drives.
5. Click OK. If the console is connected, it connects again with the new settings.

Only the Windows key setting applies to a basic session. The other settings apply to enhanced sessions, full screen on more than one monitor and Unity mode. They also go into the .rdp file of VM > Remote Console Access.

Autofit Guest needs Windows 8.1, Windows Server 2012 R2 or a later guest.

## Stretch the guest display

A guest with a low resolution can fill the console, in the tab and in full screen. The guest resolution does not change.

Click View > Stretch Guest, then select a mode:

| Mode | Result |
|---|---|
| Keep Aspect Ratio Stretch (default) | The largest picture that keeps the shape of the guest display. Black bars fill the remaining area. |
| Free Stretch | The picture fills the full area. Its shape can change. |
| Real Size | One guest pixel uses one pixel of the monitor. |

The "Real size" or "Fit to window" button on the console bar changes between the real size and the last stretch mode. The application keeps the mode for each virtual machine.

Full screen on more than one monitor does not make the picture larger, because the guest uses the resolution of the monitors.

## Correct the mouse of an older guest

A guest with no integration services, for example Windows 2000, uses the emulated PS/2 mouse. In a basic session, the pointer of such a guest moves up when you move the mouse down. To correct it:

1. Click VM > Console Session Settings.
2. Select "Send the mouse through the emulated PS/2 mouse", then click OK.
3. Click in the console. The console captures the mouse and hides the pointer of this computer.
4. To release the mouse, push Ctrl+Alt, or switch to another window.

The status text on the console bar shows when the mouse is captured.

## Type the clipboard text in the guest

1. Copy text on this computer.
2. Click VM > Type Clipboard Text, or click "Type clipboard" on the console bar.

The application types the text as keystrokes. This works in each session type, also in a setup program or at a sign-in prompt, and does not need the Guest Additions.

The Hyper-V keyboard types only ASCII characters. Line breaks become Enter and tabs become Tab. Curly quotes, dashes and non-breaking spaces become their ASCII forms. The application does not type other characters, and tells you how many it did not type.

## Send a key combination

Click VM > Send Key, then click the combination. Use this for key combinations that this computer keeps for itself:

- Ctrl+Alt+F1 to Ctrl+Alt+F12 (Linux virtual terminals)
- Ctrl+Alt+Backspace
- Ctrl+Alt+Del
- Print Screen and Alt+Print Screen
- Windows Logo Key

## Insert a disc image or a floppy disk, or connect a network adapter

Click VM > Removable Devices. The menu shows the DVD drives, the floppy drive (generation 1 only) and the network adapters of the virtual machine, with the current disc image, floppy disk or switch.

| Item | Command | Function |
|---|---|---|
| CD/DVD | Insert Disc Image | Puts an ISO file in the drive. For a remote host, the dialog shows the files of the host. |
| CD/DVD | Eject | Removes the disc image. |
| Floppy | Insert Floppy Image | Puts a floppy disk image in the drive: .vfd, .img, .ima, .flp, .dsk, .imd, .imz or .gz. The application writes a .vfd copy of a file of another format. See [FLOPPY-IMAGES.md](FLOPPY-IMAGES.md). |
| Floppy | Create Blank Floppy Image | Makes a new blank 1.44 MB .vfd file on the host and puts it in the drive. Format the disk in the guest. The path must be a new file. |
| Floppy | Eject | Removes the floppy disk. |
| Network adapter | Connect to (switch) | Connects the adapter to the switch. |
| Network adapter | Disconnect | Disconnects the adapter from all switches. |
| USB Devices | - | Opens the USB devices window. See [USB-PASSTHROUGH.md](USB-PASSTHROUGH.md). |

These changes work while the virtual machine runs.

## Pause a virtual machine

Click VM > Power > Pause, or push Ctrl+Shift+P. The processors stop and the memory stays in the host. To resume, click Power On.
