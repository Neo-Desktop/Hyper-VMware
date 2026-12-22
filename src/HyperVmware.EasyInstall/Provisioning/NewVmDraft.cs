using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>How the guest operating system gets installed.</summary>
public enum InstallSource
{
    /// <summary>From an installer disc image (ISO file).</summary>
    DiscImage,

    /// <summary>Later. The virtual machine gets an empty disk and an empty DVD drive.</summary>
    Later,
}

/// <summary>
/// The data of the New Virtual Machine wizard while the user goes through the pages.
/// Each page has a validation method. <see cref="BuildPlan"/> makes the final plan.
/// </summary>
/// <remarks>The class has no UI types, so that the tests can check the wizard rules on Linux.</remarks>
public sealed class NewVmDraft
{
    /// <summary>The file types of an existing virtual hard disk. A VHD Set (.vhds) is only for a guest cluster.</summary>
    private static readonly string[] DiskExtensions = { ".vhdx", ".vhd", ".avhdx", ".avhd" };

    private GuestOsProfile _profile = GuestOsCatalog.Windows11;

    /// <summary>
    /// Makes a draft with the profile defaults of Windows 11.
    /// </summary>
    public NewVmDraft()
    {
        ApplyProfileDefaults();
    }

    /// <summary>How the operating system gets installed.</summary>
    public InstallSource Source { get; set; } = InstallSource.DiscImage;

    /// <summary>The installer disc image on the host.</summary>
    public string IsoPath { get; set; } = string.Empty;

    /// <summary>The result of the detection on <see cref="IsoPath"/>. Null before the detection or for no disc.</summary>
    public GuestOsDetection? Detection { get; set; }

    /// <summary>
    /// The guest operating system. A change applies the recommended hardware of the new profile.
    /// </summary>
    public GuestOsProfile Profile
    {
        get => _profile;
        set
        {
            if (!ReferenceEquals(_profile, value))
            {
                _profile = value;
                ApplyProfileDefaults();
            }
        }
    }

    /// <summary>True when the user wants Easy Install. <see cref="IsEasyInstall"/> tells if it applies.</summary>
    public bool UseEasyInstall { get; set; } = true;

    /// <summary>True when the wizard will do an Easy Install.</summary>
    public bool IsEasyInstall => UseEasyInstall && Source == InstallSource.DiscImage && Profile.SupportsEasyInstall;

    /// <summary>The editions to show on the Easy Install page: the editions on the disc, or the profile editions.</summary>
    public IReadOnlyList<WindowsEdition> Editions =>
        Detection is { } d && ReferenceEquals(d.Profile, Profile) ? d.Editions : Profile.Editions;

    /// <summary>The full name of the user.</summary>
    public string FullName { get; set; } = string.Empty;

    /// <summary>The account name of the user.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The password.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>The password again, to find typing errors.</summary>
    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>The Windows product key. Empty for none.</summary>
    public string ProductKey { get; set; } = string.Empty;

    /// <summary>The Windows edition. Null to use the first edition.</summary>
    public WindowsEdition? Edition { get; set; }

    /// <summary>True to log on to Windows automatically one time.</summary>
    public bool AutoLogon { get; set; } = true;

    /// <summary>The language, keyboard and time zone of the guest.</summary>
    public GuestLocale Locale { get; set; } = GuestLocale.Default;

    /// <summary>The virtual machine name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The parent folder on the host.</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>The size of the virtual hard disk in gigabytes.</summary>
    public int DiskGB { get; set; }

    /// <summary>True to use a virtual hard disk that is already on the host. False to make a new disk.</summary>
    public bool UseExistingDisk { get; set; }

    /// <summary>The path of the existing virtual hard disk on the host.</summary>
    public string ExistingDiskPath { get; set; } = string.Empty;

    /// <summary>The startup memory in megabytes.</summary>
    public int MemoryMB { get; set; }

    /// <summary>True to use dynamic memory.</summary>
    public bool DynamicMemory { get; set; }

    /// <summary>The number of virtual processors.</summary>
    public int Processors { get; set; }

    /// <summary>The Windows version and the processors of the host.</summary>
    public HostPlatform Platform { get; set; } = HostPlatform.Unknown;

    /// <summary>The Hyper-V limits for the selected generation on the host.</summary>
    public VmLimits Limits => VmLimits.For(Generation, Platform.Build);

    /// <summary>The maximum number of processors for the selected generation on the host.</summary>
    public int MaxProcessors => Platform.MaxProcessorsFor(Generation);

    /// <summary>The switch for the network adapter. Null for no network.</summary>
    public string? SwitchName { get; set; }

