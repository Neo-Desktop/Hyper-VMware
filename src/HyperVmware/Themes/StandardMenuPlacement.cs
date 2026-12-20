using System.ComponentModel;
using System.Reflection;
using System.Windows;

namespace HyperVmware.Themes;

/// <summary>
/// Makes menus, submenus and context menus open as in a standard Windows (Win32 or MFC) application:
/// a submenu opens at the right of its item, and a menu opens below its menu bar item with the same left edge.
/// A menu goes to the other side only when there is not sufficient space on the screen.
/// </summary>
/// <remarks>
/// <para>
/// WPF reads the "handedness" setting of Windows (Tablet PC Settings, "Which hand do you write with").
/// <see cref="SystemParameters.MenuDropAlignment"/> is true for "Right-handed", which is the default on many
/// computers with a touch screen or a pen. Then WPF opens each submenu at the left of its item, aligns the right
/// edge of a menu with the right edge of its menu bar item, and opens a context menu at the left of the pointer.
/// Win32 menus in most applications do not look like this, and the menus of this application must look like them.
/// </para>
/// <para>
/// WPF has no public setting for this. <see cref="Apply"/> sets the cached value in <see cref="SystemParameters"/>
/// to false. When Windows sends a settings change, WPF clears the cache and raises
/// <see cref="SystemParameters.StaticPropertyChanged"/>. The handler then reads the value again and sets it to false again.
/// If a future version of WPF does not have the private field, <see cref="Apply"/> does nothing and returns false.
/// </para>
/// </remarks>
public static class StandardMenuPlacement
{
    /// <summary>The name of the private static field in <see cref="SystemParameters"/> that keeps the cached value.</summary>
    public const string CacheFieldName = "_menuDropAlignment";

    private static readonly FieldInfo? CacheField =
        typeof(SystemParameters).GetField(CacheFieldName, BindingFlags.NonPublic | BindingFlags.Static);

    private static bool _listening;

    /// <summary>
    /// Sets menus to open to the right (left-aligned), and keeps this value when the Windows settings change.
    /// Call it one time at startup, on the UI thread. A second call does not add a second handler.
    /// </summary>
    /// <returns>True when the value is set; false when this version of WPF does not have the cached field.</returns>
    public static bool Apply()
    {
        if (CacheField is null)
        {
            return false;
        }

        Override();
        if (!_listening)
        {
            _listening = true;
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        }

        return true;
    }

    /// <summary>
    /// Reads the value one time, so that WPF marks its cache as valid, then sets the cached value to false.
    /// Without the first read, the next read would get the Windows value and replace the value that is set here.
    /// </summary>
    private static void Override()
    {
        if (SystemParameters.MenuDropAlignment)
        {
            CacheField!.SetValue(null, false);
        }
    }

    /// <summary>
    /// Sets the value to false again after a settings change of Windows, because WPF then reads the Windows value again.
    /// </summary>
    /// <param name="sender">Not used: the event is static.</param>
    /// <param name="e">The name of the system parameter that changed.</param>
    private static void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.MenuDropAlignment))
        {
            Override();
        }
    }
}
