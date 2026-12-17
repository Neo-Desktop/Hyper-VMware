using System.Windows.Controls;

namespace HyperVmware.Views;

/// <summary>
/// The common bottom part of the Export and Import dialogs: progress, step text, error and buttons.
/// </summary>
public partial class TransferFooter : UserControl
{
    /// <summary>
    /// Makes the footer.
    /// </summary>
    public TransferFooter()
    {
        InitializeComponent();
    }
}
