using System.Windows;
using System.Windows.Controls;
using HyperVmware.Consoles;

namespace HyperVmware.Views;

/// <summary>
/// Shows the view of a <see cref="VmConsoleBase"/>. A console view has one element for its whole life,
/// and an element can have only one parent. The tab control makes new content each time the user changes tabs.
/// Thus this host attaches the view when it loads and detaches it when it unloads.
/// </summary>
public sealed class ConsoleViewHost : Border
{
    /// <summary>Identifies the <see cref="Console"/> dependency property.</summary>
    public static readonly DependencyProperty ConsoleProperty = DependencyProperty.Register(
        nameof(Console), typeof(VmConsoleBase), typeof(ConsoleViewHost),
        new PropertyMetadata(null, (d, _) => ((ConsoleViewHost)d).Attach()));

    /// <summary>
    /// Makes the host.
    /// </summary>
    public ConsoleViewHost()
    {
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Child = null;
    }

    /// <summary>The console to show.</summary>
    public VmConsoleBase? Console
    {
        get => (VmConsoleBase?)GetValue(ConsoleProperty);
        set => SetValue(ConsoleProperty, value);
    }

    /// <summary>
    /// Puts the console view in this host. The view is removed from an old host first.
    /// </summary>
    private void Attach()
    {
        if (!IsLoaded || Console is not { } console)
        {
            Child = null;
            return;
        }

        FrameworkElement view = console.View;
        if (ReferenceEquals(Child, view))
        {
            return;
        }

        if (view.Parent is Border oldHost)
        {
            oldHost.Child = null;
        }

        Child = view;
    }
}
