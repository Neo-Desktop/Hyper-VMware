using System.Windows;
using System.Windows.Controls;
using HyperVmware.Conversion.Floppy;
using HyperVmware.Models.Settings;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.Views;
using Microsoft.Win32;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the VM > Removable Devices menu: insert or eject a disc image or a floppy disk,
/// connect or disconnect a network adapter, and open the USB devices window. This is the Media menu of
/// Virtual Machine Connection and the Removable Devices menu of VMware Workstation.
/// </summary>
public partial class MainWindow
{
    /// <summary>The menu header of the Removable Devices menu while it reads the settings.</summary>
    private const string RemovableLoadingText = "Reading the devices...";

    /// <summary>The file dialog values for an ISO file.</summary>
    private static readonly MediaFileKind IsoFile = new("Insert Disc Image", "the ISO file", "Disc images (*.iso)|*.iso|All files (*.*)|*.*", ".iso");

    /// <summary>The file dialog values for a floppy disk image of each format. The settings service converts it to a .vfd file.</summary>
    private static readonly MediaFileKind FloppyFile = new(
        "Insert Floppy Image", "the floppy disk image (.vfd, .img, .ima, .flp, .imz or .imd file)", FloppyImageFormat.DialogFilter, FloppyDriveSettings.Extension);

    /// <summary>The file dialog values for a new blank virtual floppy disk.</summary>
    private static readonly MediaFileKind NewFloppyFile = new(
        "Create Blank Floppy Image", "the new virtual floppy disk (.vfd) file", FloppyDriveSettings.NewDiskFilter, FloppyDriveSettings.Extension);

