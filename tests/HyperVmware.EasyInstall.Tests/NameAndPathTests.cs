using System.Globalization;
using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for <see cref="NameRules"/>, <see cref="HostPath"/> and <see cref="GuestLocale"/>.
/// </summary>
public class NameAndPathTests
{
    /// <summary>
    /// Checks the computer names that the wizard makes from virtual machine names.
    /// </summary>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="max">The maximum length.</param>
    /// <param name="expected">The expected computer name.</param>
    [Theory]
    [InlineData("Windows 11 Test", 15, "WINDOWS-11-TEST")]
    [InlineData("My very long virtual machine", 15, "MY-VERY-LONG-VI")]
    [InlineData("Ubuntu 24.04 (dev)", 63, "ubuntu-24-04-dev")]
    [InlineData("2024", 15, "GUEST2024")]
    [InlineData("***", 63, "guest")]
    public void MakesComputerNames(string vmName, int max, string expected)
    {
        string name = NameRules.MakeComputerName(vmName, max);
        Assert.Equal(expected, name);
        Assert.True(max == 15 ? NameRules.IsValidWindowsComputerName(name) : NameRules.IsValidLinuxHostName(name));
    }

    /// <summary>
    /// Checks the user name rules.
    /// </summary>
    [Fact]
    public void UserNameRules()
    {
        Assert.True(NameRules.IsValidLinuxUserName("ada"));
        Assert.False(NameRules.IsValidLinuxUserName("Ada"));
        Assert.False(NameRules.IsValidLinuxUserName("root"));
        Assert.False(NameRules.IsValidLinuxUserName("1ada"));
        Assert.True(NameRules.IsValidWindowsUserName("Ada Lovelace"));
        Assert.False(NameRules.IsValidWindowsUserName("Administrator"));
        Assert.False(NameRules.IsValidWindowsUserName("a/b"));
        Assert.False(NameRules.IsValidWindowsUserName("a-name-that-is-too-long-x"));
        Assert.Equal("ada", NameRules.MakeLinuxUserName("Ada Lovelace"));
        Assert.Equal("user", NameRules.MakeLinuxUserName("  "));
    }

    /// <summary>
    /// Checks the host path operations.
    /// </summary>
    [Fact]
    public void HostPaths()
    {
        Assert.Equal(@"D:\VMs\a\b.vhdx", HostPath.Combine(@"D:\VMs\", "a", "b.vhdx"));
        Assert.Equal(@"D:\VMs\a", HostPath.GetFolder(@"D:\VMs\a\b.vhdx"));
        Assert.Equal("b.vhdx", HostPath.GetFileName(@"D:\VMs\a/b.vhdx"));
        Assert.Equal("b", HostPath.GetFileNameWithoutExtension(@"D:\VMs\b.vhdx"));
        Assert.Equal("x", HostPath.GetFileName("x"));
        Assert.Equal(@"\\hv01\D$\VMs\a.iso", HostPath.ToAdminShare("hv01", @"d:\VMs\a.iso"));
        Assert.Equal(@"\\nas\isos\a.iso", HostPath.ToAdminShare("hv01", @"\\nas\isos\a.iso"));
        Assert.Throws<ArgumentException>(() => HostPath.ToAdminShare("hv01", "relative.iso"));
        Assert.True(HostPath.IsFullPath(@"C:\x"));
        Assert.False(HostPath.IsFullPath(@"C:x"));
        Assert.False(HostPath.IsValidName("a:b"));
        Assert.False(HostPath.IsValidName("name."));
    }

    /// <summary>
    /// Checks the locale conversion from the host culture and time zone.
    /// </summary>
    [Fact]
    public void LocaleFromHost()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        GuestLocale locale = GuestLocale.FromHost(CultureInfo.GetCultureInfo("de-DE"), zone);
        Assert.Equal("de-DE", locale.WindowsLanguage);
        Assert.Equal("de_DE.UTF-8", locale.LinuxLocale);
        Assert.Equal("de", locale.LinuxKeyboard);
        Assert.Equal("Europe/Berlin", locale.IanaTimeZone);
        Assert.Equal("W. Europe Standard Time", locale.WindowsTimeZone);
        Assert.Matches("^[0-9a-f]{4}:[0-9a-f]{8}$", locale.WindowsInputLocale);
    }
}
