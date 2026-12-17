using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.ViewModels.NewVm;

/// <summary>
/// The page "Easy Install Information": the user account, the password and, for Windows,
/// the product key and the edition. The page shows only for an Easy Install.
/// </summary>
public sealed class EasyInstallPageViewModel : WizardPageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public EasyInstallPageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Easy Install Information";

    /// <inheritdoc />
    public override string Description => IsWindows
        ? "This is used to install " + Draft.Profile.DisplayName + "."
        : "This is used to make your user account in " + Draft.Profile.DisplayName + ".";

    /// <inheritdoc />
    public override bool IsShown => Draft.IsEasyInstall;

    /// <summary>True for a Windows guest: the page shows the key, the edition and the logon option.</summary>
    public bool IsWindows => Draft.Profile.Family == GuestOsFamily.Windows;

    /// <summary>The Windows product key. Optional.</summary>
    public string ProductKey
    {
        get => Draft.ProductKey;
        set => Draft.ProductKey = value;
    }

    /// <summary>The editions to select.</summary>
    public IReadOnlyList<WindowsEdition> Editions => Draft.Editions;

    /// <summary>The selected edition.</summary>
    public WindowsEdition? SelectedEdition
    {
        get => Draft.Edition ?? Draft.Editions.FirstOrDefault();
        set => Draft.Edition = value;
    }

    /// <summary>The full name of the user.</summary>
    public string FullName
    {
        get => Draft.FullName;
        set
        {
            Draft.FullName = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The account name.</summary>
    public string UserName
    {
        get => Draft.UserName;
        set => Draft.UserName = value;
    }

    /// <summary>The password. The view sets it from its password box.</summary>
    public string Password
    {
        get => Draft.Password;
        set => Draft.Password = value;
    }

    /// <summary>The password again. The view sets it from its password box.</summary>
    public string ConfirmPassword
    {
        get => Draft.ConfirmPassword;
        set => Draft.ConfirmPassword = value;
    }

    /// <summary>True to log on automatically one time after the installation (Windows).</summary>
    public bool AutoLogon
    {
        get => Draft.AutoLogon;
        set => Draft.AutoLogon = value;
    }

    /// <summary>The note about the password storage in the answer files.</summary>
    public string SecurityNote => IsWindows
        ? "The answer disc keeps the password in an encoded form that is not encryption. Delete the answer disc after the installation."
        : "The answer disc keeps only a SHA-512 hash of the password.";

    /// <inheritdoc />
    public override void OnShown() => RefreshAll();

    /// <inheritdoc />
    public override string? Validate() => Draft.ValidateEasyInstall();
}
