using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the small helpers: MAC addresses, CIM-XML, secure boot templates and size texts.
/// </summary>
public sealed class HelperTests
{
    /// <summary>
    /// MAC addresses with separators normalize to 12 upper-case digits.
    /// </summary>
    /// <param name="input">The input text.</param>
    [Theory]
    [InlineData("00-15-5d-01-02-03")]
    [InlineData("00:15:5D:01:02:03")]
    [InlineData("00155D010203")]
    [InlineData("0015.5d01.0203")]
    public void MacAddressNormalizes(string input)
    {
        Assert.Equal("00155D010203", MacAddress.Normalize(input));
        Assert.True(MacAddress.IsValid(input));
        Assert.Equal("00-15-5D-01-02-03", MacAddress.Format(input));
    }

    /// <summary>
    /// Short, non-hexadecimal and multicast addresses are not valid.
    /// </summary>
    /// <param name="input">The input text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("00-15-5D-01-02")]
    [InlineData("00-15-5D-01-02-0G")]
    [InlineData("01-00-5E-00-00-01")]
    public void MacAddressRejectsBadValues(string input) => Assert.False(MacAddress.IsValid(input));

    /// <summary>
    /// The CIM-XML reader finds a number property and gives zero for a missing property.
    /// </summary>
    [Fact]
    public void CimXmlReadsNumber()
    {
        const string xml = "<INSTANCE CLASSNAME=\"Msvm_VirtualHardDiskSettingData\">"
            + "<PROPERTY NAME=\"Format\" TYPE=\"uint16\"><VALUE>3</VALUE></PROPERTY>"
            + "<PROPERTY NAME=\"MaxInternalSize\" TYPE=\"uint64\"><VALUE>136365211648</VALUE></PROPERTY>"
            + "</INSTANCE>";
        Assert.Equal(136365211648, CimXml.ReadNumber(xml, "MaxInternalSize"));
        Assert.Equal(3, CimXml.ReadNumber(xml, "Format"));
        Assert.Equal(0, CimXml.ReadNumber(xml, "BlockSize"));
        Assert.Equal(0, CimXml.ReadNumber(null, "MaxInternalSize"));
    }

    /// <summary>
    /// Template GUIDs with braces or upper case get the known names.
    /// </summary>
    [Fact]
    public void SecureBootTemplatesNormalize()
    {
        Assert.Equal("Microsoft Windows", SecureBootTemplates.DisplayName("{1734C6E8-3154-4DDA-BA5F-A874CC483422}"));
        Assert.Equal(SecureBootTemplates.MicrosoftUefiCa, SecureBootTemplates.Normalize("272E7447-90A4-4563-A4B9-8E4AB00526CE"));
        Assert.Equal("not-a-guid", SecureBootTemplates.Normalize("not-a-guid"));
    }

    /// <summary>
    /// Sizes format in MB, GB and TB.
    /// </summary>
    [Fact]
    public void SizesFormat()
    {
        Assert.Equal("512 MB", HyperVmware.ViewModels.Settings.SizeText.FromMegabytes(512));
        Assert.Equal("4 GB", HyperVmware.ViewModels.Settings.SizeText.FromMegabytes(4096));
        Assert.Equal("1.5 GB", HyperVmware.ViewModels.Settings.SizeText.FromMegabytes(1536));
        Assert.Equal("127 GB", HyperVmware.ViewModels.Settings.SizeText.FromBytes(127L << 30));
        Assert.Equal("2 TB", HyperVmware.ViewModels.Settings.SizeText.FromBytes(2048L << 30));
    }
}
