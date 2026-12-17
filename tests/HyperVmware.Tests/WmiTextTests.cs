using HyperVmware.Services.Wmi;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="WmiText"/>.
/// </summary>
public class WmiTextTests
{
    /// <summary>
    /// Makes sure that backslashes and single quotes get an escape in WQL values.
    /// </summary>
    [Fact]
    public void Quote_EscapesBackslashAndQuote()
    {
        Assert.Equal(@"'D:\\VMs\\O\'Brien'", WmiText.Quote(@"D:\VMs\O'Brien"));
    }

    /// <summary>
    /// Makes sure that the messages are read from Msvm_Error instances in CIM-XML form,
    /// and that text that is not XML is ignored.
    /// </summary>
    [Fact]
    public void ReadProperty_ReadsMessagesFromCimXml()
    {
        const string error = """
            <INSTANCE CLASSNAME="Msvm_Error">
              <PROPERTY NAME="Message" TYPE="string"><VALUE>Could not find the virtual hard disk.</VALUE></PROPERTY>
              <PROPERTY NAME="MessageID" TYPE="string"><VALUE>40010</VALUE></PROPERTY>
            </INSTANCE>
            """;

        IReadOnlyList<string> messages = WmiText.ReadProperty(new[] { error, "not xml", error }, "Message");

        Assert.Equal(new[] { "Could not find the virtual hard disk.", "Could not find the virtual hard disk." }, messages);
    }

    /// <summary>
    /// Makes sure that a missing input gives an empty list.
    /// </summary>
    [Fact]
    public void ReadProperty_NullGivesEmptyList()
    {
        Assert.Empty(WmiText.ReadProperty(null, "Message"));
    }

    /// <summary>
    /// Makes sure that known and unknown return codes give a text.
    /// </summary>
    [Fact]
    public void ReturnCodeText_KnownAndUnknownCodes()
    {
        Assert.Equal("Access denied", WmiText.ReturnCodeText(32769));
        Assert.Equal("Error 12", WmiText.ReturnCodeText(12));
    }

    /// <summary>
    /// Makes sure that a key value is read from a WMI object path, with the escape characters removed.
    /// </summary>
    [Fact]
    public void ReadPathKey_ReadsInstanceId()
    {
        const string path = @"\\HOST\root\virtualization\v2:Msvm_VirtualSystemSettingData.InstanceID=""Microsoft:6F1D3C1E-2B7A""";
        const string escaped = @"Msvm_Thing.CreationClassName=""Msvm_Thing"",InstanceID=""Microsoft:A\\B\""C""";

        Assert.Equal("Microsoft:6F1D3C1E-2B7A", WmiText.ReadPathKey(path, "InstanceID"));
        Assert.Equal(@"Microsoft:A\B""C", WmiText.ReadPathKey(escaped, "InstanceID"));
        Assert.Null(WmiText.ReadPathKey(path, "Name"));
        Assert.Null(WmiText.ReadPathKey("Msvm_Thing.OtherInstanceID=\"x\"", "InstanceID"));
    }
}
