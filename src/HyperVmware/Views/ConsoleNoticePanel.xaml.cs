using System.Windows;
using System.Windows.Controls;
using HyperVmware.Displays;

namespace HyperVmware.Views;

/// <summary>
/// The list of message boxes in the bottom-right corner of the console. Each box has a close button.
/// </summary>
public partial class ConsoleNoticePanel : UserControl
{
    /// <summary>
    /// Makes the panel.
    /// </summary>
    public ConsoleNoticePanel()
    {
        InitializeComponent();
    }

    /// <summary>The messages to show. Null shows nothing.</summary>
    public ConsoleNoticeList? Notices
    {
        get => Items.ItemsSource as ConsoleNoticeList;
        set => Items.ItemsSource = value;
    }

    /// <summary>
    /// Removes the message of the clicked close button.
    /// </summary>
    /// <param name="sender">The close button. Its command parameter is the message.</param>
    /// <param name="e">Not used.</param>
    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.CommandParameter is ConsoleNotice notice)
        {
            Notices?.Remove(notice);
        }
    }
}
