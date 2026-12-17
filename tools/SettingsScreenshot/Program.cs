using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HyperVmware;
using HyperVmware.Models.Settings;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using HyperVmware.Views.Settings;

namespace SettingsScreenshot;

/// <summary>
/// Renders the settings dialog in demo mode to PNG files. Used only to make screenshots.
/// </summary>
public static class Program
{
    /// <summary>
    /// Opens the dialog for demo virtual machines, selects pages and writes PNG files.
    /// </summary>
    /// <param name="args">The output folder.</param>
    [STAThread]
    public static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "shots";
        Directory.CreateDirectory(outDir);
        var app = new App();
        app.InitializeComponent();

        var demo = new DemoHyperVService();
        var vms = demo.GetVirtualMachinesAsync().GetAwaiter().GetResult();
        IVmSettingsService service = VmSettingsServiceFactory.Create(demo)!;

        Shoot(service, vms.First(v => v.Name.StartsWith("Windows 11")), outDir, "settings-memory.png", e => e.HardwarePages[0]);
        Shoot(service, vms.First(v => v.Name.StartsWith("Windows 11")), outDir, "settings-processors.png", e => e.HardwarePages[1]);
        Shoot(service, vms.First(v => v.Name.StartsWith("Windows 11")), outDir, "settings-new-disk.png", e => e.Add(AddableDevice.NewHardDisk));
        Shoot(service, vms.First(v => v.Name.StartsWith("Windows 11")), outDir, "settings-network.png", e => e.HardwarePages.OfType<NetworkAdapterPageViewModel>().First());
        Shoot(service, vms.First(v => v.Name.StartsWith("Windows 11")), outDir, "settings-firmware.png", e => e.OptionsPages.OfType<FirmwarePageViewModel>().First(), options: true);
        Shoot(service, vms.First(v => v.Name.StartsWith("Windows 11")), outDir, "settings-integration.png", e => e.OptionsPages.OfType<IntegrationServicesPageViewModel>().First(), options: true);
        Shoot(service, vms.First(v => v.Name.StartsWith("Ubuntu")), outDir, "settings-running.png", e => e.HardwarePages[1]);
        Shoot(service, vms.First(v => v.Name.StartsWith("Legacy")), outDir, "settings-gen1-dvd.png", e => e.HardwarePages.OfType<DvdDrivePageViewModel>().First());
    }

    /// <summary>
    /// Opens the dialog, selects a page, renders the dialog and closes it.
    /// </summary>
    private static void Shoot(IVmSettingsService service, HyperVmware.Models.VirtualMachine vm, string outDir, string file,
        Func<VmSettingsEditor, SettingsPageViewModel> select, bool options = false)
    {
        var viewModel = new VmSettingsDialogViewModel(service, vm.Id, vm.Name);
        var dialog = new VmSettingsDialog(viewModel)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowActivated = false,
        };
        dialog.Show();
        Pump();
        for (int i = 0; i < 50 && viewModel.Editor is null; i++)
        {
            Thread.Sleep(20);
            Pump();
        }

        var tabs = (System.Windows.Controls.TabControl)dialog.FindName("Tabs");
        if (options)
        {
            tabs.SelectedIndex = 1;
            Pump();
        }

        viewModel.Editor!.SelectedPage = select(viewModel.Editor);
        Pump();
        Render(dialog, Path.Combine(outDir, file));
        dialog.Close();
    }

    /// <summary>
    /// Runs the dispatcher until it is idle.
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
