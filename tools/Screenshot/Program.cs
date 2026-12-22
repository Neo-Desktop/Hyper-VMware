using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HyperVmware;
using HyperVmware.Conversion.Import;
using HyperVmware.Displays;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Models.Snapshots;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using HyperVmware.Performance;
using HyperVmware.Services;
using HyperVmware.Services.Disks;
using HyperVmware.Services.HostFiles;
using HyperVmware.Services.HostSettings;
using HyperVmware.Services.Migration;
using HyperVmware.Services.OvfExport;
using HyperVmware.Services.Performance;
using HyperVmware.Services.Power;
using HyperVmware.Services.Provisioning;
using HyperVmware.Services.Replication;
using HyperVmware.Services.Snapshots;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Updates;
using HyperVmware.Themes;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;
using HyperVmware.ViewModels.HostSettings;
using HyperVmware.ViewModels.Library;
using HyperVmware.ViewModels.Network;
using HyperVmware.ViewModels.NewVm;
using HyperVmware.ViewModels.Preferences;
using HyperVmware.ViewModels.Replication;
using HyperVmware.ViewModels.Settings;
using HyperVmware.ViewModels.Storage;
using HyperVmware.Views;
using HyperVmware.Views.Disks;
using HyperVmware.Views.NewVm;
using HyperVmware.Views.Preferences;
using HyperVmware.Views.Replication;
using HyperVmware.Views.Settings;

namespace Screenshot;

/// <summary>
/// Renders the main window in demo mode to PNG files. Used only to make screenshots.
/// </summary>
public static class Program
{
    /// <summary>
    /// Makes the window, opens tabs and writes the PNG files to the folder in the first argument.
    /// </summary>
    /// <param name="args">The output folder.</param>
    [STAThread]
    public static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "shots";
        Directory.CreateDirectory(outDir);

        var app = new App();
        app.InitializeComponent();

        // Without Application.Run there is no synchronization context, so "await" would continue on a pool thread
        // and change the bound collections there. Install the dispatcher context, as Application.Run does.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        // The settings dialogs must not read or write the AutoProtect and power off files of the user.
        VmSettingsServiceFactory.AutoProtectStore = new MemoryAutoProtectStore();
        VmSettingsServiceFactory.PowerOffStore = new HyperVmware.Services.MemoryVmStore<PowerOffSettings>();
        var vm = new MainViewModel(c => new DemoHyperVService(c), libraryStore: new MemoryLibraryStore());
        var window = new MainWindow(vm)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            Width = 1280,
            Height = 760,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        window.Show();
        Wait(vm.LoadHostsAsync());
        HostViewModel local = vm.Hosts[0];
        DemoLibrary.Seed(local.Library, local.VirtualMachines);
        Wait(vm.ConnectAsync(new HostConnection("hv-lab-02")));
        Wait(vm.LoadHostsAsync("offline-03"));
        vm.GoHomeCommand.Execute(null);
        Pump();

        // The Home list shows small CPU and memory graphs for the running virtual machines.
        foreach (VmItemViewModel running in vm.VirtualMachines.Where(v => v.IsRunning))
        {
            FillPerformance(running);
        }

        // The thumbnail bar gets the pictures of the powered-on virtual machines. Each refresh gets some of them.
        for (int i = 0; i < 4; i++)
        {
            Wait(window.RefreshThumbnailBarAsync());
        }

        vm.SelectedVm = vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu"));
        Pump();
        Render(window, Path.Combine(outDir, "home.png"));

        // A multiple selection: the Home list and the library tree mark the same virtual machines, and the status bar shows the count.
        vm.Selection.Replace(vm.VirtualMachines.Where(v => v.Host == local).Take(3));
        Pump();
        Render(window, Path.Combine(outDir, "home-multi-select.png"));
        vm.Selection.Clear();

