namespace HyperVmware.ViewModels.NewVm;

/// <summary>
/// The page that shows the creation steps after the user clicks Finish.
/// </summary>
public sealed class ProgressPageViewModel : WizardPageViewModel
{
    private string _stepText = "Preparing...";
    private double _percent;
    private string? _resultText;
    private bool _failed;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public ProgressPageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Creating the Virtual Machine";

    /// <inheritdoc />
    public override string Description => "Hyper-VMware creates the virtual machine on " + Wizard.HostName + ".";

    /// <summary>The text of the current step.</summary>
    public string StepText
    {
        get => _stepText;
        set => SetProperty(ref _stepText, value);
    }

    /// <summary>The progress in percent.</summary>
    public double Percent
    {
        get => _percent;
        set => SetProperty(ref _percent, value);
    }

    /// <summary>The result: an error or a warning. Null while the creation runs or after a success without warning.</summary>
    public string? ResultText
    {
        get => _resultText;
        set
        {
            if (SetProperty(ref _resultText, value))
            {
                OnPropertyChanged(nameof(HasResult));
            }
        }
    }

    /// <summary>True when <see cref="ResultText"/> has a value.</summary>
    public bool HasResult => !string.IsNullOrEmpty(_resultText);

    /// <summary>True when the creation failed. The result text is then an error.</summary>
    public bool Failed
    {
        get => _failed;
        set => SetProperty(ref _failed, value);
    }

    /// <inheritdoc />
    public override string? Validate() => null;
}