    /// <summary>True to add the network adapter as a legacy (emulated) adapter. Only generation 1 uses it.</summary>
    public bool LegacyNetworkAdapter { get; set; }

    /// <summary>True to limit the processor functions for an older operating system such as Windows NT 4.0.</summary>
    public bool CompatibilityForOlderOperatingSystems { get; set; }

    /// <summary>The generation: 1 or 2.</summary>
    public int Generation { get; set; }

    /// <summary>The Secure Boot template (generation 2).</summary>
    public SecureBootTemplate SecureBoot { get; set; }

    /// <summary>True when the host can add a virtual TPM.</summary>
    public bool TpmSupported { get; set; } = true;

    /// <summary>True when the user wants a virtual TPM. <see cref="HasVirtualTpm"/> tells if the virtual machine gets one.</summary>
    public bool VirtualTpm { get; set; }

    /// <summary>True when a virtual TPM is possible: the host supports it and the generation is 2.</summary>
    public bool CanUseTpm => TpmSupported && Generation == 2;

    /// <summary>True when the virtual machine gets a virtual TPM.</summary>
    public bool HasVirtualTpm => VirtualTpm && CanUseTpm;

    /// <summary>True to start the virtual machine after the creation.</summary>
    public bool StartAfterCreate { get; set; } = true;

    /// <summary>True when the virtual machine has something to start from: an installer disc or an existing disk.</summary>
    public bool CanStart => Source == InstallSource.DiscImage || UseExistingDisk;

    /// <summary>
    /// The computer name for the guest: made from the virtual machine name with the rules of the family.
    /// </summary>
    public string ComputerName => NameRules.MakeComputerName(
        Name,
        Profile.Family == GuestOsFamily.Windows ? NameRules.MaxWindowsComputerName : NameRules.MaxLinuxHostName);

    /// <summary>
    /// Sets the hardware to the recommended values of <see cref="Profile"/>.
    /// </summary>
    public void ApplyProfileDefaults()
    {
        MemoryMB = Profile.MemoryMB;
        DiskGB = Profile.DiskGB;
        Generation = Profile.Generation;
        Processors = Math.Min(Profile.Processors, MaxProcessors);
        VirtualTpm = Profile.NeedsWindows11Hardware;
        SecureBoot = Profile.SecureBoot;
        LegacyNetworkAdapter = Profile.NeedsLegacyNetworkAdapter;
        CompatibilityForOlderOperatingSystems = Profile.NeedsProcessorCompatibility;
        DynamicMemory = false;
        Edition = null;
    }

    /// <summary>
    /// Checks the "Guest Operating System Installation" page.
    /// </summary>
    /// <returns>The error text, or null when the page is good.</returns>
    public string? ValidateInstallSource()
    {
        if (Source == InstallSource.DiscImage && !HostPath.IsFullPath(IsoPath.Trim()))
        {
            return "Select an installer disc image (ISO file), or select \"I will install the operating system later\".";
        }

        return null;
    }

    /// <summary>
    /// Checks the "Easy Install Information" page. The page shows only for an Easy Install.
    /// </summary>
    /// <returns>The error text, or null when the page is good.</returns>
    public string? ValidateEasyInstall()
    {
        if (!IsEasyInstall)
        {
            return null;
        }

        if (Password != ConfirmPassword)
        {
            return "The passwords are not the same.";
        }

        AnswerFileGenerator generator = AnswerFileGenerator.For(Profile.Family)!;
        // The computer name comes from the virtual machine name on a later page. It is always valid.
        IReadOnlyList<string> errors = generator.Validate(MakeAnswerContext("GUEST"));
        return errors.FirstOrDefault();
    }

    /// <summary>
    /// Checks the "Name the Virtual Machine" page. With Easy Install, the name must also make a valid computer name.
    /// </summary>
    /// <returns>The error text, or null when the page is good.</returns>
    public string? ValidateName()
    {
        if (!HostPath.IsValidName(Name))
        {
            return "Type a virtual machine name with 1 to 100 characters, without \\ / : * ? \" < > |.";
        }

        if (!HostPath.IsFullPath(Location.Trim()))
        {
            return "Type a full folder path on the host, for example D:\\Virtual Machines.";
        }

        return null;
    }