        vm.OpenVmCommand.Execute(vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu")));
        VmItemViewModel domainController = vm.VirtualMachines.First(v => v.Name.StartsWith("Domain"));
        vm.OpenVmCommand.Execute(domainController);
        FillPerformance(domainController);
        Pump();
        Render(window, Path.Combine(outDir, "vm-tab.png"));

        // The console bar of a narrow window: the buttons show only their icons, and the state stays.
        window.Width = 980;
        Pump();
        Render(window, Path.Combine(outDir, "vm-tab-narrow.png"));
        window.Width = 1280;
        Pump();
        RenderConsoleNotices(outDir, string.Empty);

        vm.OpenVmCommand.Execute(vm.VirtualMachines.First(v => v.Name.StartsWith("Legacy")));
        Pump();
        Render(window, Path.Combine(outDir, "vm-tab-saved.png"));

        // The library with the tag group open, then a search.
        vm.GoHomeCommand.Execute(null);
        local.Library.TagGroup.IsExpanded = true;
        Pump();
        Render(window, Path.Combine(outDir, "library-tags.png"));

        vm.Library.SearchText = "tag:windows -is:off";
        Pump();
        Render(window, Path.Combine(outDir, "library-search.png"));
        vm.Library.SearchText = string.Empty;

        // Edit > Preferences, one file for each page, and the About box.
        string[] pageFiles = { "preferences-workspace.png", "preferences-hotkeys.png", "preferences-updates.png" };
        for (int page = 0; page < pageFiles.Length; page++)
        {
            RenderDialog(window, new PreferencesDialog(new PreferencesViewModel(App.Preferences, page)), Path.Combine(outDir, pageFiles[page]));
        }

        var build = BuildInfo.ForCurrentProcess(AppVersion.FromAssembly(typeof(App).Assembly));
        RenderDialog(window, new AboutDialog(build, new ShellLauncher()), Path.Combine(outDir, "about.png"));

        // The Migrate dialog for a running virtual machine, with a second host connected.
        // The demo hosts have live migration off, so the dialog offers to turn it on.
        VmItemViewModel ubuntu = vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu"));
        var migrate = new MigrateDialogViewModel(
            new DemoVmMigrationService(local.Connection, TimeSpan.Zero), ubuntu, local.Connection.DisplayName, new[] { "hv-lab-02" },
            liveMigrationSetup: new DemoLiveMigrationSetup());
        Wait(migrate.RefreshLiveMigrationAsync());
        RenderDialog(new MigrateDialog(migrate), Path.Combine(outDir, "migrate.png"));

        // The question after a power off that the application did not see.
        var target = new VmSnapshot("1", null, "Clean install", string.Empty, DateTime.Now.AddDays(-3));
        RenderDialog(new HyperVmware.Views.Snapshots.PowerOffDialog(new PowerOffQuestion("Windows 11 Lab", true, target)), Path.Combine(outDir, "power-off-question.png"));

        // The Hyper-V Settings dialog, as "Turn On Live Migration..." opens it, then on the Virtual Hard Disks page.
        var liveSettings = new HostSettingsDialogViewModel(
            new DemoHostSettingsService(local.Connection), HostSettingsPageKind.LiveMigrations, turnOnLiveMigration: true);
        RenderDialog(new HostSettingsDialog(liveSettings), Path.Combine(outDir, "host-settings-live-migration.png"));
        var hostSettings = new HostSettingsDialogViewModel(new DemoHostSettingsService(local.Connection));
        RenderDialog(new HostSettingsDialog(hostSettings), Path.Combine(outDir, "host-settings.png"));

        // The Team Settings dialog of the "Lab" team of the demo library.
        string lab = local.Library.Library.FindFolderByPath("Lab")!;
        var team = new TeamSettingsViewModel(
            "Lab", local.Library.Library.GetGroupMembers(lab, local.VirtualMachines), local.Library.Library.GetTeam(lab));
        RenderDialog(new TeamSettingsDialog(team), Path.Combine(outDir, "team-settings.png"));

        // The Import VMware or OVF dialog with the demo source.
        var import = new ForeignImportDialogViewModel(new DemoForeignVmImporter(TimeSpan.Zero)) { SourcePath = @"D:\VMware\Web Server 2022\Web Server 2022.vmx" };
        Wait(import.ReadAsync());
        var importDialog = new ForeignImportDialog(import)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowActivated = false,
        };
        importDialog.Show();
        Pump();
        Render(importDialog, Path.Combine(outDir, "import-vmware.png"));
        importDialog.Close();

