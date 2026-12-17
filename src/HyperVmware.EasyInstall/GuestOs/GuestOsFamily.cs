namespace HyperVmware.EasyInstall.GuestOs;

/// <summary>
/// The group of a guest operating system. The group sets the answer file format of Easy Install.
/// </summary>
public enum GuestOsFamily
{
    /// <summary>Microsoft Windows and Windows Server. Easy Install uses autounattend.xml.</summary>
    Windows,

    /// <summary>Ubuntu Server and Ubuntu Desktop. Easy Install uses autoinstall through cloud-init.</summary>
    Ubuntu,

    /// <summary>Red Hat Enterprise Linux, Fedora, Rocky Linux, AlmaLinux and CentOS Stream. Easy Install uses Kickstart.</summary>
    RedHat,

    /// <summary>Debian. Easy Install is not available.</summary>
    Debian,

    /// <summary>A different Linux distribution. Easy Install is not available.</summary>
    OtherLinux,

    /// <summary>An operating system that is not known.</summary>
    Other,
}

/// <summary>
/// The UEFI Secure Boot template of a generation 2 virtual machine.
/// </summary>
public enum SecureBootTemplate
{
    /// <summary>Secure Boot is off.</summary>
    Off,

    /// <summary>The "Microsoft Windows" template. Use it for Windows guests.</summary>
    MicrosoftWindows,

    /// <summary>The "Microsoft UEFI Certificate Authority" template. Use it for Linux guests.</summary>
    MicrosoftUefiCertificateAuthority,
}
