using System.Globalization;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.ViewModels.NewVm;

/// <summary>One label and value row on the "Ready to Create" page.</summary>
/// <param name="Label">The label, for example "Memory:".</param>
/// <param name="Value">The value, for example "4096 MB".</param>
public sealed record SummaryLine(string Label, string Value);

/// <summary>
/// The page "Ready to Create Virtual Machine": a summary of all the settings and the power-on option.
/// </summary>
public sealed class SummaryPageViewModel : WizardPageViewModel
{
    private IReadOnlyList<SummaryLine> _lines = Array.Empty<SummaryLine>();

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public SummaryPageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Ready to Create Virtual Machine";

    /// <inheritdoc />
    public override string Description => Draft.UseExistingDisk
        ? "Click Finish to create the virtual machine with the existing disk."
        : "Click Finish to create the virtual machine. Then you can install " + Draft.Profile.DisplayName + ".";

    /// <summary>The summary rows.</summary>
    public IReadOnlyList<SummaryLine> Lines
    {
        get => _lines;
        private set => SetProperty(ref _lines, value);
    }

    /// <summary>True to start the virtual machine after the creation. Only with an installer disc or an existing disk.</summary>
    public bool StartAfterCreate
    {
        get => Draft.StartAfterCreate;
        set => Draft.StartAfterCreate = value;
    }

    /// <summary>True when the power-on option is available.</summary>
    public bool CanStart => Draft.CanStart;

    /// <inheritdoc />
    public override void OnShown()
    {
        var lines = new List<SummaryLine>
        {
            new("Name:", Draft.Name.Trim()),
            new("Location:", HostPath.Combine(Draft.Location.Trim(), Draft.Name.Trim())),
            new("Host:", Wizard.HostName),
            new("Guest OS:", Draft.Detection?.VersionText ?? Draft.Profile.DisplayName),
            new("Installation:", InstallationText()),
            new("Hard disk:", Draft.UseExistingDisk ? $"{Draft.ExistingDiskPath.Trim()} (existing)" : $"{Draft.DiskGB} GB, dynamically expanding VHDX"),
            new("Memory:", string.Create(CultureInfo.CurrentCulture, $"{Draft.MemoryMB} MB{(Draft.DynamicMemory ? ", dynamic" : string.Empty)}")),
            new("Processors:", Draft.Processors.ToString(CultureInfo.CurrentCulture)),
            new("Network:", Draft.SwitchName is not { } network ? "Not connected"
                : Draft.LegacyNetworkAdapter && Draft.Generation == 1 ? network + " (legacy adapter)"
                : network),
            new("Firmware:", Draft.Generation == 2
                ? "Generation 2 (UEFI), Secure Boot " + (Draft.SecureBoot == SecureBootTemplate.Off ? "off" : "on")
                : "Generation 1 (BIOS)"),
            new("Virtual TPM:", Draft.HasVirtualTpm ? "On" : "Off"),
        };

        if (Draft.CompatibilityForOlderOperatingSystems)
        {
            lines.Add(new("Compatibility:", "Processor functions limited for an older operating system"));
        }

        if (Draft.IsEasyInstall)
        {
            lines.Add(new("Computer name:", Draft.ComputerName));
            lines.Add(new("User name:", Draft.UserName.Trim()));
            if (Draft.Profile.Family == GuestOsFamily.Windows)
            {
                lines.Add(new("Edition:", (Draft.Edition ?? Draft.Editions.FirstOrDefault())?.Name ?? "Selected by Setup"));
            }
        }

        Lines = lines;
        RefreshAll();
    }

    /// <inheritdoc />
    public override string? Validate() => null;

    /// <summary>
    /// Gives the text of the installation row.
    /// </summary>
    /// <returns>The text.</returns>
    private string InstallationText()
    {
        if (Draft.Source == InstallSource.Later)
        {
            return Draft.UseExistingDisk ? "None (starts from the existing disk)" : "Later (empty DVD drive)";
        }

        string iso = Draft.IsoPath.Trim();
        return Draft.IsEasyInstall ? $"Easy Install from {iso}" : $"From {iso}, in the console";
    }
}
