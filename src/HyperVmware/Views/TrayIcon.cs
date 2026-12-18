using System.IO;
using System.Windows;
using System.Windows.Threading;
using HyperVmware.Models;
using HyperVmware.Preferences;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Preferences;
using Forms = System.Windows.Forms;

namespace HyperVmware.Views;

/// <summary>
/// The icon of the application in the notification area of the taskbar, as the VMware Workstation tray icon.
/// </summary>
/// <remarks>
/// The icon opens the main window, lists the virtual machines that are on, and has the update check, the preferences and Exit.
/// It also shows a notification when a virtual machine changes its power state while the window is hidden.
/// A timer examines the virtual machines each <see cref="PollInterval"/>; the main view model refreshes them every 5 seconds.
/// WPF has no notification area icon, so the class uses the Windows Forms <see cref="Forms.NotifyIcon"/>.
/// </remarks>
public sealed class TrayIcon : IDisposable
{
    /// <summary>The time between two examinations of the virtual machines.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    /// <summary>The maximum length of the tooltip text that Windows accepts.</summary>
    private const int MaxTooltipLength = 127;

    private readonly MainWindow _window;
    private readonly MainViewModel _viewModel;
    private readonly PreferencesController _preferences;
    private readonly Forms.NotifyIcon _icon;
    private readonly DispatcherTimer _timer;
    private readonly VmStateWatcher _watcher = new();
    private System.Drawing.Font? _boldFont;
    private bool _toldAboutBackground;

    /// <summary>
    /// Makes the icon. The icon shows when <see cref="TrayPolicy.ShowIcon"/> tells it to.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="viewModel">The main view model, with the virtual machines.</param>
    /// <param name="preferences">The preferences.</param>
    public TrayIcon(MainWindow window, MainViewModel viewModel, PreferencesController preferences)
    {
        _window = window;
        _viewModel = viewModel;
        _preferences = preferences;

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Hyper-VMware",
            ContextMenuStrip = new Forms.ContextMenuStrip(),
        };
        _icon.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                _window.ShowFromBackground();
            }
        };
        _icon.BalloonTipClicked += (_, _) => _window.ShowFromBackground();

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = PollInterval };
        _timer.Tick += (_, _) => Poll();
        _timer.Start();

        _preferences.Changed += OnPreferencesChanged;
        _window.IsVisibleChanged += OnWindowVisibleChanged;
        Poll();
    }

    /// <summary>
    /// Tells the user one time in each session that the application continues to run, after the window hides.
    /// </summary>
    public void TellAboutBackground()
    {
        if (_toldAboutBackground)
        {
            return;
        }

        _toldAboutBackground = true;
        UpdateVisibility();
        ShowNotification("Hyper-VMware continues to run", "Click the icon to open the window. To close Hyper-VMware, right-click the icon and click Exit.");
    }

    /// <summary>
    /// Removes the icon from the notification area and stops the timer.
    /// </summary>
    public void Dispose()
    {
        _timer.Stop();
        _preferences.Changed -= OnPreferencesChanged;
        _window.IsVisibleChanged -= OnWindowVisibleChanged;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _boldFont?.Dispose();
    }

    /// <summary>
    /// Reads the application icon from the resources. When it cannot be read, the method gives the Windows application icon.
    /// </summary>
    /// <returns>The icon at the small icon size of the system.</returns>
    private static System.Drawing.Icon LoadIcon()
    {
        try
        {
            using Stream? stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/HyperVmware.ico"))?.Stream;
            if (stream is not null)
            {
                return new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
        }

        return System.Drawing.SystemIcons.Application;
    }

    /// <summary>
    /// Updates the icon and the tooltip, and shows notifications for state changes.
    /// </summary>
    private void Poll()
    {
        IReadOnlyList<VmStateChange> changes = _watcher.Update(
            _viewModel.VirtualMachines.Select(v => ($"{v.HostName}/{v.Id}", v.Name, v.State)));
        UpdateVisibility();

        if (changes.Count > 0 && !_window.IsVisible && _preferences.Current.NotifyStateChanges)
        {
            string text = changes.Count == 1 ? changes[0].Text : string.Join("\n", changes.Take(4).Select(c => c.Text));
            ShowNotification("Virtual machine state", text);
        }
    }

    /// <summary>
    /// Shows or hides the icon by the preferences, and sets the tooltip to the number of virtual machines that are on.
    /// </summary>
    private void UpdateVisibility()
    {
        int running = _viewModel.VirtualMachines.Count(v => v.State == VmState.Running);
        _icon.Visible = TrayPolicy.ShowIcon(_preferences.Current, running > 0, !_window.IsVisible);
        string text = running switch
        {
            0 => "Hyper-VMware",
            1 => "Hyper-VMware - 1 virtual machine is on",
            _ => $"Hyper-VMware - {running} virtual machines are on",
        };
        _icon.Text = text.Length <= MaxTooltipLength ? text : text[..MaxTooltipLength];
    }

    /// <summary>
    /// Shows a notification from the icon, when the icon shows.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The text.</param>
    private void ShowNotification(string title, string text)
    {
        if (_icon.Visible)
        {
            _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);
        }
    }

    /// <summary>
    /// Makes the items of the icon menu. The method runs each time the menu opens, so that the list of virtual machines is current.
    /// </summary>
    private void BuildMenu()
    {
        Forms.ContextMenuStrip menu = _icon.ContextMenuStrip!;
        foreach (Forms.ToolStripItem old in menu.Items.Cast<Forms.ToolStripItem>().ToList())
        {
            old.Dispose();
        }

        menu.Items.Clear();

        var open = new Forms.ToolStripMenuItem("&Open Hyper-VMware", null, (_, _) => _window.ShowFromBackground());
        _boldFont ??= new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
        open.Font = _boldFont;
        menu.Items.Add(open);
        menu.Items.Add(new Forms.ToolStripSeparator());

        var running = _viewModel.VirtualMachines.Where(v => v.State == VmState.Running).Take(15).ToList();
        menu.Items.Add(new Forms.ToolStripMenuItem(running.Count == 0 ? "No virtual machines are on" : "Powered-on virtual machines") { Enabled = false });
        foreach (VmItemViewModel vm in running)
        {
            string label = _viewModel.Hosts.Count > 1 ? $"{vm.Name} ({vm.HostName})" : vm.Name;
            menu.Items.Add(new Forms.ToolStripMenuItem(label.Replace("&", "&&"), null, (_, _) => _window.OpenVmFromBackground(vm)));
        }

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Check for &Updates...", null, (_, _) => _window.ShowUpdateCheck()) { Enabled = _preferences.Updates is not null });
        menu.Items.Add(new Forms.ToolStripMenuItem("&Preferences...", null, (_, _) => _window.ShowPreferences()));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("E&xit", null, (_, _) => _window.ExitApplication()));
    }

    /// <summary>
    /// Updates the icon after a change of the preferences.
    /// </summary>
    /// <param name="sender">The preferences.</param>
    /// <param name="e">Not used.</param>
    private void OnPreferencesChanged(object? sender, EventArgs e) => UpdateVisibility();

    /// <summary>
    /// Updates the icon after the window shows or hides.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private void OnWindowVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateVisibility();
}
