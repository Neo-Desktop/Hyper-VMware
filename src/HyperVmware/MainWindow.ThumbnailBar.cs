using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that keeps the pictures of the thumbnail bar up to date.
/// The bar shows each powered-on virtual machine, as the thumbnail bar of VMware Workstation does.
/// </summary>
public partial class MainWindow
{
    /// <summary>The time between two refreshes of the thumbnail bar.</summary>
    private static readonly TimeSpan ThumbnailTick = TimeSpan.FromSeconds(2);

    /// <summary>The size of a picture that the host makes for the bar. The bar shows it smaller, with the same aspect.</summary>
    private static readonly (int Width, int Height) ThumbnailSize = (192, 144);

    /// <summary>
    /// Starts the timer that gets the pictures of the thumbnail bar. The timer does nothing while the bar does not show
    /// or the window is minimized, so that the hosts get no requests for pictures that nobody sees.
    /// </summary>
    private void StartThumbnailBar()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = ThumbnailTick };
        timer.Tick += async (_, _) => await RefreshThumbnailBarAsync();
        timer.Start();
        Closing += (_, _) => timer.Stop();
    }

    /// <summary>
    /// Gets new pictures for the thumbnail bar now. The screenshot tool calls this, because it does not wait for the timer.
    /// </summary>
    /// <returns>A task that completes when the pictures are done.</returns>
    public Task RefreshThumbnailBarAsync() =>
        WindowState == WindowState.Minimized ? Task.CompletedTask : _viewModel.ThumbnailBar.RefreshAsync(CaptureThumbnailAsync, DateTime.UtcNow);

    /// <summary>
    /// Gets a small picture of the desktop of a virtual machine from its host. A shielded virtual machine gives no picture.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The frozen picture, or null when the host gives no picture or the request fails.</returns>
    private static async Task<ImageSource?> CaptureThumbnailAsync(VmItemViewModel vm)
    {
        if (vm.IsShielded || vm.Host is not { IsConnected: true, Service: { } service })
        {
            return null;
        }

        try
        {
            VmThumbnail? picture = await service.GetThumbnailAsync(vm.Id, ThumbnailSize.Width, ThumbnailSize.Height);
            return picture is null ? null : ScreenshotStore.ToBitmap(picture);
        }
        catch (HyperVServiceException)
        {
            // The bar is not necessary. The next interval tries again.
            return null;
        }
    }
}
