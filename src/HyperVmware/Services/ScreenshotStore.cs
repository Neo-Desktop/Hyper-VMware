using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Keeps the suspend screenshots of virtual machines as PNG files on the disk, so that
/// they stay after the application closes. The folder is
/// %LOCALAPPDATA%\HyperVmware\Screenshots\&lt;host&gt;\&lt;vm id&gt;.png.
/// </summary>
public sealed class ScreenshotStore
{
    private readonly string _root;

    /// <summary>
    /// Makes a store in the default folder of the current user.
    /// </summary>
    public ScreenshotStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "Screenshots"))
    {
    }

    /// <summary>
    /// Makes a store in a specified folder.
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    public ScreenshotStore(string root)
    {
        _root = root;
    }

    /// <summary>
    /// Changes a raw thumbnail to a frozen bitmap that all threads can use.
    /// </summary>
    /// <param name="thumbnail">The raw RGB 565 pixels.</param>
    /// <returns>The bitmap.</returns>
    public static BitmapSource ToBitmap(VmThumbnail thumbnail)
    {
        // WPF Bgr565 has red in the high bits, which is the same layout as Hyper-V RGB 565.
        BitmapSource bitmap = BitmapSource.Create(
            thumbnail.Width, thumbnail.Height, 96, 96, PixelFormats.Bgr565, null, thumbnail.Rgb565, thumbnail.Width * 2);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// Writes a screenshot to the disk. An old file for the same virtual machine is replaced.
    /// Errors are ignored, because the screenshot is not necessary to use the application.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="bitmap">The screenshot.</param>
    public void Save(string host, string vmId, BitmapSource bitmap)
    {
        try
        {
            string path = PathFor(host, vmId);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using FileStream file = File.Create(path);
            encoder.Save(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Reads a screenshot from the disk.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The frozen screenshot, or null when there is no file or the file is not good.</returns>
    public BitmapSource? Load(string host, string vmId)
    {
        string path = PathFor(host, vmId);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes the screenshot of a virtual machine. Errors are ignored.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    public void Delete(string host, string vmId)
    {
        try
        {
            File.Delete(PathFor(host, vmId));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Gives the file path for a screenshot. Characters that are not permitted in a file name are replaced.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The full file path.</returns>
    private string PathFor(string host, string vmId)
    {
        return Path.Combine(_root, Sanitize(host.ToLowerInvariant()), Sanitize(vmId.ToUpperInvariant()) + ".png");
    }

    /// <summary>
    /// Replaces the characters that are not permitted in a file name with "_".
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The safe name.</returns>
    private static string Sanitize(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
    }
}
