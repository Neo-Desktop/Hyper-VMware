using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using HyperVmware.Models;
using HyperVmware.Performance;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the live performance graphs and the guest data of the summary page,
/// and the VM > Capture Screen command.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Saves a picture of the screen of the virtual machine of the open tab, or of the selected virtual machine, to a PNG file.
    /// VMware Workstation has the same command in its VM menu.
    /// </summary>
    public static readonly RoutedUICommand CaptureScreenCommand = new("Capture Screen", nameof(CaptureScreenCommand), typeof(MainWindow));

    /// <summary>The time between two performance samples.</summary>
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(2);

    /// <summary>The guest data (IP addresses and operating system) changes seldom. Read it with each fifth sample only.</summary>
    private const int GuestDataEvery = 5;

    /// <summary>The display size to capture when the host does not give the size.</summary>
    private static readonly (int Width, int Height) FallbackCaptureSize = (1024, 768);

    private bool _sampling;
    private int _sampleCount;
    private bool _capturing;

    /// <summary>
    /// Starts the timer that reads the performance data. Only the running virtual machine of the open tab is read,
    /// so that the host gets one request each <see cref="SampleInterval"/> at most.
    /// </summary>
    private void StartPerformanceSampling()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = SampleInterval };
        timer.Tick += OnPerformanceTick;
        timer.Start();
        Closing += (_, _) => timer.Stop();
    }

    /// <summary>
    /// Reads one sample for the virtual machine of the open tab. A tick is skipped while the last read is not complete.
    /// A failed read is ignored: the graphs are not necessary, and the next tick tries again.
    /// </summary>
    /// <param name="sender">The timer.</param>
    /// <param name="e">Not used.</param>
    private async void OnPerformanceTick(object? sender, EventArgs e)
    {
        if (_sampling
            || _viewModel.SelectedTab is not VmItemViewModel { IsRunning: true } vm
            || vm.Host is not { IsConnected: true } host)
        {
            return;
        }

        _sampling = true;
        try
        {
            bool guestData = !vm.Performance.HasSamples || _sampleCount % GuestDataEvery == 0;
            _sampleCount++;
            VmPerformanceSample sample = await App.GetPerformanceService(host.Connection).GetSampleAsync(vm.Id, vm.Name, guestData);

            // The state can change during the read. A stopped virtual machine keeps empty graphs.
            if (vm.IsRunning)
            {
                vm.Performance.Add(sample);
            }
        }
        catch (HyperVServiceException)
        {
        }
        finally
        {
            _sampling = false;
        }
    }

    /// <summary>
    /// Lets the capture command run when its virtual machine has a picture to give: it is running, paused or suspended,
    /// it is not shielded, and its host is connected.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnCaptureScreenCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null
            && !_capturing
            && TargetVm(e.OriginalSource) is { IsShielded: false, State: VmState.Running or VmState.Paused or VmState.Saved } target
            && (target.Host?.Service ?? _viewModel.Service) is not null;
    }

    /// <summary>
    /// Reads a picture of the guest screen at the display size of the guest, then asks for a file name and writes a PNG file.
    /// The picture is read before the dialog opens, so that it shows the screen at the time of the command.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private async void OnCaptureScreenExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVm(e.OriginalSource) is not { } vm || (vm.Host?.Service ?? _viewModel.Service) is not { } service)
        {
            return;
        }

        _capturing = true;
        VmThumbnail? picture;
        try
        {
            (int Width, int Height)? size = vm.Host?.Input is { } input ? await input.GetDisplaySizeAsync(vm.Id) : null;
            (int width, int height) = size ?? FallbackCaptureSize;
            picture = await service.GetThumbnailAsync(vm.Id, width, height);
        }
        catch (HyperVServiceException ex)
        {
            MessageBox.Show(this, ex.Message, "Capture Screen", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally
        {
            _capturing = false;
            CommandManager.InvalidateRequerySuggested();
        }

        if (picture is null)
        {
            MessageBox.Show(
                this,
                $"The host did not give a picture of the screen of \"{vm.Name}\". Make sure that the virtual machine is on, then try again.",
                "Capture Screen",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Capture Screen",
            FileName = ScreenCaptureNames.FileName(vm.Name, DateTime.Now),
            DefaultExt = ".png",
            Filter = "PNG image (*.png)|*.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            ScreenshotStore.WritePng(ScreenshotStore.ToBitmap(picture), dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Cannot write {dialog.FileName}: {ex.Message}", "Capture Screen", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
