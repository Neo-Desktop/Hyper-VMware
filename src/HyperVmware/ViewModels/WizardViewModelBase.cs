namespace HyperVmware.ViewModels;

/// <summary>
/// One page of a wizard: the title and the subtitle in the header band, as in the VMware Workstation wizards.
/// </summary>
/// <param name="Title">The page title, for example "Clone Type".</param>
/// <param name="Subtitle">The question of the page, for example "How do you want to clone this virtual machine?".</param>
public sealed record WizardPage(string Title, string Subtitle);

/// <summary>
/// The base class of the view models of multi-page wizards that end with one long operation, for example the
/// Clone Virtual Machine Wizard. It moves between the pages with Back and Next. On the last page, the start
/// command of <see cref="OperationDialogViewModelBase"/> is the Finish button.
/// </summary>
public abstract class WizardViewModelBase : OperationDialogViewModelBase
{
    private int _pageIndex;

    /// <summary>
    /// Makes the base view model on the first page.
    /// </summary>
    protected WizardViewModelBase()
    {
        BackCommand = new RelayCommand(_ => PageIndex--, _ => IsEditable && PageIndex > 0);
        NextCommand = new RelayCommand(_ => PageIndex++, _ => IsEditable && !IsLastPage && CanLeavePage(PageIndex));
    }

    /// <summary>The pages of the wizard, in order. The list must not change.</summary>
    public abstract IReadOnlyList<WizardPage> Pages { get; }

    /// <summary>Goes to the previous page.</summary>
    public RelayCommand BackCommand { get; }

    /// <summary>Goes to the next page when the current page is complete.</summary>
    public RelayCommand NextCommand { get; }

    /// <summary>The number of the current page, from 0.</summary>
    public int PageIndex
    {
        get => _pageIndex;
        set
        {
            int page = Math.Clamp(value, 0, Pages.Count - 1);
            if (SetProperty(ref _pageIndex, page))
            {
                OnPropertyChanged(nameof(CurrentPage));
                OnPropertyChanged(nameof(IsLastPage));
                OnPropertyChanged(nameof(IsNotLastPage));
                OnPageEntered(page);
            }
        }
    }

    /// <summary>The current page.</summary>
    public WizardPage CurrentPage => Pages[_pageIndex];

    /// <summary>True on the last page. Then the wizard shows Finish in place of Next.</summary>
    public bool IsLastPage => _pageIndex == Pages.Count - 1;

    /// <summary>True on all pages except the last page. Then the wizard shows Next.</summary>
    public bool IsNotLastPage => !IsLastPage;

    /// <summary>The text of the start button.</summary>
    public override string StartText => "_Finish";

    /// <summary>True when the settings of all pages are sufficient to finish.</summary>
    protected abstract bool CanFinish { get; }

    /// <inheritdoc />
    protected sealed override bool CanStart => IsLastPage && CanFinish;

    /// <summary>
    /// Gives true when the user can go from a page to the next page. The default is true.
    /// </summary>
    /// <param name="pageIndex">The number of the page, from 0.</param>
    /// <returns>True when the page is complete.</returns>
    protected virtual bool CanLeavePage(int pageIndex) => true;

    /// <summary>
    /// Is called when a page becomes the current page. The default does nothing.
    /// </summary>
    /// <param name="pageIndex">The number of the page, from 0.</param>
    protected virtual void OnPageEntered(int pageIndex)
    {
    }
}