        // The Export to OVF dialog of a demo virtual machine that is off.
        VmItemViewModel exportVm = local.VirtualMachines.First(v => v.State == VmState.Off);
        IVmSettingsService exportSettings = VmSettingsServiceFactory.Create(new DemoHyperVService())!;
        var export = new OvfExportDialogViewModel(
            new DemoOvfExporter(TimeSpan.Zero),
            async token => ExportMachineMapper.Map(await exportSettings.GetSettingsAsync(exportVm.Id, token), new HostFileMap()),
            exportVm.Name);
        RenderDialog(new OvfExportDialog(export), export.ReadAsync, Path.Combine(outDir, "export-ovf.png"));

        RenderDiskUtilities(local, outDir, string.Empty);
        RenderPassthroughSettings(outDir, string.Empty);
        RenderNewVmWizard(outDir);
        RenderSnapshotSettings(outDir);
        RenderHostFileDialog(outDir);
        RenderReplication(outDir, local);
        RenderNetworkEditor(outDir);
        RenderVirtualSanManager(outDir);

        // The same views in the dark theme. The open window changes its colors at once, as it does when the Windows theme changes.
        new ThemeManager(app).Apply(AppTheme.Dark);
        vm.GoHomeCommand.Execute(null);
        vm.SelectedVm = vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu"));
        Pump();
        Render(window, Path.Combine(outDir, "home-dark.png"));

        // The library tree selects the virtual machine of the open tab, so the picture shows the selection colors of a tree item.
        vm.OpenVmCommand.Execute(domainController);
        SelectInLibrary(window, domainController);
        Pump();
        Render(window, Path.Combine(outDir, "vm-tab-dark.png"));
        RenderConsoleNotices(outDir, "-dark");

