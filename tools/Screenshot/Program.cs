using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HyperVmware;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Performance;
using HyperVmware.Services;
using HyperVmware.Services.Disks;
using HyperVmware.Services.Performance;
using HyperVmware.Services.Power;
using HyperVmware.Services.Replication;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;
using HyperVmware.ViewModels.Replication;
using HyperVmware.ViewModels.Settings;
using HyperVmware.Views;
using HyperVmware.Views.Disks;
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

        vm.SelectedVm = vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu"));
        Pump();
        Render(window, Path.Combine(outDir, "home.png"));

        vm.OpenVmCommand.Execute(vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu")));
        VmItemViewModel domainController = vm.VirtualMachines.First(v => v.Name.StartsWith("Domain"));
        vm.OpenVmCommand.Execute(domainController);
        FillPerformance(domainController);
        Pump();
        Render(window, Path.Combine(outDir, "vm-tab.png"));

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

        // The Virtual Disk Utilities dialog for a virtual machine that is off.
        VmItemViewModel off = local.VirtualMachines.First(v => v.State == VmState.Off);
        var disks = new DiskUtilitiesViewModel(
            new DemoVirtualDiskService(TimeSpan.Zero), VmSettingsServiceFactory.Create(local.Service)!, off.Id, off.Name, off.State);
        RenderDialog(new DiskUtilitiesDialog(disks), disks.LoadAsync, Path.Combine(outDir, "disk-utilities.png"));

        RenderReplication(outDir, local);
        RenderPassthroughSettings(outDir);
        window.Close();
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
    /// Shows a dialog off screen, loads its data, renders it to a PNG file and closes it.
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
    /// Opens the settings dialog of a demo virtual machine that is off, adds a GPU partition and a PCI device,
    /// and writes a PNG file for each page.
    /// </summary>
    /// <param name="outDir">The output folder.</param>
    private static void RenderPassthroughSettings(string outDir)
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
        Render(dialog, Path.Combine(outDir, "settings-gpu-partition.png"));

        editor.Add(AddableDevice.PciDevice);
        Pump();
        Render(dialog, Path.Combine(outDir, "settings-pci-device.png"));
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
}
