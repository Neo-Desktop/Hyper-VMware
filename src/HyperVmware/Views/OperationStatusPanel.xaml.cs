using System.Windows.Controls;

namespace HyperVmware.Views;

/// <summary>
/// The progress, the step text and the error of a long operation. The Export and Import dialogs
/// (through <see cref="TransferFooter"/>) and the Clone wizard use it.
/// </summary>
public partial class OperationStatusPanel : UserControl
{
    /// <summary>
    /// Makes the panel.
    /// </summary>
    public OperationStatusPanel()
    {
        InitializeComponent();
    }
}
