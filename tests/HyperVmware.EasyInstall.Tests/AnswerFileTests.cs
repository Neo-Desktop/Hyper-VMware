using System.Text;
using System.Xml.Linq;
using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for the answer file generators.
/// </summary>
public class AnswerFileTests
{
    private static readonly XNamespace U = "urn:schemas-microsoft-com:unattend";

    /// <summary>
    /// Checks the UEFI disk layout, the image index and the absence of a product key when the index is known.
    /// </summary>
    [Fact]
    public void WindowsUefiWithImageIndex()
    {
        EasyInstallSettings settings = TestData.Settings(user: "Ada", computer: "WIN11-TEST") with
        {
            Edition = new WindowsEdition("Windows 11 Pro", 6, null),
        };
        XDocument xml = Generate(GuestOsCatalog.Windows11, settings, generation: 2);

        var partitions = xml.Descendants(U + "CreatePartition").Select(p => (string?)p.Element(U + "Type")).ToArray();
        Assert.Equal(new[] { "EFI", "MSR", "Primary" }, partitions);
        Assert.Equal("3", xml.Descendants(U + "InstallTo").Single().Element(U + "PartitionID")!.Value);
        Assert.Equal("6", xml.Descendants(U + "MetaData").Single().Element(U + "Value")!.Value);
        Assert.Empty(xml.Descendants(U + "ProductKey"));
        Assert.Equal("WIN11-TEST", xml.Descendants(U + "ComputerName").Single().Value);
        Assert.Equal("GMT Standard Time", xml.Descendants(U + "TimeZone").First().Value);
        Assert.Equal("0809:00000809", xml.Descendants(U + "InputLocale").First().Value);

        // Windows 11 needs the hardware check bypass, because the virtual machine has no TPM.
        var commands = xml.Descendants(U + "RunSynchronousCommand").Select(c => c.Element(U + "Path")!.Value).ToArray();
        Assert.Equal(3, commands.Length);
        Assert.Contains(commands, c => c.Contains("BypassTPMCheck", StringComparison.Ordinal));
    }

    /// <summary>
    /// Checks that the answer file skips only the Windows 11 hardware checks that the virtual machine does not pass.
    /// </summary>
    /// <param name="tpm">True when the virtual machine has a TPM.</param>
    /// <param name="secureBoot">True when Secure Boot is on.</param>
    /// <param name="memoryMB">The memory in megabytes.</param>
    /// <param name="expected">The registry values that the answer file writes, with a space between them.</param>
    [Theory]
    [InlineData(true, true, 4096, "")]
    [InlineData(false, true, 4096, "BypassTPMCheck")]
    [InlineData(true, false, 2048, "BypassSecureBootCheck BypassRAMCheck")]
    public void WindowsBypassOnlyWhereNecessary(bool tpm, bool secureBoot, int memoryMB, string expected)
    {
        EasyInstallSettings settings = TestData.Settings(user: "Ada") with { Edition = GuestOsCatalog.Windows11.Editions[0] };
        var context = new AnswerContext(GuestOsCatalog.Windows11, settings, 2) { HasTpm = tpm, HasSecureBoot = secureBoot, MemoryMB = memoryMB };
        AnswerMedia media = AnswerFileGenerator.For(GuestOsFamily.Windows)!.Generate(context);
        string xml = System.Text.Encoding.UTF8.GetString(media.Files[0].Content);

        string[] all = { "BypassTPMCheck", "BypassSecureBootCheck", "BypassRAMCheck" };
        Assert.Equal(expected, string.Join(' ', all.Where(v => xml.Contains(v, StringComparison.Ordinal))));
    }

