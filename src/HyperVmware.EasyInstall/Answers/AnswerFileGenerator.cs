using System.Text;
using HyperVmware.EasyInstall.BootCommands;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Answers;

/// <summary>
/// The base class of the answer file generators. A generator makes the answer disc for one
/// installer family: the files, the disc label and the keys to type at the boot menu.
/// </summary>
/// <remarks>
/// <see cref="Generate"/> is a template method: it validates the data, then calls the
/// <see cref="BuildFiles"/> and <see cref="GetBootCommand"/> methods of the subclass.
/// </remarks>
public abstract class AnswerFileGenerator
{
    /// <summary>The UTF-8 encoding without a byte order mark. Linux installers do not accept a byte order mark.</summary>
    protected static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The disc label that the installer looks for.</summary>
    public abstract string VolumeLabel { get; }

    /// <summary>The maximum length of the computer name for this family.</summary>
    public abstract int MaxComputerNameLength { get; }

    /// <summary>
    /// Gives the generator for an operating system family.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <returns>The generator, or null when Easy Install does not support the family.</returns>
    public static AnswerFileGenerator? For(GuestOsFamily family) => family switch
    {
        GuestOsFamily.Windows => new WindowsAnswerFileGenerator(),
        GuestOsFamily.Ubuntu => new UbuntuAutoinstallGenerator(),
        GuestOsFamily.RedHat => new KickstartGenerator(),
        _ => null,
    };

    /// <summary>
    /// Finds the errors in the data. The wizard shows the first error on the Easy Install page.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The error texts. Empty when the data is good.</returns>
    public IReadOnlyList<string> Validate(AnswerContext context)
    {
        var errors = new List<string>();
        EasyInstallSettings s = context.Settings;
        if (!IsValidUserName(s.UserName))
        {
            errors.Add(UserNameRule);
        }

        if (string.IsNullOrEmpty(s.Password))
        {
            errors.Add("Type a password.");
        }
        else if (s.Password.Any(char.IsControl))
        {
            errors.Add("The password must not contain control characters.");
        }

        if (!IsValidComputerName(s.ComputerName))
        {
            errors.Add(ComputerNameRule);
        }

        errors.AddRange(ValidateMore(context));
        return errors;
    }

    /// <summary>
    /// Makes the answer disc.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The answer disc.</returns>
    /// <exception cref="ArgumentException">The data is not valid. The message has the first error.</exception>
    public AnswerMedia Generate(AnswerContext context)
    {
        IReadOnlyList<string> errors = Validate(context);
        if (errors.Count > 0)
        {
            throw new ArgumentException(errors[0], nameof(context));
        }

        return new AnswerMedia(VolumeLabel, BuildFiles(context), BootCommand.Parse(GetBootCommand(context)));
    }

    /// <summary>The text that tells the user the user name rule.</summary>
    protected abstract string UserNameRule { get; }

    /// <summary>The text that tells the user the computer name rule.</summary>
    protected abstract string ComputerNameRule { get; }

    /// <summary>
    /// Tells if a user name is valid for this family.
    /// </summary>
    /// <param name="name">The user name.</param>
    /// <returns>True when the name is valid.</returns>
    protected abstract bool IsValidUserName(string name);

    /// <summary>
    /// Tells if a computer name is valid for this family.
    /// </summary>
    /// <param name="name">The computer name.</param>
    /// <returns>True when the name is valid.</returns>
    protected abstract bool IsValidComputerName(string name);

    /// <summary>
    /// Finds more errors that only this family has. The default finds none.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The error texts.</returns>
    protected virtual IEnumerable<string> ValidateMore(AnswerContext context) => Enumerable.Empty<string>();

    /// <summary>
    /// Makes the answer files.
    /// </summary>
    /// <param name="context">The data. It is valid.</param>
    /// <returns>The files of the answer disc.</returns>
    protected abstract IReadOnlyList<IsoFile> BuildFiles(AnswerContext context);

    /// <summary>
    /// Gives the keys to type at the boot menu, in the text form of <see cref="BootCommand"/>.
    /// </summary>
    /// <param name="context">The data. It is valid.</param>
    /// <returns>The text form. Empty when no keys are necessary.</returns>
    protected abstract string GetBootCommand(AnswerContext context);

    /// <summary>
    /// Makes a text file with UTF-8 encoding and LF line ends.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="text">The text.</param>
    /// <returns>The file.</returns>
    protected static IsoFile TextFile(string name, string text) =>
        new(name, Utf8.GetBytes(text.ReplaceLineEndings("\n")));
}

/// <summary>
/// The base class of the Linux generators. It holds the Linux name rules and the password hash.
/// </summary>
public abstract class LinuxAnswerFileGenerator : AnswerFileGenerator
{
    /// <inheritdoc />
    public override int MaxComputerNameLength => NameRules.MaxLinuxHostName;

    /// <inheritdoc />
    protected override string UserNameRule =>
        "The user name must start with a lowercase letter and have only lowercase letters, digits, \"-\" and \"_\" (maximum 32). Do not use a system name such as \"root\".";

    /// <inheritdoc />
    protected override string ComputerNameRule =>
        "The host name must have 1 to 63 letters, digits and hyphens. It must not start or end with a hyphen.";

    /// <inheritdoc />
    protected override bool IsValidUserName(string name) => NameRules.IsValidLinuxUserName(name);

    /// <inheritdoc />
    protected override bool IsValidComputerName(string name) => NameRules.IsValidLinuxHostName(name);

    /// <summary>
    /// Makes the SHA-512 crypt hash of the user password.
    /// </summary>
    /// <param name="context">The data.</param>
    /// <returns>The hash, for example "$6$salt$...".</returns>
    protected static string PasswordHash(AnswerContext context) => context.PasswordSalt is null
        ? ShaCrypt.Hash(context.Settings.Password)
        : ShaCrypt.Hash(context.Settings.Password, context.PasswordSalt);

    /// <summary>
    /// Gives the full name, or the user name when the full name is empty.
    /// </summary>
    /// <param name="settings">The data.</param>
    /// <returns>The name to show.</returns>
    protected static string RealName(EasyInstallSettings settings) =>
        string.IsNullOrWhiteSpace(settings.FullName) ? settings.UserName : settings.FullName.Trim();
}
