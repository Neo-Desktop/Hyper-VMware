using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// Makes autounattend.xml for Windows Setup. Windows Setup looks for this file in the root of
/// each removable drive, so the answer disc needs no special label and no boot parameters.
/// </summary>
/// <remarks>
/// <para>The file does these steps without user input:</para>
/// <list type="bullet">
/// <item>windowsPE: language, disk layout (UEFI: EFI, MSR and Windows partitions; BIOS: System and Windows partitions), image, product key, license.</item>
/// <item>specialize: computer name and time zone.</item>
/// <item>oobeSystem: local administrator account, one automatic logon, and no OOBE pages.</item>
/// </list>
/// <para>
/// The passwords use the encoding of Windows System Image Manager (Base64 of UTF-16 text with a suffix).
/// This encoding hides the password from a quick look only. It is not encryption.
/// </para>
/// </remarks>
public sealed class WindowsAnswerFileGenerator : AnswerFileGenerator
{
    /// <summary>The name of the answer file. Windows Setup looks for this name.</summary>
    public const string FileName = "autounattend.xml";

    private static readonly XNamespace Unattend = "urn:schemas-microsoft-com:unattend";
    private static readonly XNamespace Wcm = "http://schemas.microsoft.com/WMIConfig/2002/State";
    private static readonly Regex ProductKeyPattern = new("^([A-Z0-9]{5}-){4}[A-Z0-9]{5}$", RegexOptions.CultureInvariant);

    /// <summary>The memory that Windows 11 Setup needs, in megabytes.</summary>
    private const long Windows11MemoryMB = 4096;

    /// <summary>
    /// The registry values that let Windows 11 Setup continue without a TPM, Secure Boot or 4 GB of memory.
    /// Each value is written only when the virtual machine does not have that part.
    /// </summary>
    private static readonly (string Value, Func<AnswerContext, bool> IsNeeded)[] HardwareCheckBypass =
    {
        ("BypassTPMCheck", c => !c.HasTpm),
        ("BypassSecureBootCheck", c => !c.HasSecureBoot),
        ("BypassRAMCheck", c => c.MemoryMB < Windows11MemoryMB),
    };

    /// <inheritdoc />
    public override string VolumeLabel => "EASYINSTALL";

    /// <inheritdoc />
    public override int MaxComputerNameLength => NameRules.MaxWindowsComputerName;

    /// <inheritdoc />
    protected override string UserNameRule =>
        "The user name must have 1 to 20 characters, without \" / \\ [ ] : ; | = , + * ? < > @. Do not use a built-in name such as \"Administrator\".";

    /// <inheritdoc />
    protected override string ComputerNameRule =>
        "The computer name must have 1 to 15 letters, digits and hyphens, and must not have only digits.";

    /// <inheritdoc />
    protected override bool IsValidUserName(string name) => NameRules.IsValidWindowsUserName(name);

    /// <inheritdoc />
    protected override bool IsValidComputerName(string name) => NameRules.IsValidWindowsComputerName(name);

    /// <inheritdoc />
    protected override IEnumerable<string> ValidateMore(AnswerContext context)
    {
        string key = NormalizeKey(context.Settings.ProductKey);
        if (key.Length > 0 && !ProductKeyPattern.IsMatch(key))
        {
            yield return "The product key must have the form XXXXX-XXXXX-XXXXX-XXXXX-XXXXX.";
        }
    }

    /// <inheritdoc />
    protected override IReadOnlyList<IsoFile> BuildFiles(AnswerContext context)
    {
        XDocument document = BuildDocument(context);
        var settings = new XmlWriterSettings { Encoding = Utf8, Indent = true, NewLineChars = "\r\n" };
        using var stream = new MemoryStream();
        using (XmlWriter writer = XmlWriter.Create(stream, settings))
        {
            document.Save(writer);
        }

        return new[] { new IsoFile(FileName, stream.ToArray()) };
    }

    /// <summary>
    /// Gives the keys for the "Press any key to boot from CD or DVD" prompt. The prompt shows for
    /// some seconds after the firmware cannot start from the empty disk. Extra keys after the prompt do nothing.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The boot command.</returns>
    protected override string GetBootCommand(AnswerContext context) =>
        "<wait2><spacebar><wait><spacebar><wait><spacebar><wait><spacebar><wait><spacebar><wait><spacebar>";

