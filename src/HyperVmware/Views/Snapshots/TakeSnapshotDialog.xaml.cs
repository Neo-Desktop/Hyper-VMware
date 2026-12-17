using System.Windows;
using HyperVmware.ViewModels.Snapshots;

namespace HyperVmware.Views.Snapshots;

/// <summary>
/// The VMware-style "Take Snapshot" dialog: a name and a description for a new checkpoint.
/// </summary>
public partial class TakeSnapshotDialog : Window
{
    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The text above the fields.</param>
    /// <param name="defaultName">The name to show first. It is selected, so that the user can type over it.</param>
    public TakeSnapshotDialog(string title, string message, string defaultName)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        NameBox.Text = defaultName;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>The name and the description that the user typed. Null until the user clicks the OK button.</summary>
    public SnapshotDetails? Result { get; private set; }

    /// <summary>
    /// Keeps the values and closes the dialog. An empty name keeps the dialog open.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            NameBox.Focus();
            return;
        }

        Result = new SnapshotDetails(NameBox.Text.Trim(), NotesBox.Text);
        DialogResult = true;
    }
}