    /// <summary>
    /// Checks the BIOS layout and the generic key when the edition has no index.
    /// </summary>
    [Fact]
    public void WindowsBiosWithGenericKey()
    {
        EasyInstallSettings settings = TestData.Settings(user: "Ada") with { Edition = GuestOsCatalog.Windows10.Editions[0] };
        XDocument xml = Generate(GuestOsCatalog.Windows10, settings, generation: 1);

        Assert.Equal(new[] { "Primary", "Primary" }, xml.Descendants(U + "CreatePartition").Select(p => p.Element(U + "Type")!.Value));
        Assert.Equal("true", xml.Descendants(U + "ModifyPartition").First().Element(U + "Active")!.Value);
        Assert.Equal("2", xml.Descendants(U + "InstallTo").Single().Element(U + "PartitionID")!.Value);
        Assert.Equal("VK7JG-NPHTM-C97JM-9MPGT-3V66T", xml.Descendants(U + "ProductKey").Single().Element(U + "Key")!.Value);
        Assert.Empty(xml.Descendants(U + "RunSynchronous"));
        Assert.Empty(xml.Descendants(U + "AdministratorPassword"));
    }

    /// <summary>
    /// Checks that a product key from the user replaces the generic key, and that Windows Server sets the Administrator password.
    /// </summary>
    [Fact]
    public void WindowsServerWithUserKey()
    {
        EasyInstallSettings settings = TestData.Settings(user: "admin2") with
        {
            ProductKey = " abcde-fghij-klmno-pqrst-uvwxy ",
            Edition = GuestOsCatalog.WindowsServer2022.Editions[0],
        };
        XDocument xml = Generate(GuestOsCatalog.WindowsServer2022, settings, generation: 2);

        Assert.Equal("ABCDE-FGHIJ-KLMNO-PQRST-UVWXY", xml.Descendants(U + "ProductKey").Single().Element(U + "Key")!.Value);
        Assert.Equal("2", xml.Descendants(U + "MetaData").Single().Element(U + "Value")!.Value);
        string admin = xml.Descendants(U + "AdministratorPassword").Single().Element(U + "Value")!.Value;
        Assert.Equal("S3cret!passAdministratorPassword", Encoding.Unicode.GetString(Convert.FromBase64String(admin)));
    }

    /// <summary>
    /// Checks the password encoding of Windows System Image Manager.
    /// </summary>
    [Fact]
    public void WindowsPasswordEncoding()
    {
        Assert.Equal("cABQAGEAcwBzAHcAbwByAGQA", WindowsAnswerFileGenerator.EncodePassword("p", "Password"));
    }

    /// <summary>
    /// Checks the validation errors of the Windows generator.
    /// </summary>
    [Fact]
    public void WindowsValidation()
    {
        var generator = new WindowsAnswerFileGenerator();
        Assert.Empty(generator.Validate(TestData.Context(GuestOsCatalog.Windows11, TestData.Settings(user: "Ada"))));

        var bad = TestData.Settings(user: "Administrator", computer: "THIS-NAME-IS-TOO-LONG") with { Password = string.Empty, ProductKey = "123" };
        IReadOnlyList<string> errors = generator.Validate(TestData.Context(GuestOsCatalog.Windows11, bad));
        Assert.Equal(4, errors.Count);
        Assert.Throws<ArgumentException>(() => generator.Generate(TestData.Context(GuestOsCatalog.Windows11, bad)));
    }

