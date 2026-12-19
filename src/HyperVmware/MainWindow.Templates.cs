using System.Windows;
using System.Windows.Input;
using HyperVmware.Manage;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that turns template mode on and off (VM > Manage > Template Mode), and stops
/// the operations that template mode blocks. See <see cref="VmTemplateRules"/>.
/// </summary>
public partial class MainWindow
{
    /// <summary>Turns template mode on or off for the virtual machine of the command, after a confirmation.</summary>
    public static readonly RoutedUICommand TemplateModeCommand = new("Template Mode...", nameof(TemplateModeCommand), typeof(MainWindow));

    /// <summary>
    /// Asks the user to confirm, then turns template mode on or off. The library of the host keeps the value,
    /// and the library tree and the summary page show it.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnTemplateModeExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVm(e.OriginalSource) is not { } vm || _viewModel.Library.For(vm) is not { } library)
        {
            return;
        }

        bool turnOn = !vm.IsTemplate;
        if (MessageBox.Show(this, VmTemplateRules.ConfirmText(turnOn, vm.Name), "Template Mode",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            library.Library.SetTemplate(vm.Id, turnOn);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Shows a message and gives true when template mode blocks an operation on a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="title">The title of the message.</param>
    /// <returns>True when the operation must not run.</returns>
    private bool IsBlockedByTemplate(VmItemViewModel vm, TemplateGuardedOperation operation, string title)
    {
        if (VmTemplateRules.BlockReason(vm.IsTemplate, operation, vm.Name) is not { } reason)
        {
            return false;
        }

        MessageBox.Show(this, reason, title, MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }
}