    /// <summary>
    /// Fills the Removable Devices menu with the DVD drives and the network adapters of the virtual machine.
    /// The menu reads the settings each time it opens, so that it shows the current media and switches.
    /// </summary>
    /// <param name="sender">The menu.</param>
    /// <param name="e">The event data.</param>
    private async void OnRemovableDevicesSubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu || e.OriginalSource != menu)
        {
            return;
        }

        menu.Items.Clear();
        menu.Items.Add(new MenuItem { Header = RemovableLoadingText, IsEnabled = false });
        AddUsbItem(menu);

        if (RemovableTarget(menu) is not { } target)
        {
            menu.Items.RemoveAt(0);
            return;
        }

        VmHardwareSettings settings;
        try
        {
            settings = await target.Service.GetSettingsAsync(target.Vm.Id);
        }
        catch (HyperVServiceException ex)
        {
            menu.Items[0] = new MenuItem { Header = ex.Message, IsEnabled = false };
            return;
        }

        menu.Items.Clear();
        foreach (DriveSettings drive in RemovableDevices.DvdDrives(settings))
        {
            menu.Items.Add(DvdMenu(target, settings, drive));
        }

        if (settings.Floppy is { } floppy)
        {
            menu.Items.Add(FloppyMenu(target, settings, floppy));
        }

        if (menu.Items.Count > 0 && settings.NetworkAdapters.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        foreach (NetworkAdapterSettings adapter in settings.NetworkAdapters)
        {
            menu.Items.Add(AdapterMenu(target, settings, adapter));
        }

        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        AddUsbItem(menu);
    }

    /// <summary>
    /// Adds the item that opens the USB devices window.
    /// </summary>
    /// <param name="menu">The Removable Devices menu.</param>
    private void AddUsbItem(MenuItem menu)
    {
        var usb = new MenuItem { Header = "_USB Devices..." };
        usb.Click += OnUsbDevicesClick;
        menu.Items.Add(usb);
    }

    /// <summary>
    /// Makes the submenu of one DVD drive: Insert Disc Image and Eject.
    /// </summary>
    /// <param name="target">The virtual machine and its settings service.</param>
    /// <param name="settings">The current settings.</param>
    /// <param name="drive">The DVD drive.</param>
    /// <returns>The submenu.</returns>
    private MenuItem DvdMenu(RemovableTargetInfo target, VmHardwareSettings settings, DriveSettings drive)
    {
        var menu = new MenuItem { Header = RemovableDevices.DriveText(settings, drive) };
        var insert = new MenuItem { Header = "_Insert Disc Image..." };
        insert.Click += async (_, _) =>
        {
            if (AskMediaPath(IsoFile, settings.HostIsLocal, drive.MediaPath, newFile: false) is { } path)
            {
                await ApplyRemovableAsync(target, settings, RemovableDevices.WithDvdMedia(settings, drive.Id, path));
            }
        };

        var eject = new MenuItem { Header = "_Eject", IsEnabled = drive.MediaPath.Length > 0 };
        eject.Click += async (_, _) =>
            await ApplyRemovableAsync(target, settings, RemovableDevices.WithDvdMedia(settings, drive.Id, string.Empty));

        menu.Items.Add(insert);
        menu.Items.Add(eject);
        return menu;
    }

    /// <summary>
    /// Makes the submenu of the floppy drive: Insert Floppy Image, Create Blank Floppy Image and Eject.
    /// </summary>
    /// <param name="target">The virtual machine and its settings service.</param>
    /// <param name="settings">The current settings.</param>
    /// <param name="drive">The floppy drive.</param>
    /// <returns>The submenu.</returns>
    private MenuItem FloppyMenu(RemovableTargetInfo target, VmHardwareSettings settings, FloppyDriveSettings drive)
    {
        var menu = new MenuItem { Header = RemovableDevices.FloppyText(drive) };
        var insert = new MenuItem { Header = "_Insert Floppy Image..." };
        insert.Click += async (_, _) =>
        {
            if (AskMediaPath(FloppyFile, settings.HostIsLocal, drive.MediaPath, newFile: false) is { } path)
            {
                await ApplyRemovableAsync(target, settings, RemovableDevices.WithFloppyMedia(settings, path));
            }
        };

        var create = new MenuItem { Header = "_Create Blank Floppy Image..." };
        create.Click += async (_, _) =>
        {
            if (AskMediaPath(NewFloppyFile, settings.HostIsLocal, string.Empty, newFile: true) is { } path)
            {
                await ApplyRemovableAsync(target, settings, RemovableDevices.WithFloppyMedia(settings, path, createNew: true));
            }
        };

        var eject = new MenuItem { Header = "_Eject", IsEnabled = drive.MediaPath.Length > 0 };
        eject.Click += async (_, _) =>
            await ApplyRemovableAsync(target, settings, RemovableDevices.WithFloppyMedia(settings, string.Empty));

        menu.Items.Add(insert);
        menu.Items.Add(create);
        menu.Items.Add(eject);
        return menu;
    }

    /// <summary>
    /// Makes the submenu of one network adapter: one item for each virtual switch, and Disconnect.
    /// </summary>
    /// <param name="target">The virtual machine and its settings service.</param>
    /// <param name="settings">The current settings.</param>
    /// <param name="adapter">The network adapter.</param>
    /// <returns>The submenu.</returns>
    private MenuItem AdapterMenu(RemovableTargetInfo target, VmHardwareSettings settings, NetworkAdapterSettings adapter)
    {
        var menu = new MenuItem { Header = RemovableDevices.AdapterText(adapter) };
        foreach (string name in settings.AvailableSwitches)
        {
            var item = new MenuItem
            {
                Header = $"Connect to {name}",
                IsChecked = string.Equals(name, adapter.SwitchName, StringComparison.OrdinalIgnoreCase),
            };
            item.Click += async (_, _) =>
                await ApplyRemovableAsync(target, settings, RemovableDevices.WithSwitch(settings, adapter.Id, name));
            menu.Items.Add(item);
        }

        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        var disconnect = new MenuItem { Header = "_Disconnect", IsEnabled = adapter.SwitchName.Length > 0 };
        disconnect.Click += async (_, _) =>
            await ApplyRemovableAsync(target, settings, RemovableDevices.WithSwitch(settings, adapter.Id, string.Empty));
        menu.Items.Add(disconnect);
        return menu;
    }

    /// <summary>
    /// Asks for the path of a media file (ISO or floppy disk). For this computer, the Windows file dialog opens.
    /// For a remote host, the user types the path on the host, because the file dialog shows only the files of this computer.
    /// </summary>
    /// <param name="kind">The title, the file type and the dialog filter.</param>
    /// <param name="hostIsLocal">True when the host is this computer.</param>
    /// <param name="current">The current path, or empty.</param>
    /// <param name="newFile">True to select a name for a new file. Then the save dialog opens.</param>
    /// <returns>The path, or null when the user cancels.</returns>
    private string? AskMediaPath(MediaFileKind kind, bool hostIsLocal, string current, bool newFile)
    {
        if (!hostIsLocal)
        {
            var prompt = new TextPromptDialog(kind.Title, $"Type the path of {kind.FileText} on the host:", current) { Owner = this };
            return prompt.ShowDialog() == true && !string.IsNullOrWhiteSpace(prompt.Text) ? prompt.Text.Trim() : null;
        }

        FileDialog dialog = newFile
            ? new SaveFileDialog { DefaultExt = kind.Extension, OverwritePrompt = false }
            : new OpenFileDialog { CheckFileExists = true };
        dialog.Title = kind.Title;
        dialog.Filter = kind.Filter;
        dialog.FileName = current;
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <summary>
    /// Gives the changed settings to the settings service, then refreshes the list. An error shows in a message box.
    /// </summary>
    /// <param name="target">The virtual machine and its settings service.</param>
    /// <param name="original">The settings that the menu read.</param>
    /// <param name="edited">The changed settings.</param>
    /// <returns>A task that completes when the change is done.</returns>
    private async Task ApplyRemovableAsync(RemovableTargetInfo target, VmHardwareSettings original, VmHardwareSettings edited)
    {
        try
        {
            await target.Service.ApplyAsync(original, edited);
        }
        catch (HyperVServiceException ex)
        {
            MessageBox.Show(this, ex.Message, "Removable Devices", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        await _viewModel.RefreshAsync(force: true);
    }

    /// <summary>
    /// Gives the virtual machine of the menu and the settings service of its host.
    /// </summary>
    /// <param name="menu">The Removable Devices menu.</param>
    /// <returns>The target, or null when no virtual machine is selected or its host has no settings support.</returns>
    private RemovableTargetInfo? RemovableTarget(MenuItem menu)
        => TargetVm(menu) is { } vm && VmSettingsServiceFactory.Create(vm.Host?.Service ?? _viewModel.Service) is { } service
            ? new RemovableTargetInfo(vm, service)
            : null;

    /// <summary>
    /// The virtual machine of the Removable Devices menu and the settings service of its host.
    /// </summary>
    /// <param name="Vm">The virtual machine.</param>
    /// <param name="Service">The settings service.</param>
    private sealed record RemovableTargetInfo(VmItemViewModel Vm, IVmSettingsService Service);

    /// <summary>
    /// The values that the file dialog or the path prompt needs for one type of media file.
    /// </summary>
    /// <param name="Title">The dialog title.</param>
    /// <param name="FileText">The name of the file type in the prompt, for example "the ISO file".</param>
    /// <param name="Filter">The file dialog filter.</param>
    /// <param name="Extension">The extension that the save dialog adds, for example ".vfd".</param>
    private sealed record MediaFileKind(string Title, string FileText, string Filter, string Extension);
}