        RenderDialog(window, new PreferencesDialog(new PreferencesViewModel(App.Preferences, 0)), Path.Combine(outDir, "preferences-workspace-dark.png"));
        RenderDiskUtilities(local, outDir, "-dark");
        RenderPassthroughSettings(outDir, "-dark");
        window.Close();
    }

    /// <summary>
    /// Renders the message boxes of the console (information, warning and error) to a PNG file. The console shows them
    /// in a popup, which a window picture does not have, so this method puts the panel in a window of its own.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    /// <param name="suffix">The text after the file name, for example "-dark".</param>
    private static void RenderConsoleNotices(string outDir, string suffix)
    {
        var notices = new ConsoleNoticeList();
        DateTime now = DateTime.UtcNow;
        notices.Show("Cannot type the text in \"Domain Controller\". The host did not accept the keys.", NoticeSeverity.Error, now);
        notices.Show(
            "The enhanced session is not available, so the console uses a basic session. Make sure that the guest supports enhanced sessions and that a user can sign in.",
            NoticeSeverity.Warning,
            now);
        notices.Show("12 characters were not typed. The guest keyboard types only ASCII characters.", NoticeSeverity.Info, now);

        var window = new Window
        {
            Content = new Border
            {
                Background = (Brush)Application.Current.FindResource("ConsoleBrush"),
                Padding = new Thickness(12, 6, 12, 12),
                Child = new ConsoleNoticePanel { Notices = notices },
            },
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
        };
        RenderDialog(window, Path.Combine(outDir, $"console-notices{suffix}.png"));
    }

    /// <summary>
    /// Opens the Virtual Disk Utilities dialog for a demo virtual machine that is off, and writes a PNG file.
    /// </summary>
    /// <param name="local">The local demo host.</param>
    /// <param name="outDir">The output folder.</param>
    /// <param name="suffix">The text after the file name, for example "-dark".</param>
    private static void RenderDiskUtilities(HostViewModel local, string outDir, string suffix)
    {
        VmItemViewModel off = local.VirtualMachines.First(v => v.State == VmState.Off);
        var service = new DemoVirtualDiskService(TimeSpan.Zero);
        var disks = new DiskUtilitiesViewModel(
            service, new MessageBoxPrompt(() => null), new DiskOwner(VmSettingsServiceFactory.Create(local.Service)!, off.Id, off.Name, off.State));
        var dialog = new DiskUtilitiesDialog(disks)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        dialog.Show();
        Pump();
        Wait(disks.LoadAsync());
        Pump();
        Render(dialog, Path.Combine(outDir, $"disk-utilities{suffix}.png"));
        dialog.Close();

        // The dialog of a host with a differencing disk. The window is tall, so that the picture shows all the operations.
        var hostDisks = new DiskUtilitiesViewModel(service, new MessageBoxPrompt(() => null), local.DisplayName);
        RenderDialog(
            new DiskUtilitiesDialog(hostDisks) { Height = 1120 },
            () => hostDisks.OpenAsync(@"D:\VMs\Lab\web01-test.avhdx"),
            Path.Combine(outDir, $"disk-utilities-host{suffix}.png"));

        NewDiskViewModel newDisk = hostDisks.NewDisk();
        newDisk.Path = @"D:\VMs\Lab\web02.vhdx";
        newDisk.IsDifferencing = true;
        RenderDialog(new NewDiskDialog(newDisk), Path.Combine(outDir, $"new-disk{suffix}.png"));

        var import = new ImportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero, "Lab Network")) { SourcePath = @"D:\Exports\Web01" };
        RenderDialog(new ImportDialog(import), import.StartAsync, Path.Combine(outDir, $"import-networks{suffix}.png"));
    }

    /// <summary>
    /// Renders the Hyper-V Replica dialogs with the demo replication data: the Replication dialog of the sample primary
    /// virtual machine, the Enable Replication settings of a virtual machine without replication, and the Replica Server
    /// Settings of this computer.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    /// <param name="local">The host of this computer.</param>
    private static void RenderReplication(string outDir, HostViewModel local)
    {
        var replicaHost = new HostConnection(DemoReplicaWorld.SampleReplicaServer);
        IReplicationService localReplication = DemoReplication(HostConnection.Local);
        var peer = new ReplicaPeer(replicaHost.DisplayName, DemoReplication(replicaHost), new DemoVmPowerService(TimeSpan.Zero, replicaHost));
        var prompt = new MessageBoxPrompt(() => null);

        VmItemViewModel primary = local.VirtualMachines.First(v => v.Name == "Windows 11 Test");
        var replication = new ReplicationViewModel(localReplication, primary.Id, primary.Name, prompt, _ => peer);
        RenderDialog(new ReplicationDialog(replication), replication.LoadAsync, Path.Combine(outDir, "replication-primary.png"));

        VmItemViewModel other = local.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu", StringComparison.Ordinal));
        var enable = new ReplicationViewModel(localReplication, other.Id, other.Name, prompt, _ => null)
        {
            ReplicaServer = DemoReplicaWorld.SampleReplicaServer,
            RecoveryPoints = 4,
        };
        RenderDialog(new ReplicationDialog(enable), enable.LoadAsync, Path.Combine(outDir, "replication-enable.png"));

        var server = new ReplicaServerSettingsViewModel(localReplication, local.DisplayName);
        RenderDialog(new ReplicaServerSettingsDialog(server), server.LoadAsync, Path.Combine(outDir, "replica-server-settings.png"));
    }

    /// <summary>
    /// Makes the demo replication service of a host with the shared demo data.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <returns>The service.</returns>
    private static IReplicationService DemoReplication(HostConnection host)
    {
        var machines = new DemoHyperVService(host);
        return new DemoReplicationService(
            host,
            DemoReplicaWorld.Shared,
            async (id, token) => (await machines.GetVirtualMachinesAsync(token)).FirstOrDefault(v => v.Id == id),
            TimeSpan.Zero);
    }

    /// <summary>
    /// Renders the Virtual SAN Manager with the demo SANs and Fibre Channel ports.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    private static void RenderVirtualSanManager(string outDir)
    {
        var manager = new VirtualSanManagerViewModel(new DemoVirtualSanService());
        var window = new VirtualSanManagerWindow(manager)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        window.Show();
        Pump();
        Render(window, Path.Combine(outDir, "virtual-san-manager.png"));
        window.Close();
    }

    /// <summary>
    /// Renders the Virtual Network Editor with the demo networks: the NAT network with DHCP on, the SET team,
    /// and the DHCP Settings and MAC Address Range dialogs.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    private static void RenderNetworkEditor(string outDir)
    {
        var service = new DemoNetworkService();
        var editor = new NetworkEditorViewModel(service);
        var window = new NetworkEditorWindow(editor)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        window.Show();
        Pump();

        // The demo service completes at once, so the list is full after the Loaded event.
        foreach ((string name, string file) in new[] { ("NAT Network", "network-editor-nat.png"), ("Storage Team", "network-editor-team.png") })
        {
            editor.SelectedSwitch = editor.Switches.First(s => s.Name == name);
            Pump();
            Render(window, Path.Combine(outDir, file));
        }

        SwitchItemViewModel nat = editor.Switches.First(s => s.Name == "NAT Network");
        DhcpScopeSettings? settings = nat.SettingsForDhcpDialog(out Ipv4Subnet? subnet);
        var dhcp = new DhcpSettingsViewModel(nat.Name, subnet!.Value, isNat: true, settings);
        RenderDialog(new DhcpSettingsDialog(dhcp, service, nat.Original.Id), Path.Combine(outDir, "dhcp-settings.png"));

        var range = new MacAddressRangeViewModel(service);
        RenderDialog(new MacAddressRangeDialog(range), range.LoadAsync, Path.Combine(outDir, "mac-address-range.png"));
        window.Close();
    }

    /// <summary>
    /// Shows a dialog without a modal loop and out of view, renders it to a PNG file, then closes it.
    /// </summary>
    /// <param name="dialog">The dialog.</param>
    /// <param name="load">Loads the data of the dialog.</param>
    /// <param name="path">The PNG file path.</param>
    private static void RenderDialog(Window dialog, Func<Task> load, string path)
    {
        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = -20000;
        dialog.Top = -20000;
        dialog.ShowInTaskbar = false;
        dialog.ShowActivated = false;
        dialog.Show();
        Pump();
        Wait(load());
        Pump();
        Render(dialog, path);
        dialog.Close();
    }

    /// <summary>
    /// Shows a dialog without a modal loop and out of view, renders it to a PNG file, then closes it.
    /// </summary>
    /// <param name="dialog">The dialog.</param>
    /// <param name="path">The PNG file.</param>
    private static void RenderDialog(Window dialog, string path)
    {
        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = -20000;
        dialog.Top = -20000;
        dialog.ShowActivated = false;
        dialog.Show();
        Pump();
        Render(dialog, path);
        dialog.Close();
    }

    /// <summary>
    /// Renders the disk page of the New Virtual Machine wizard with an existing disk, and the hardware page with a virtual TPM.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    private static void RenderNewVmWizard(string outDir)
    {
        (Type Page, string File)[] pages =
        {
            (typeof(DiskPageViewModel), "new-vm-disk.png"),
            (typeof(HardwarePageViewModel), "new-vm-hardware.png"),
        };
        foreach ((Type page, string file) in pages)
        {
            var wizard = new NewVmWizardViewModel(new DemoVmProvisioner(), "hv-lab-01", Array.Empty<string>());
            RenderDialog(
                new NewVmWizard(wizard),
                async () =>
                {
                    await wizard.LoadAsync();
                    wizard.Draft.Source = InstallSource.Later;
                    wizard.Draft.UseExistingDisk = true;
                    wizard.Draft.ExistingDiskPath = @"D:\VMs\Web 01\Web 01.vhdx";
                    wizard.Draft.Name = "Web 01";
                    for (int i = 0; i < 10 && wizard.CurrentPage.GetType() != page; i++)
                    {
                        wizard.NextCommand.Execute(null);
                    }
                },
                Path.Combine(outDir, file));
        }
    }

    /// <summary>
    /// Renders the read-only settings of a snapshot.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    private static void RenderSnapshotSettings(string outDir)
    {
        var source = new DemoHyperVService();
        Task<IReadOnlyList<VirtualMachine>> list = source.GetVirtualMachinesAsync();
        Wait(list);
        VirtualMachine vm = list.Result[0];
        var snapshot = new VmSnapshotInfo("Microsoft:" + Guid.Empty, "Before the update", DateTime.Now, null);
        var model = new VmSettingsDialogViewModel(new DemoVmSettingsService(source.GetVirtualMachinesAsync), vm.Id, vm.Name, snapshot);
        RenderDialog(new VmSettingsDialog(model), () => model.LoadAsync(), Path.Combine(outDir, "snapshot-settings.png"));
    }

    /// <summary>
    /// Renders the file dialog for a remote host.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    private static void RenderHostFileDialog(string outDir)
    {
        var request = new HostFileRequest(HostFileMode.OpenFile, "Browse for ISO Image")
        {
            Filter = "Disc images (*.iso)|*.iso|All files (*.*)|*.*",
            InitialPath = @"D:\ISO\windows-server-2025.iso",
        };
        var model = new HostFileDialogViewModel(new DemoHostFileBrowser(), request, "hv-lab-02");
        RenderDialog(new HostFileDialog(model), model.LoadAsync, Path.Combine(outDir, "host-file-dialog.png"));
    }

    /// <summary>
    /// Opens the settings dialog of a demo virtual machine that is off, adds a GPU partition and a PCI device,
    /// sets a trunk VLAN, and writes a PNG file for each of these pages and for the Processors and Display pages.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    /// <param name="suffix">The text after the file names, for example "-dark".</param>
    private static void RenderPassthroughSettings(string outDir, string suffix)
    {
        var source = new DemoHyperVService();
        Task<IReadOnlyList<VirtualMachine>> list = source.GetVirtualMachinesAsync();
        Wait(list);
        VirtualMachine off = list.Result.First(v => v.State == VmState.Off && v.Generation == 2);

        var model = new VmSettingsDialogViewModel(new DemoVmSettingsService(source.GetVirtualMachinesAsync), off.Id, off.Name);
        var dialog = new VmSettingsDialog(model)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        dialog.Show();

        // The dialog loads the settings when it shows.
        for (int i = 0; i < 100 && model.Editor is null; i++)
        {
            Pump();
        }

        VmSettingsEditor editor = model.Editor ?? throw new InvalidOperationException("The demo settings did not load.");
        var gpu = (GpuPartitionPageViewModel)editor.Add(AddableDevice.GpuPartition);
        gpu.GpuPath = gpu.GpuChoices[^1].Value;
        gpu.CustomResources = true;
        gpu.UseGpuDefaults();
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-gpu-partition{suffix}.png"));

        editor.Add(AddableDevice.PciDevice);
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-pci-device{suffix}.png"));

        editor.Add(AddableDevice.FibreChannelAdapter);
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-fibre-channel{suffix}.png"));

        // The advanced fields: a trunk VLAN, virtual NUMA and the Display page.
        NetworkAdapterPageViewModel nic = editor.HardwarePages.OfType<NetworkAdapterPageViewModel>().First();
        nic.VlanEnabled = true;
        nic.VlanMode = VlanMode.Trunk;
        nic.NativeVlanId = 10;
        nic.TrunkVlanIds = "10,20,30-40";
        editor.SelectedPage = nic;
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-network-trunk{suffix}.png"));

        editor.SelectedPage = editor.HardwarePages.OfType<ProcessorPageViewModel>().Single();
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-processors-numa{suffix}.png"));

        editor.SelectedPage = editor.HardwarePages.OfType<DisplayPageViewModel>().Single();
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-display{suffix}.png"));

        // The special devices: a physical (pass-through) disk.
        if (editor.CanAdd(AddableDevice.PhysicalDisk))
        {
            editor.Add(AddableDevice.PhysicalDisk);
            Pump();
            Render(dialog, Path.Combine(outDir, $"settings-physical-disk{suffix}.png"));
        }

        // The AutoProtect page on the Options tab, with AutoProtect on.
        ((TabControl)dialog.FindName("Tabs")).SelectedIndex = 1;
        Pump();
        var autoProtect = editor.OptionsPages.OfType<AutoProtectPageViewModel>().First();
        autoProtect.Enabled = true;
        autoProtect.Interval = AutoProtectInterval.Hourly;
        autoProtect.MaxSnapshots = 6;
        editor.SelectedPage = autoProtect;
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-autoprotect{suffix}.png"));

        // The Snapshots page, with the revert at power off and its caution.
        var snapshots = editor.OptionsPages.OfType<CheckpointsPageViewModel>().First();
        snapshots.PowerOffAction = PowerOffAction.Revert;
        editor.SelectedPage = snapshots;
        Pump();
        Render(dialog, Path.Combine(outDir, $"settings-snapshots{suffix}.png"));
        dialog.Close();
    }

    /// <summary>
    /// Fills the performance graphs of a virtual machine with two minutes of demo samples, so that the summary page shows full graphs.
    /// The window timer adds one sample each 2 seconds, which is too slow for the screenshot tool.
    /// </summary>
    /// <param name="machine">The virtual machine.</param>
    private static void FillPerformance(VmItemViewModel machine)
    {
        DateTime now = DateTime.UtcNow;
        for (int i = VmPerformance.Capacity - 1; i >= 0; i--)
        {
            machine.Performance.Add(DemoVmPerformanceService.Sample(machine.Id, now.AddSeconds(-2 * i), includeGuestData: i == 0));
        }
    }

    /// <summary>
    /// Runs the dispatcher until a task completes. The task continues on the dispatcher, so a plain wait would block it.
    /// </summary>
    /// <param name="task">The task.</param>
    private static void Wait(Task task)
    {
        while (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }

        task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Runs the dispatcher until it is idle, so that layout and bindings complete.
    /// </summary>
    private static void Pump()
    {
        for (int i = 0; i < 5; i++)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
    }

    /// <summary>
    /// Selects the tree item of a virtual machine in the library and gives it the keyboard focus.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="item">The virtual machine to select.</param>
    private static void SelectInLibrary(Window window, VmItemViewModel item)
    {
        if (window.FindName("LibraryTree") is not TreeView tree)
        {
            return;
        }

        Pump();
        if (FindTreeItem(tree, item) is { } treeItem)
        {
            treeItem.IsSelected = true;
            treeItem.Focus();
        }
    }

    /// <summary>
    /// Finds the tree item that shows a data item. It looks only in the items that are open.
    /// </summary>
    /// <param name="parent">The tree or a tree item.</param>
    /// <param name="item">The data item.</param>
    /// <returns>The tree item, or null when no open item shows the data item.</returns>
    private static TreeViewItem? FindTreeItem(ItemsControl parent, object item)
    {
        if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem direct)
        {
            return direct;
        }

        foreach (object child in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem { IsExpanded: true } container &&
                FindTreeItem(container, item) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Shows a dialog outside the screen, renders it to a PNG file and closes it.
    /// </summary>
    /// <param name="owner">The main window.</param>
    /// <param name="dialog">The dialog.</param>
    /// <param name="path">The PNG file path.</param>
    private static void RenderDialog(Window owner, Window dialog, string path)
    {
        dialog.Owner = owner;
        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = -20000;
        dialog.Top = -20000;
        dialog.ShowActivated = false;
        dialog.Show();
        Pump();
        Render(dialog, path);
        dialog.Close();
    }

    /// <summary>
    /// Renders the window content to a PNG file at 2x scale.
    /// </summary>
    /// <param name="window">The window to render.</param>
    /// <param name="path">The PNG file path.</param>
    private static void Render(Window window, string path)
    {
        var root = (FrameworkElement)window.Content;
        root.UpdateLayout();
        int w = (int)root.ActualWidth, h = (int)root.ActualHeight;

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("FrameBrush"), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, w, h));
        }

        var bmp = new RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>
    /// The live migration setup of the screenshots: it reads the demo host settings and does not open a dialog.
    /// </summary>
    private sealed class DemoLiveMigrationSetup : ILiveMigrationSetup
    {
        /// <inheritdoc />
        public async Task<bool> IsEnabledAsync(string host, CancellationToken cancellationToken = default) =>
            (await new DemoHostSettingsService(new HostConnection(host)).GetAsync(cancellationToken)).LiveMigration.Enabled;

        /// <inheritdoc />
        public Task<bool> TurnOnAsync(string host) => Task.FromResult(false);
    }
}
