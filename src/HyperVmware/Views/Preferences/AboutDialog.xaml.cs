using System.Windows;
using System.Windows.Controls;
using HyperVmware.Services.Updates;
using HyperVmware.ViewModels.Preferences;

namespace HyperVmware.Views.Preferences;

/// <summary>
/// The About box: the version, the build data, the project links and the license notice.
/// </summary>
public partial class AboutDialog : Window
{
    private readonly BuildInfo _info;
    private readonly IUrlLauncher _launcher;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="info">The build and system data.</param>
    /// <param name="launcher">Opens the links.</param>
    public AboutDialog(BuildInfo info, IUrlLauncher launcher)
    {
        InitializeComponent();
        _info = info;
        _launcher = launcher;
        foreach ((string label, string value) in info.ToPairs())
        {
            AddRow(label, value);
        }
    }

    /// <summary>
    /// Adds one label and value row to the details grid.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="value">The value. The user can select and copy it.</param>
    private void AddRow(string label, string value)
    {
        int row = DetailsGrid.RowDefinitions.Count;
        DetailsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var labelBlock = new TextBlock { Text = label + ":", Style = (Style)FindResource("DetailLabel") };
        Grid.SetRow(labelBlock, row);
        DetailsGrid.Children.Add(labelBlock);

        var valueBox = new TextBox
        {
            Text = value,
            IsReadOnly = true,
            BorderThickness = new Thickness(0),
            Background = null,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 3, 0, 3),
        };
        Grid.SetRow(valueBox, row);
        Grid.SetColumn(valueBox, 1);
        DetailsGrid.Children.Add(valueBox);
    }

    /// <summary>
    /// Copies the build data to the clipboard as Markdown.
    /// </summary>
    /// <param name="sender">The Copy Details button.</param>
    /// <param name="e">Not used.</param>
    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_info.ToMarkdown());
            CopiedText.Text = "Copied.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Another program has the clipboard open.
            CopiedText.Text = "The clipboard is in use. Try again.";
        }
    }

    /// <summary>Opens the project home page.</summary>
    /// <param name="sender">The link.</param>
    /// <param name="e">Not used.</param>
    private void OnHomeClick(object sender, RoutedEventArgs e) => _launcher.Open(ProjectLinks.Home);

    /// <summary>Opens the Releases page.</summary>
    /// <param name="sender">The link.</param>
    /// <param name="e">Not used.</param>
    private void OnReleasesClick(object sender, RoutedEventArgs e) => _launcher.Open(ProjectLinks.Releases);

    /// <summary>Opens the documentation folder.</summary>
    /// <param name="sender">The link.</param>
    /// <param name="e">Not used.</param>
    private void OnDocsClick(object sender, RoutedEventArgs e) => _launcher.Open(ProjectLinks.Documentation);

    /// <summary>Opens the licensing terms (the AGPL-3.0-only license and the commercial license).</summary>
    /// <param name="sender">The link.</param>
    /// <param name="e">Not used.</param>
    private void OnLicenseClick(object sender, RoutedEventArgs e) => _launcher.Open(ProjectLinks.Licensing);

    /// <summary>Closes the dialog.</summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e) => Close();
}
