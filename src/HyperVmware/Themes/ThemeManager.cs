using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HyperVmware.Themes;

/// <summary>
/// Puts the palette of a theme into the application resources, and can follow the theme of the operating system.
/// </summary>
/// <remarks>
/// The palette is the first merged dictionary of the application resources (see App.xaml). All views read its brushes
/// with DynamicResource, so a change of the palette changes the colors of all open windows at once, with no new windows.
/// Each palette is loaded one time and kept, so a later change only replaces one dictionary reference.
/// The manager also sets the title bars of the windows to dark or light, with the DWM attribute that Windows 10 1809 and later know.
/// </remarks>
public sealed class ThemeManager : IDisposable
{
    /// <summary>The file names of the palettes, in the order of <see cref="AppTheme"/>.</summary>
    private static readonly string[] PaletteFiles = ["Colors.Light.xaml", "Colors.Dark.xaml"];

    private static bool _windowHandlerRegistered;

    private readonly Application _application;
    private readonly ResourceDictionary?[] _palettes = new ResourceDictionary?[PaletteFiles.Length];
    private ISystemThemeSource? _source;

    /// <summary>
    /// Makes a manager for the resources of an application. The manager changes nothing until <see cref="Apply"/> or <see cref="Follow"/>.
    /// </summary>
    /// <param name="application">The application.</param>
    public ThemeManager(Application application)
    {
        _application = application;
    }

    /// <summary>The theme that the application shows now. New windows get a title bar of this theme.</summary>
    public static AppTheme Current { get; private set; } = AppTheme.Light;

    /// <summary>
    /// Shows a theme in all windows of the application. Call it on the UI thread.
    /// </summary>
    /// <param name="theme">The theme.</param>
    public void Apply(AppTheme theme)
    {
        RegisterWindowHandler();
        IList<ResourceDictionary> merged = _application.Resources.MergedDictionaries;
        int index = FindPalette(merged, out AppTheme? loaded);

        // Keep the palette that App.xaml loaded, so that the first change of theme does not load it again.
        if (index >= 0 && loaded is { } kept)
        {
            _palettes[(int)kept] ??= merged[index];
        }

        ResourceDictionary palette = _palettes[(int)theme] ??= Load(theme);
        if (index < 0)
        {
            merged.Insert(0, palette);
        }
        else if (!ReferenceEquals(merged[index], palette))
        {
            merged[index] = palette;
        }

        Current = theme;
        foreach (Window window in _application.Windows)
        {
            SetTitleBar(window, theme);
        }
    }

    /// <summary>
    /// Shows the theme of the operating system now, and again each time it changes.
    /// </summary>
    /// <param name="source">The theme of the operating system.</param>
    public void Follow(ISystemThemeSource source)
    {
        if (_source is not null)
        {
            _source.Changed -= OnSourceChanged;
        }

        _source = source;
        source.Changed += OnSourceChanged;
        Apply(source.Current);
    }

    /// <summary>
    /// Stops to follow the theme of the operating system. The palette stays as it is.
    /// </summary>
    public void Dispose()
    {
        if (_source is not null)
        {
            _source.Changed -= OnSourceChanged;
            _source = null;
        }
    }

    /// <summary>
    /// Finds the palette in the merged dictionaries by the file name of its source.
    /// </summary>
    /// <param name="merged">The merged dictionaries of the application.</param>
    /// <param name="theme">The theme of the palette that was found, or null.</param>
    /// <returns>The index of the palette, or -1 when there is no palette.</returns>
    private static int FindPalette(IList<ResourceDictionary> merged, out AppTheme? theme)
    {
        for (int i = 0; i < merged.Count; i++)
        {
            if (merged[i].Source is { } source && ThemeOfFile(source.OriginalString) is { } found)
            {
                theme = found;
                return i;
            }
        }

        theme = null;
        return -1;
    }

    /// <summary>
    /// Finds the theme of a palette file.
    /// </summary>
    /// <param name="path">The path or URI of a resource dictionary.</param>
    /// <returns>The theme, or null when the file is not a palette.</returns>
    public static AppTheme? ThemeOfFile(string path)
    {
        for (int i = 0; i < PaletteFiles.Length; i++)
        {
            if (path.EndsWith(PaletteFiles[i], StringComparison.OrdinalIgnoreCase))
            {
                return (AppTheme)i;
            }
        }

        return null;
    }

    /// <summary>
    /// Loads the palette of a theme from the resources of this assembly.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The palette.</returns>
    private static ResourceDictionary Load(AppTheme theme) => new()
    {
        Source = new Uri($"pack://application:,,,/HyperVmware;component/Themes/{PaletteFiles[(int)theme]}", UriKind.Absolute),
    };

    /// <summary>
    /// Makes sure that each window gets a title bar of the active theme when it opens. This is done one time for the process.
    /// </summary>
    private static void RegisterWindowHandler()
    {
        if (!_windowHandlerRegistered)
        {
            _windowHandlerRegistered = true;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) => SetTitleBar((Window)sender, Current)));
        }
    }

    /// <summary>
    /// Shows the next system theme on the UI thread.
    /// </summary>
    /// <param name="sender">Not used.</param>
    /// <param name="e">Not used.</param>
    private void OnSourceChanged(object? sender, EventArgs e) =>
        _application.Dispatcher.BeginInvoke(() =>
        {
            if (_source is { } source)
            {
                Apply(source.Current);
            }
        });

    /// <summary>
    /// Sets the title bar of a window to dark or light. A window that has no handle yet gets its title bar when it loads.
    /// Windows versions before Windows 10 1809 do not know the attribute and keep a light title bar.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="theme">The theme.</param>
    private static void SetTitleBar(Window window, AppTheme theme)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int dark = theme == AppTheme.Dark ? 1 : 0;
        if (DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
        {
            // Windows 10 versions before 20H1 use the attribute number before it.
            DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));
        }
    }

    /// <summary>DWMWA_USE_IMMERSIVE_DARK_MODE.</summary>
    private const int DwmUseImmersiveDarkMode = 20;

    /// <summary>The number of DWMWA_USE_IMMERSIVE_DARK_MODE in Windows 10 1809 to 1909.</summary>
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;

    /// <summary>
    /// Sets an attribute of the desktop window manager for a window.
    /// </summary>
    /// <param name="hwnd">The window handle.</param>
    /// <param name="attribute">The attribute number.</param>
    /// <param name="value">The value.</param>
    /// <param name="size">The size of the value in bytes.</param>
    /// <returns>Zero on success, otherwise an HRESULT.</returns>
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