    /// <summary>
    /// Makes the autounattend.xml document.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The document.</returns>
    internal static XDocument BuildDocument(AnswerContext context)
    {
        return new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(
                Unattend + "unattend",
                new XAttribute(XNamespace.Xmlns + "wcm", Wcm),
                WindowsPePass(context),
                SpecializePass(context),
                OobeSystemPass(context)));
    }

    /// <summary>
    /// Makes the windowsPE pass: language, disk, image, key and license.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The settings element.</returns>
    private static XElement WindowsPePass(AnswerContext context)
    {
        EasyInstallSettings s = context.Settings;
        GuestLocale l = s.Locale;

        var setup = Component("Microsoft-Windows-Setup",
            DiskConfiguration(context.IsUefi),
            ImageInstall(context),
            UserData(context));

        string[] bypass = HardwareCheckBypass.Where(b => b.IsNeeded(context)).Select(b => b.Value).ToArray();
        if (context.Profile.NeedsWindows11Hardware && bypass.Length > 0)
        {
            setup.Add(El("RunSynchronous", bypass.Select((value, i) =>
                El("RunSynchronousCommand", Add(),
                    El("Order", (i + 1).ToString(CultureInfo.InvariantCulture)),
                    El("Path", $@"reg.exe add HKLM\SYSTEM\Setup\LabConfig /v {value} /t REG_DWORD /d 1 /f")))));
        }

        return Pass("windowsPE",
            Component("Microsoft-Windows-International-Core-WinPE",
                El("SetupUILanguage", El("UILanguage", l.WindowsLanguage)),
                El("InputLocale", l.WindowsInputLocale),
                El("SystemLocale", l.WindowsLanguage),
                El("UILanguage", l.WindowsLanguage),
                El("UserLocale", l.WindowsLanguage)),
            setup);
    }

    /// <summary>
    /// Makes the disk layout. The layout erases disk 0.
    /// </summary>
    /// <param name="uefi">True for UEFI (GPT), false for BIOS (MBR).</param>
    /// <returns>The DiskConfiguration element.</returns>
    private static XElement DiskConfiguration(bool uefi)
    {
        XElement[] create = uefi
            ? new[]
            {
                CreatePartition(1, "EFI", size: 100),
                CreatePartition(2, "MSR", size: 16),
                CreatePartition(3, "Primary", size: null),
            }
            : new[]
            {
                CreatePartition(1, "Primary", size: 100),
                CreatePartition(2, "Primary", size: null),
            };

        XElement[] modify = uefi
            ? new[]
            {
                ModifyPartition(1, 1, "FAT32", "System", letter: null, active: false),
                ModifyPartition(2, 3, "NTFS", "Windows", letter: "C", active: false),
            }
            : new[]
            {
                ModifyPartition(1, 1, "NTFS", "System", letter: null, active: true),
                ModifyPartition(2, 2, "NTFS", "Windows", letter: "C", active: false),
            };

        return El("DiskConfiguration",
            El("Disk", Add(),
                El("DiskID", "0"),
                El("WillWipeDisk", "true"),
                El("CreatePartitions", create),
                El("ModifyPartitions", modify)));
    }

    /// <summary>
    /// Makes one CreatePartition element.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="type">"EFI", "MSR" or "Primary".</param>
    /// <param name="size">The size in megabytes, or null to use all the free space.</param>
    /// <returns>The element.</returns>
    private static XElement CreatePartition(int order, string type, int? size) =>
        El("CreatePartition", Add(),
            El("Order", order.ToString(CultureInfo.InvariantCulture)),
            El("Type", type),
            size is { } mb ? El("Size", mb.ToString(CultureInfo.InvariantCulture)) : El("Extend", "true"));

    /// <summary>
    /// Makes one ModifyPartition element.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="partition">The partition number.</param>
    /// <param name="format">"FAT32" or "NTFS".</param>
    /// <param name="label">The volume label.</param>
    /// <param name="letter">The drive letter, or null for none.</param>
    /// <param name="active">True to make the partition active (BIOS only).</param>
    /// <returns>The element.</returns>
    private static XElement ModifyPartition(int order, int partition, string format, string label, string? letter, bool active)
    {
        var element = El("ModifyPartition", Add(),
            El("Order", order.ToString(CultureInfo.InvariantCulture)),
            El("PartitionID", partition.ToString(CultureInfo.InvariantCulture)),
            El("Format", format),
            El("Label", label));
        if (letter is not null)
        {
            element.Add(El("Letter", letter));
        }

        if (active)
        {
            element.Add(El("Active", "true"));
        }

        return element;
    }

    /// <summary>
    /// Makes the ImageInstall element: the target partition and, when the index is known, the image to install.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The element.</returns>
    private static XElement ImageInstall(AnswerContext context)
    {
        var image = El("OSImage",
            El("InstallTo",
                El("DiskID", "0"),
                El("PartitionID", context.IsUefi ? "3" : "2")),
            El("WillShowUI", "OnError"));

        if (context.Settings.Edition?.ImageIndex is { } index)
        {
            image.Add(El("InstallFrom",
                El("MetaData", Add(),
                    El("Key", "/IMAGE/INDEX"),
                    El("Value", index.ToString(CultureInfo.InvariantCulture)))));
        }

        return El("ImageInstall", image);
    }

    /// <summary>
    /// Makes the UserData element: license, owner and product key.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The element.</returns>
    private static XElement UserData(AnswerContext context)
    {
        EasyInstallSettings s = context.Settings;
        var data = El("UserData",
            El("AcceptEula", "true"),
            El("FullName", string.IsNullOrWhiteSpace(s.FullName) ? s.UserName : s.FullName.Trim()),
            El("Organization", string.Empty));

        string key = NormalizeKey(s.ProductKey);
        if (key.Length == 0 && s.Edition?.ImageIndex is null)
        {
            key = s.Edition?.GenericKey ?? string.Empty;
        }

        if (key.Length > 0)
        {
            data.Add(El("ProductKey", El("Key", key), El("WillShowUI", "OnError")));
        }

        return data;
    }

    /// <summary>
    /// Makes the specialize pass: computer name and time zone.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The settings element.</returns>
    private static XElement SpecializePass(AnswerContext context) =>
        Pass("specialize",
            Component("Microsoft-Windows-Shell-Setup",
                El("ComputerName", context.Settings.ComputerName),
                El("TimeZone", context.Settings.Locale.WindowsTimeZone)));

    /// <summary>
    /// Makes the oobeSystem pass: locale, OOBE pages, accounts and automatic logon.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The settings element.</returns>
    private static XElement OobeSystemPass(AnswerContext context)
    {
        EasyInstallSettings s = context.Settings;
        GuestLocale l = s.Locale;

        var accounts = El("UserAccounts",
            El("LocalAccounts",
                El("LocalAccount", Add(),
                    Password(s.Password, "Password"),
                    El("Description", "Created by Hyper-VMware Easy Install"),
                    El("DisplayName", string.IsNullOrWhiteSpace(s.FullName) ? s.UserName : s.FullName.Trim()),
                    El("Group", "Administrators"),
                    El("Name", s.UserName))));

        if (context.Profile.IsServer)
        {
            // Windows Server asks for the Administrator password in OOBE. Use the same password.
            accounts.AddFirst(Password(s.Password, "AdministratorPassword", "AdministratorPassword"));
        }

        var shell = Component("Microsoft-Windows-Shell-Setup",
            El("OOBE",
                El("HideEULAPage", "true"),
                El("HideOEMRegistrationScreen", "true"),
                El("HideOnlineAccountScreens", "true"),
                El("HideWirelessSetupInOOBE", "true"),
                El("ProtectYourPC", "3")),
            accounts,
            El("TimeZone", l.WindowsTimeZone));

        if (s.AutoLogon)
        {
            shell.Add(El("AutoLogon",
                Password(s.Password, "Password"),
                El("Enabled", "true"),
                El("LogonCount", "1"),
                El("Username", s.UserName)));
        }

        return Pass("oobeSystem",
            Component("Microsoft-Windows-International-Core",
                El("InputLocale", l.WindowsInputLocale),
                El("SystemLocale", l.WindowsLanguage),
                El("UILanguage", l.WindowsLanguage),
                El("UserLocale", l.WindowsLanguage)),
            shell);
    }

    /// <summary>
    /// Makes a password element with the encoding of Windows System Image Manager.
    /// </summary>
    /// <param name="password">The clear password.</param>
    /// <param name="suffix">The suffix that Windows expects: "Password" or "AdministratorPassword".</param>
    /// <param name="elementName">The element name.</param>
    /// <returns>The element.</returns>
    private static XElement Password(string password, string suffix, string elementName = "Password") =>
        El(elementName,
            El("Value", EncodePassword(password, suffix)),
            El("PlainText", "false"));

    /// <summary>
    /// Encodes a password as Windows System Image Manager does: Base64 of the UTF-16 text of the password and the suffix.
    /// </summary>
    /// <param name="password">The clear password.</param>
    /// <param name="suffix">The suffix.</param>
    /// <returns>The encoded text.</returns>
    internal static string EncodePassword(string password, string suffix) =>
        Convert.ToBase64String(Encoding.Unicode.GetBytes(password + suffix));

    /// <summary>
    /// Removes spaces and makes a product key uppercase.
    /// </summary>
    /// <param name="key">The key that the user typed.</param>
    /// <returns>The clean key. Empty when there is no key.</returns>
    private static string NormalizeKey(string key) =>
        new string(key.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    /// <summary>
    /// Makes a settings element for one configuration pass.
    /// </summary>
    /// <param name="pass">The pass name, for example "windowsPE".</param>
    /// <param name="components">The components.</param>
    /// <returns>The element.</returns>
    private static XElement Pass(string pass, params XElement[] components) =>
        new(Unattend + "settings", new XAttribute("pass", pass), components);

    /// <summary>
    /// Makes a component element for the amd64 architecture.
    /// </summary>
    /// <param name="name">The component name, for example "Microsoft-Windows-Setup".</param>
    /// <param name="content">The child elements.</param>
    /// <returns>The element.</returns>
    private static XElement Component(string name, params object[] content) =>
        new(Unattend + "component",
            new XAttribute("name", name),
            new XAttribute("processorArchitecture", "amd64"),
            new XAttribute("publicKeyToken", "31bf3856ad364e35"),
            new XAttribute("language", "neutral"),
            new XAttribute("versionScope", "nonSxS"),
            content);

    /// <summary>
    /// Makes an element in the unattend namespace.
    /// </summary>
    /// <param name="name">The local name.</param>
    /// <param name="content">The content.</param>
    /// <returns>The element.</returns>
    private static XElement El(string name, params object?[] content) => new(Unattend + name, content);

    /// <summary>
    /// Makes the wcm:action="add" attribute that list items need.
    /// </summary>
    /// <returns>The attribute.</returns>
    private static XAttribute Add() => new(Wcm + "action", "add");
}