    /// <summary>
    /// Checks the "Select a Disk" page.
    /// </summary>
    /// <returns>The error text, or null when the page is good.</returns>
    public string? ValidateDisk()
    {
        if (!UseExistingDisk)
        {
            return DiskGB is < 1 or > 65536 ? "Type a disk size from 1 GB to 65536 GB." : null;
        }

        string path = ExistingDiskPath.Trim();
        if (!HostPath.IsFullPath(path) || !DiskExtensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
        {
            return "Select a virtual hard disk file on the host (.vhdx, .vhd, .avhdx or .avhd).";
        }

        // The answer file erases disk 0. An existing disk must not lose its data.
        return IsEasyInstall
            ? "Easy Install erases the disk. Go back and clear \"Use Easy Install\", or make a new virtual hard disk."
            : null;
    }

    /// <summary>
    /// Checks the "Hardware" page.
    /// </summary>
    /// <returns>The error text, or null when the page is good.</returns>
    public string? ValidateHardware()
    {
        if (MemoryMB < VmLimits.MinMemoryMB || MemoryMB > Limits.MaxMemoryMB || MemoryMB % 2 != 0)
        {
            return $"Type an even memory size from {VmLimits.MinMemoryMB} MB to {Limits.MaxMemoryMB} MB.";
        }

        if (Processors < 1 || Processors > MaxProcessors)
        {
            return $"Type a number of processors from 1 to {MaxProcessors}.";
        }

        if (Generation is not (1 or 2))
        {
            return "Select generation 1 or generation 2.";
        }

        if (Profile.IsLegacy && Generation != 1)
        {
            return $"{Profile.DisplayName} starts only from BIOS firmware. Select generation 1.";
        }

        if (Profile.IsLegacy && DynamicMemory)
        {
            return $"{Profile.DisplayName} cannot use dynamic memory. Clear \"Dynamic memory\".";
        }

        return null;
    }

    /// <summary>
    /// Makes the plan of the new virtual machine, with the answer disc for an Easy Install.
    /// </summary>
    /// <param name="passwordSalt">The salt for the Linux password hash. Null for a random salt.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentException">A page has an error. The message tells the error.</exception>
    public NewVmPlan BuildPlan(string? passwordSalt = null)
    {
        string? error = ValidateInstallSource() ?? ValidateEasyInstall() ?? ValidateName() ?? ValidateDisk() ?? ValidateHardware();
        if (error is not null)
        {
            throw new ArgumentException(error);
        }

        AnswerMedia? answer = null;
        if (IsEasyInstall)
        {
            AnswerContext context = MakeAnswerContext(ComputerName) with { PasswordSalt = passwordSalt };
            answer = AnswerFileGenerator.For(Profile.Family)!.Generate(context);
        }

        bool disc = Source == InstallSource.DiscImage;
        return new NewVmPlan
        {
            Name = Name.Trim(),
            Location = Location.Trim(),
            Generation = Generation,
            MemoryMB = MemoryMB,
            DynamicMemory = DynamicMemory,
            Processors = Processors,
            DiskGB = DiskGB,
            ExistingDisks = UseExistingDisk ? new[] { ExistingDiskPath.Trim() } : Array.Empty<string>(),
            HostBuild = Platform.Build,
            VirtualTpm = HasVirtualTpm,
            SwitchName = SwitchName,
            LegacyNetworkAdapter = LegacyNetworkAdapter && Generation == 1,
            CompatibilityForOlderOperatingSystems = CompatibilityForOlderOperatingSystems,
            InstallerIsoPath = disc ? IsoPath.Trim() : null,
            SecureBoot = Generation == 2 ? SecureBoot : SecureBootTemplate.Off,
            StartAfterCreate = StartAfterCreate && CanStart,
            Answer = answer,
            Notes = MakeNotes(),
        };
    }

    /// <summary>
    /// Makes the data for the answer file generator.
    /// </summary>
    /// <param name="computerName">The computer name to use.</param>
    /// <returns>The context.</returns>
    private AnswerContext MakeAnswerContext(string computerName)
    {
        var settings = new EasyInstallSettings
        {
            FullName = FullName,
            UserName = UserName.Trim(),
            Password = Password,
            ComputerName = computerName,
            ProductKey = ProductKey,
            Edition = Profile.Family == GuestOsFamily.Windows ? Edition ?? Editions.FirstOrDefault() : null,
            AutoLogon = AutoLogon,
            Locale = Locale,
        };
        return new AnswerContext(Profile, settings, Generation)
        {
            HasTpm = HasVirtualTpm,
            HasSecureBoot = Generation == 2 && SecureBoot != SecureBootTemplate.Off,
            MemoryMB = MemoryMB,
        };
    }

    /// <summary>
    /// Makes the notes of the new virtual machine, as VMware Workstation does for Easy Install.
    /// </summary>
    /// <returns>The notes text.</returns>
    private string MakeNotes()
    {
        string os = Detection?.VersionText ?? Profile.DisplayName;
        return IsEasyInstall
            ? $"{os}. Installed with Hyper-VMware Easy Install for user \"{UserName.Trim()}\"."
            : Source == InstallSource.DiscImage ? os + "." : string.Empty;
    }
}
