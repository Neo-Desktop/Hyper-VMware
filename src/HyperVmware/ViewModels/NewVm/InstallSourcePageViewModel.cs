using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.ViewModels.NewVm;

/// <summary>
/// The page "Guest Operating System Installation": the installer disc image or "install later",
/// the detected operating system and the Easy Install choice.
/// </summary>
public sealed class InstallSourcePageViewModel : WizardPageViewModel
{
    private CancellationTokenSource? _detection;
    private string _detectionText = string.Empty;
    private bool _isDetecting;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="wizard">The wizard.</param>
    public InstallSourcePageViewModel(NewVmWizardViewModel wizard)
        : base(wizard)
    {
    }

    /// <inheritdoc />
    public override string Title => "Guest Operating System Installation";

    /// <inheritdoc />
    public override string Description => "A virtual machine is like a physical computer. It needs an operating system. How will you install the guest operating system?";

    /// <summary>True when the installer is a disc image.</summary>
    public bool IsDiscImage
    {
        get => Draft.Source == InstallSource.DiscImage;
        set
        {
            Draft.Source = value ? InstallSource.DiscImage : InstallSource.Later;
            RefreshAll();
        }
    }

    /// <summary>True when the user installs the operating system later.</summary>
    public bool IsLater
    {
        get => !IsDiscImage;
        set => IsDiscImage = !value;
    }

    /// <summary>The disc image path on the host. A change starts the detection.</summary>
    public string IsoPath
    {
        get => Draft.IsoPath;
        set
        {
            if (Draft.IsoPath != value)
            {
                Draft.IsoPath = value;
                OnPropertyChanged();
                _ = DetectAsync(value);
            }
        }
    }

    /// <summary>The detection result text, for example "Ubuntu-Server 24.04.1 LTS amd64 detected.".</summary>
    public string DetectionText
    {
        get => _detectionText;
        private set
        {
            if (SetProperty(ref _detectionText, value))
            {
                OnPropertyChanged(nameof(HasDetectionText));
            }
        }
    }

    /// <summary>True when <see cref="DetectionText"/> has a value.</summary>
    public bool HasDetectionText => _detectionText.Length > 0;

    /// <summary>True while the wizard reads the disc image.</summary>
    public bool IsDetecting
    {
        get => _isDetecting;
        private set => SetProperty(ref _isDetecting, value);
    }

    /// <summary>The operating systems that the user can select.</summary>
    public IReadOnlyList<GuestOsProfile> Profiles => GuestOsCatalog.All;

    /// <summary>The selected operating system.</summary>
    public GuestOsProfile SelectedProfile
    {
        get => Draft.Profile;
        set
        {
            if (value is not null && !ReferenceEquals(Draft.Profile, value))
            {
                Draft.Profile = value;
                Draft.UseEasyInstall = value.SupportsEasyInstall;
                Wizard.SuggestName();
                RefreshAll();
            }
        }
    }

    /// <summary>True when the user wants Easy Install.</summary>
    public bool UseEasyInstall
    {
        get => Draft.UseEasyInstall && CanUseEasyInstall;
        set
        {
            Draft.UseEasyInstall = value;
            RefreshAll();
        }
    }

    /// <summary>True when Easy Install is possible for the selection.</summary>
    public bool CanUseEasyInstall => IsDiscImage && Draft.Profile.SupportsEasyInstall;

    /// <summary>The text under the Easy Install check box.</summary>
    public string EasyInstallText => !IsDiscImage
        ? "Install the operating system later, or select an existing disk on a later page."
        : Draft.Profile.SupportsEasyInstall
            ? "This operating system can use Easy Install. Easy Install installs it without questions."
            : $"Easy Install is not available for {Draft.Profile.DisplayName}. You install the operating system in the console.";

    /// <inheritdoc />
    public override string? Validate() => IsDetecting ? "Wait until the disc image is read." : Draft.ValidateInstallSource();

    /// <summary>
    /// Reads the disc image and selects the detected operating system. A new path cancels an older detection.
    /// </summary>
    /// <param name="path">The disc image path.</param>
    /// <returns>A task that completes when the detection is done.</returns>
    private async Task DetectAsync(string path)
    {
        _detection?.Cancel();
        var cts = new CancellationTokenSource();
        _detection = cts;
        Draft.Detection = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            DetectionText = string.Empty;
            return;
        }

        IsDetecting = true;
        DetectionText = "Reading the disc image...";
        try
        {
            // A short delay, so that typing a path does not read the disc at each key.
            await Task.Delay(300, cts.Token);
            GuestOsDetection? detection = await Wizard.Provisioner.InspectIsoAsync(path.Trim(), cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            if (detection is null)
            {
                DetectionText = "The file is not a disc image. Select an ISO file.";
                return;
            }

            Draft.Detection = detection;
            Draft.Profile = detection.Profile;
            Draft.UseEasyInstall = detection.Profile.SupportsEasyInstall;
            Wizard.SuggestName();
            DetectionText = detection.Profile.SupportsEasyInstall
                ? $"{detection.VersionText} detected. This operating system will use Easy Install."
                : $"{detection.VersionText} detected ({detection.Profile.DisplayName}).";
        }
        catch (OperationCanceledException)
        {
            // A newer path replaced this one.
        }
        catch (ProvisioningException ex)
        {
            if (!cts.IsCancellationRequested)
            {
                DetectionText = ex.Message;
            }
        }
        finally
        {
            if (ReferenceEquals(_detection, cts))
            {
                IsDetecting = false;
            }

            RefreshAll();
        }
    }
}