    /// <summary>
    /// Checks the Ubuntu files, the disc label, the hashed password and the boot command.
    /// </summary>
    [Fact]
    public void UbuntuAutoinstall()
    {
        var generator = new UbuntuAutoinstallGenerator();
        AnswerMedia media = generator.Generate(TestData.Context(GuestOsCatalog.Ubuntu, TestData.Settings(computer: "ubuntu-dev")));

        Assert.Equal("CIDATA", media.VolumeLabel);
        string userData = Text(media, "user-data");
        Assert.StartsWith("#cloud-config\n", userData, StringComparison.Ordinal);
        Assert.Contains("autoinstall:\n  version: 1\n", userData, StringComparison.Ordinal);
        Assert.Contains("    realname: \"Ada \\\"Countess\\\" Lovelace\"\n", userData, StringComparison.Ordinal);
        Assert.Contains("    password: \"" + ShaCrypt.Hash("S3cret!pass", TestData.Salt) + "\"\n", userData, StringComparison.Ordinal);
        Assert.Contains("  timezone: \"Europe/London\"\n", userData, StringComparison.Ordinal);
        Assert.DoesNotContain("S3cret!pass", userData, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", userData, StringComparison.Ordinal);
        Assert.Contains("local-hostname: \"ubuntu-dev\"", Text(media, "meta-data"), StringComparison.Ordinal);
        Assert.Contains(media.BootCommand.Steps, s => s.Text.Contains("autoinstall", StringComparison.Ordinal));
    }

    /// <summary>
    /// Checks the Kickstart file and its disc label.
    /// </summary>
    [Fact]
    public void RedHatKickstart()
    {
        AnswerMedia media = new KickstartGenerator().Generate(TestData.Context(GuestOsCatalog.RedHat, TestData.Settings(computer: "rocky9")));

        Assert.Equal("OEMDRV", media.VolumeLabel);
        string ks = Text(media, "ks.cfg");
        Assert.Contains("network --bootproto=dhcp --device=link --activate --hostname=rocky9\n", ks, StringComparison.Ordinal);
        Assert.Contains("user --name=ada --gecos=\"Ada \\\"Countess\\\" Lovelace\" --groups=wheel --iscrypted --password=" + ShaCrypt.Hash("S3cret!pass", TestData.Salt), ks, StringComparison.Ordinal);
        Assert.Contains("rootpw --lock\n", ks, StringComparison.Ordinal);
        Assert.Contains("timezone Europe/London --utc\n", ks, StringComparison.Ordinal);
        Assert.Contains("%packages --ignoremissing\n", ks, StringComparison.Ordinal);
    }

    /// <summary>
    /// Checks that the Linux generators refuse Windows-style names.
    /// </summary>
    [Fact]
    public void LinuxValidation()
    {
        IReadOnlyList<string> errors = new KickstartGenerator().Validate(
            TestData.Context(GuestOsCatalog.RedHat, TestData.Settings(user: "Ada Lovelace", computer: "-bad-")));
        Assert.Equal(2, errors.Count);
    }

    /// <summary>
    /// Checks that each answer disc is a readable image with its label.
    /// </summary>
    [Fact]
    public void AnswerMediaBuildsImage()
    {
        AnswerMedia media = new UbuntuAutoinstallGenerator().Generate(TestData.Context(GuestOsCatalog.Ubuntu, TestData.Settings()));
        IsoVolumeInfo? info = IsoInspector.Inspect(new MemoryStream(media.BuildImage()));
        Assert.Equal("CIDATA", info!.Label);
        Assert.True(info.HasRootEntry("user-data"));
        Assert.True(info.HasRootEntry("meta-data"));
    }

    /// <summary>
    /// Checks the generator lookup.
    /// </summary>
    [Fact]
    public void GeneratorForFamily()
    {
        Assert.IsType<WindowsAnswerFileGenerator>(AnswerFileGenerator.For(GuestOsFamily.Windows));
        Assert.IsType<UbuntuAutoinstallGenerator>(AnswerFileGenerator.For(GuestOsFamily.Ubuntu));
        Assert.IsType<KickstartGenerator>(AnswerFileGenerator.For(GuestOsFamily.RedHat));
        Assert.Null(AnswerFileGenerator.For(GuestOsFamily.Debian));
    }

    /// <summary>
    /// Makes autounattend.xml and reads it back as XML.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="generation">The generation.</param>
    /// <returns>The XML document.</returns>
    private static XDocument Generate(GuestOsProfile profile, EasyInstallSettings settings, int generation)
    {
        AnswerMedia media = new WindowsAnswerFileGenerator().Generate(TestData.Context(profile, settings, generation));
        IsoFile file = Assert.Single(media.Files);
        Assert.Equal("autounattend.xml", file.Name);
        Assert.False(file.Content.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()), "The file must not have a byte order mark.");
        return XDocument.Parse(Encoding.UTF8.GetString(file.Content));
    }

    /// <summary>
    /// Gets the text of one answer file.
    /// </summary>
    /// <param name="media">The answer disc.</param>
    /// <param name="name">The file name.</param>
    /// <returns>The text.</returns>
    private static string Text(AnswerMedia media, string name) =>
        Encoding.UTF8.GetString(media.Files.Single(f => f.Name == name).Content);
}
