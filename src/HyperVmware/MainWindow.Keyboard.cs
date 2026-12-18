using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using HyperVmware.Displays;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the keyboard commands of the VM menu:
/// <list type="bullet">
/// <item>Type Clipboard Text types the text of the host clipboard on the keyboard of the guest, as the
/// "Type clipboard text" command of Hyper-V Virtual Machine Connection does. It works without the Guest Additions,
/// for example in a setup program or at a login prompt.</item>
/// <item>Send Key types a key combination that the host keeps for itself, for example Ctrl+Alt+F1, as the
/// VM > Send Key menu of VMware Workstation does.</item>
/// </list>
/// Both commands use the Hyper-V keyboard device, so they work in each session type and before the guest operating system starts.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Types the text of the host clipboard in the virtual machine of the open tab, or in the selected virtual machine.
    /// </summary>
    public static readonly RoutedUICommand TypeClipboardTextCommand = new("Type Clipboard Text", nameof(TypeClipboardTextCommand), typeof(MainWindow));

    /// <summary>
    /// Types a key combination in the virtual machine of the open tab, or in the selected virtual machine.
    /// The command parameter is the <see cref="GuestKeyCombo"/>.
    /// </summary>
    public static readonly RoutedUICommand SendKeyCommand = new("Send Key", nameof(SendKeyCommand), typeof(MainWindow));

    private bool _typingClipboard;

    /// <summary>
    /// Lets the command run when its virtual machine runs, is not shielded, has a connected host with an input service,
    /// and no other text is being typed.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnTypeClipboardTextCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = CanTypeInGuest(e.OriginalSource);
    }

    /// <summary>
    /// Lets a Send Key command run when its parameter is a key combination and the guest can get keys.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data. The parameter is the key combination.</param>
    private void OnSendKeyCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = e.Parameter is GuestKeyCombo && CanTypeInGuest(e.OriginalSource);
    }

    /// <summary>
    /// Types the key combination in the guest. When the host refuses the keys, a message tells the user.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data. The parameter is the key combination.</param>
    private async void OnSendKeyExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is not GuestKeyCombo combo || TargetVm(e.OriginalSource) is not { Host.Input: { } input } vm)
        {
            return;
        }

        if (!await input.SendKeyComboAsync(vm.Id, combo))
        {
            ShowKeyboardMessage(
                vm,
                $"Cannot send {combo.Name} to \"{vm.Name}\". The host did not accept the keys.",
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Gives true when the keyboard commands can type in the target virtual machine: it runs, it is not shielded,
    /// its host has an input service, and no clipboard text is being typed.
    /// </summary>
    /// <param name="source">The source element of the command.</param>
    /// <returns>True when the keyboard commands can run.</returns>
    private bool CanTypeInGuest(object? source)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        return _viewModel is not null
            && !_typingClipboard
            && TargetVm(source) is { IsShielded: false, State: VmState.Running, Host.Input: not null };
    }

    /// <summary>
    /// Reads the clipboard text and types it in the guest. When the clipboard has no text, or the keyboard
    /// cannot type some characters, a message tells the user.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private async void OnTypeClipboardTextExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVm(e.OriginalSource) is not { Host.Input: { } input } vm)
        {
            return;
        }

        GuestKeyboardText text = GuestKeyboardText.Plan(ReadClipboardText());
        if (text.IsEmpty)
        {
            ShowKeyboardMessage(
                vm,
                text.SkippedCount == 0
                    ? "The clipboard has no text. Copy some text, then try again."
                    : "The clipboard text has no characters that the guest keyboard can type. The keyboard types only ASCII characters.",
                MessageBoxImage.Information);
            return;
        }

        _typingClipboard = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            if (!await input.TypeTextAsync(vm.Id, text))
            {
                ShowKeyboardMessage(
                    vm,
                    $"Cannot type the text in \"{vm.Name}\". The host did not accept the keys. Make sure that the virtual machine runs, then try again.",
                    MessageBoxImage.Error);
            }
            else if (text.SkippedCount > 0)
            {
                ShowKeyboardMessage(
                    vm,
                    $"{text.SkippedCount} characters were not typed. The guest keyboard types only ASCII characters.",
                    MessageBoxImage.Information);
            }
        }
        finally
        {
            _typingClipboard = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Reads the text of the host clipboard. Another program can lock the clipboard for a short time:
    /// then the method gives null.
    /// </summary>
    /// <returns>The text, or null when the clipboard has no text or cannot be read.</returns>
    private static string? ReadClipboardText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    /// <summary>
    /// Shows a message about a keyboard command. When the virtual machine has a console, the message shows in a box
    /// at the bottom right of the console, as in VMware Workstation, and does not stop the work. Otherwise a message box shows.
    /// </summary>
    /// <param name="vm">The virtual machine of the command.</param>
    /// <param name="message">The message.</param>
    /// <param name="image">The icon: Error for an error, all other values for information.</param>
    private void ShowKeyboardMessage(VmItemViewModel vm, string message, MessageBoxImage image)
    {
        if (vm.Console is { } console)
        {
            console.ShowNotice(message, image == MessageBoxImage.Error ? NoticeSeverity.Error : NoticeSeverity.Info);
            return;
        }

        MessageBox.Show(this, message, "Hyper-VMware", MessageBoxButton.OK, image);
    }
}
