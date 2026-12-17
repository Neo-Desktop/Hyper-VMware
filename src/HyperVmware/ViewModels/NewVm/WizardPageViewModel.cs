using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.ViewModels.NewVm;

/// <summary>
/// The base class of the pages of the New Virtual Machine wizard. A page shows a part of
/// <see cref="NewVmDraft"/> and checks it before the wizard goes to the next page.
/// </summary>
public abstract class WizardPageViewModel : ObservableObject
{
    /// <summary>
    /// Makes a page.
    /// </summary>
    /// <param name="wizard">The wizard that owns the page.</param>
    protected WizardPageViewModel(NewVmWizardViewModel wizard)
    {
        Wizard = wizard;
    }

    /// <summary>The wizard that owns the page.</summary>
    public NewVmWizardViewModel Wizard { get; }

    /// <summary>The page title in the header band, for example "Name the Virtual Machine".</summary>
    public abstract string Title { get; }

    /// <summary>The question under the title, for example "What name do you want for this virtual machine?".</summary>
    public abstract string Description { get; }

    /// <summary>True when the wizard shows this page. The default is always.</summary>
    public virtual bool IsShown => true;

    /// <summary>The wizard data.</summary>
    protected NewVmDraft Draft => Wizard.Draft;

    /// <summary>
    /// Checks the page.
    /// </summary>
    /// <returns>The error text, or null when the wizard can go to the next page.</returns>
    public abstract string? Validate();

    /// <summary>
    /// Updates the page from the draft. The wizard calls this method each time the page shows.
    /// </summary>
    public virtual void OnShown()
    {
    }

    /// <summary>
    /// Sends change events for all the properties, after the draft changed on another page.
    /// </summary>
    protected void RefreshAll() => OnPropertyChanged(string.Empty);
}
