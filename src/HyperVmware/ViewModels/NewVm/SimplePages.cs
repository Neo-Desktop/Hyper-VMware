using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.ViewModels.NewVm;

/// <summary>
/// The page "Name the Virtual Machine": the name and the folder on the host.
/// </summary>
public sealed class NamePageViewModel : WizardPageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public NamePageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Name the Virtual Machine";

    /// <inheritdoc />
    public override string Description => "What name do you want for this virtual machine?";

    /// <summary>The virtual machine name.</summary>
    public string Name
    {
        get => Draft.Name;
        set
        {
            Draft.Name = value;
            Wizard.NameEdited = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FolderText));
        }
    }

    /// <summary>The parent folder on the host.</summary>
    public string Location
    {
        get => Draft.Location;
        set
        {
            Draft.Location = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FolderText));
        }
    }

    /// <summary>The text that shows the folder of the new virtual machine.</summary>
    public string FolderText => $"The files go into {Location.TrimEnd('\\')}\\{Name.Trim()} on {Wizard.HostName}.";

    /// <inheritdoc />
    public override void OnShown() => RefreshAll();

    /// <inheritdoc />
    public override string? Validate() => Draft.ValidateName() ?? Wizard.ValidateUniqueName();
}

/// <summary>
/// The page "Select a Disk": a new virtual hard disk with a maximum size, or a virtual hard disk that is already on the host.
/// </summary>
public sealed class DiskPageViewModel : WizardPageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public DiskPageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Select a Disk";

    /// <inheritdoc />
    public override string Description => "Which virtual hard disk do you want to use?";

    /// <summary>True to make a new virtual hard disk.</summary>
    public bool CreateNew
    {
        get => !UseExisting;
        set => UseExisting = !value;
    }

    /// <summary>True to use a virtual hard disk that is already on the host.</summary>
    public bool UseExisting
    {
        get => Draft.UseExistingDisk;
        set
        {
            Draft.UseExistingDisk = value;
            RefreshAll();
        }
    }

    /// <summary>The path of the existing virtual hard disk on the host.</summary>
    public string ExistingPath
    {
        get => Draft.ExistingDiskPath;
        set
        {
            Draft.ExistingDiskPath = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The maximum disk size in gigabytes.</summary>
    public int DiskGB
    {
        get => Draft.DiskGB;
        set => Draft.DiskGB = value;
    }

    /// <summary>The recommended size for the operating system.</summary>
    public string RecommendedText => $"Recommended size for {Draft.Profile.DisplayName}: {Draft.Profile.DiskGB} GB";

    /// <inheritdoc />
    public override void OnShown() => RefreshAll();

    /// <inheritdoc />
    public override string? Validate() => Draft.ValidateDisk();
}

/// <summary>
/// The page "Customize Hardware": memory, processors, network, generation and Secure Boot.
/// </summary>
public sealed class HardwarePageViewModel : WizardPageViewModel
{
    /// <summary>The list item for no network adapter.</summary>
    public const string NotConnected = "(Not connected)";

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public HardwarePageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Customize Hardware";

    /// <inheritdoc />
    public override string Description => "The recommended values for " + Draft.Profile.DisplayName + " are set. You can change them.";

    /// <summary>The startup memory in megabytes.</summary>
    public int MemoryMB
    {
        get => Draft.MemoryMB;
        set => Draft.MemoryMB = value;
    }

    /// <summary>True to use dynamic memory.</summary>
    public bool DynamicMemory
    {
        get => Draft.DynamicMemory;
        set => Draft.DynamicMemory = value;
    }

    /// <summary>The number of virtual processors.</summary>
    public int Processors
    {
        get => Draft.Processors;
        set => Draft.Processors = value;
    }

    /// <summary>The text with the processor limit.</summary>
    public string ProcessorLimitText => $"The maximum is {Draft.MaxProcessors} for this host and generation.";

    /// <summary>The network choices: "(Not connected)" and the switches of the host.</summary>
    public IReadOnlyList<string> Networks => new[] { NotConnected }.Concat(Wizard.Switches).ToList();

    /// <summary>The selected network.</summary>
    public string SelectedNetwork
    {
        get => Draft.SwitchName ?? NotConnected;
        set => Draft.SwitchName = value == NotConnected ? null : value;
    }

    /// <summary>True to add the network adapter as a legacy (emulated) adapter. Only generation 1 uses it.</summary>
    public bool LegacyNetworkAdapter
    {
        get => Draft.LegacyNetworkAdapter;
        set => Draft.LegacyNetworkAdapter = value;
    }

    /// <summary>True to limit the processor functions for an older operating system such as Windows NT 4.0.</summary>
    public bool CompatibilityForOlderOperatingSystems
    {
        get => Draft.CompatibilityForOlderOperatingSystems;
        set => Draft.CompatibilityForOlderOperatingSystems = value;
    }

    /// <summary>True for generation 2 (UEFI).</summary>
    public bool IsGeneration2
    {
        get => Draft.Generation == 2;
        set
        {
            Draft.Generation = value ? 2 : 1;
            RefreshAll();
        }
    }

    /// <summary>True for generation 1 (BIOS).</summary>
    public bool IsGeneration1
    {
        get => !IsGeneration2;
        set => IsGeneration2 = !value;
    }

    /// <summary>True to add a virtual TPM (generation 2).</summary>
    public bool VirtualTpm
    {
        get => Draft.HasVirtualTpm;
        set
        {
            Draft.VirtualTpm = value;
            OnPropertyChanged();
        }
    }

    /// <summary>True when the user can select a virtual TPM.</summary>
    public bool CanUseTpm => Draft.CanUseTpm;

    /// <summary>The text next to the TPM check box: why the TPM is not available, or what it is for.</summary>
    public string TpmText => !Draft.TpmSupported
        ? "This host cannot make a key protector for a TPM."
        : IsGeneration2 ? "Windows 11 needs a TPM." : "A TPM needs generation 2.";

    /// <summary>True when Secure Boot is on (generation 2).</summary>
    public bool SecureBootEnabled
    {
        get => Draft.SecureBoot != SecureBootTemplate.Off;
        set
        {
            Draft.SecureBoot = !value
                ? SecureBootTemplate.Off
                : Draft.Profile.Family == GuestOsFamily.Windows ? SecureBootTemplate.MicrosoftWindows : SecureBootTemplate.MicrosoftUefiCertificateAuthority;
            OnPropertyChanged();
        }
    }

    /// <inheritdoc />
    public override void OnShown() => RefreshAll();

    /// <inheritdoc />
    public override string? Validate() => Draft.ValidateHardware();
}
