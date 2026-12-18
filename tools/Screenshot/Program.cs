using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HyperVmware;
using HyperVmware.Library;
using HyperVmware.Services;
using HyperVmware.Services.Migration;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;
using HyperVmware.Views;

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
        vm.OpenVmCommand.Execute(vm.VirtualMachines.First(v => v.Name.StartsWith("Domain")));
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
        vm.Library.SearchText = string.Empty;

        // The Migrate dialog for a running virtual machine, with a second host connected.
        VmItemViewModel ubuntu = vm.VirtualMachines.First(v => v.Name.StartsWith("Ubuntu"));
        var migrate = new MigrateDialogViewModel(
            new DemoVmMigrationService(local.Connection, TimeSpan.Zero), ubuntu, local.Connection.DisplayName, new[] { "hv-lab-02" });
        RenderDialog(new MigrateDialog(migrate), Path.Combine(outDir, "migrate.png"));

        // The Team Settings dialog of the "Lab" team of the demo library.
        string lab = local.Library.Library.FindFolderByPath("Lab")!;
        var team = new TeamSettingsViewModel(
            "Lab", local.Library.Library.GetGroupMembers(lab, local.VirtualMachines), local.Library.Library.GetTeam(lab));
        RenderDialog(new TeamSettingsDialog(team), Path.Combine(outDir, "team-settings.png"));

        window.Close();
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
