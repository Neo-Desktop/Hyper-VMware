namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the "Home" tab. The tab shows the start tiles and the list of all virtual machines.
/// </summary>
public sealed class HomeTabViewModel
{
    /// <summary>
    /// Makes the Home tab view model.
    /// </summary>
    /// <param name="main">The main view model that owns the virtual machine list.</param>
    public HomeTabViewModel(MainViewModel main)
    {
        Main = main;
    }

    /// <summary>The main view model.</summary>
    public MainViewModel Main { get; }

    /// <summary>The tab header text.</summary>
    public string Header => "Home";

    /// <summary>The Segoe icon glyph for the tab header.</summary>
    public string TabGlyph => "\uE80F";

    /// <summary>False, because the Home tab cannot close.</summary>
    public bool IsClosable => false;
}
