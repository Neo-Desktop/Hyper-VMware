using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the encryption and shielding functions: <see cref="VmProtectionRules"/>, <see cref="SecuritySettings"/>,
/// <see cref="KeyProtectorBytes"/>, the Access Control page and the demo service.
/// </summary>
public sealed class SecurityTests
{
    /// <summary>
    /// Shielding has priority over the TPM and the state encryption. Each one of them alone gives "Encrypted".
    /// </summary>
    /// <param name="tpm">The TPM value.</param>
    /// <param name="encrypt">The state encryption value.</param>
    /// <param name="shielded">The shielding value.</param>
    /// <param name="expected">The expected protection level.</param>
    [Theory]
    [InlineData(false, false, false, VmProtection.None)]
    [InlineData(true, false, false, VmProtection.Encrypted)]
    [InlineData(false, true, false, VmProtection.Encrypted)]
    [InlineData(true, true, true, VmProtection.Shielded)]
    [InlineData(false, false, true, VmProtection.Shielded)]
    public void ProtectionLevelFollowsRules(bool tpm, bool encrypt, bool shielded, VmProtection expected)
    {
        Assert.Equal(expected, VmProtectionRules.From(tpm, encrypt, shielded));
        Assert.Equal(expected, new SecuritySettings(tpm, encrypt) { Shielded = shielded }.Protection);
    }

    /// <summary>
    /// The 4-byte null key protector of a new virtual machine is no key protector. A long value is a key protector.
    /// </summary>
    [Fact]
    public void NullKeyProtectorIsEmpty()
    {
        Assert.True(KeyProtectorBytes.IsEmpty(null));
        Assert.True(KeyProtectorBytes.IsEmpty(new byte[] { 0, 0, 0, 4 }));
        Assert.False(KeyProtectorBytes.IsEmpty(new byte[2048]));
    }

    /// <summary>
    /// The key protector texts tell the type and the owner.
    /// </summary>
    [Fact]
    public void KeyProtectorDescriptions()
    {
        Assert.Equal("No key protector", KeyProtectorInfo.None.Describe());
        Assert.Contains("UntrustedGuardian", KeyProtectorInfo.NewLocal.Describe());
        Assert.Contains("2 other guardians", new KeyProtectorInfo(KeyProtectorKind.Guarded, "Owner", 2).Describe());
        Assert.False(KeyProtectorInfo.None.Exists);
        Assert.True(new KeyProtectorInfo(KeyProtectorKind.Unknown, string.Empty, 0).Exists);
    }

    /// <summary>
    /// When the user turns on the TPM of a virtual machine without a key protector, the page asks for a new
    /// local key protector, as Hyper-V Manager does.
    /// </summary>
    [Fact]
    public void TurningOnTpmAddsKeyProtector()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        SecurityPageViewModel page = Page(settings);
        Assert.False(page.HasKeyProtector);

        page.TpmEnabled = true;

        Assert.True(page.CreateKeyProtector);
        Assert.Null(page.Error);
        SecuritySettings built = Build(settings, page);
        Assert.True(built.CreateLocalKeyProtector);
        Assert.True(VmSettingsChangePlan.Create(settings, settings with { Security = built }).SecurityChanged);
    }

    /// <summary>
    /// The Encrypt command turns on the TPM and the state encryption and adds a key protector.
    /// The Remove Encryption command turns them off and keeps the key protector request.
    /// </summary>
    [Fact]
    public void EncryptAndRemoveEncryptionCommands()
    {
        SecurityPageViewModel page = Page(TestData.Settings(TestData.Gen2Off));
        Assert.True(page.EncryptCommand.CanExecute(null));
        Assert.False(page.RemoveEncryptionCommand.CanExecute(null));

        page.EncryptCommand.Execute(null);

        Assert.True(page.TpmEnabled && page.EncryptStateAndMigration && page.CreateKeyProtector);
        Assert.Equal(VmProtection.Encrypted, page.Protection);
        Assert.Equal("Encrypted", page.Summary);
        Assert.False(page.EncryptCommand.CanExecute(null));
        Assert.True(page.RemoveEncryptionCommand.CanExecute(null));

        page.RemoveEncryptionCommand.Execute(null);

        Assert.False(page.TpmEnabled || page.EncryptStateAndMigration || page.Shielded);
        Assert.Equal(VmProtection.None, page.Protection);
    }

    /// <summary>
    /// Shielding turns on the TPM and the state encryption, and locks their check boxes.
    /// </summary>
    [Fact]
    public void ShieldingForcesTpmAndEncryption()
    {
        SecurityPageViewModel page = Page(TestData.Settings(TestData.Gen2Off));
        page.Shielded = true;

        Assert.True(page.TpmEnabled);
        Assert.True(page.EncryptStateAndMigration);
        Assert.True(page.HasKeyProtector);
        Assert.False(page.CanEditEncryptionParts);
        Assert.Equal(VmProtection.Shielded, page.Protection);
        Assert.Empty(page.ShieldingWarning);
    }

    /// <summary>
    /// Without secure boot, the page shows a shielding warning.
    /// </summary>
    [Fact]
    public void ShieldingWithoutSecureBootWarns()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        settings = settings with { Firmware = settings.Firmware with { SecureBoot = false } };
        SecurityPageViewModel page = Page(settings);
        page.Shielded = true;
        Assert.NotEmpty(page.ShieldingWarning);
    }

    /// <summary>
    /// When the host has no HGS client, the page cannot add a key protector, and a TPM is a validation error.
    /// </summary>
    [Fact]
    public void TpmWithoutHgsClientIsError()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        settings = settings with { Security = settings.Security with { Host = HostGuardianInfo.Unavailable } };
        SecurityPageViewModel page = Page(settings);
        Assert.False(page.AddKeyProtectorCommand.CanExecute(null));

        page.TpmEnabled = true;

        Assert.False(page.CreateKeyProtector);
        Assert.NotNull(page.Error);
    }

    /// <summary>
    /// A virtual machine that has a key protector does not get a second one.
    /// </summary>
    [Fact]
    public void ExistingKeyProtectorIsKept()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Encrypted);
        SecurityPageViewModel page = Page(settings);
        Assert.True(page.HasKeyProtector);
        Assert.False(page.AddKeyProtectorCommand.CanExecute(null));

        page.Shielded = true;

        Assert.False(Build(settings, page).CreateLocalKeyProtector);
    }

    /// <summary>
    /// The demo service adds the requested key protector, as the host does, and refuses a TPM without a key protector.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task DemoServiceRealizesKeyProtector()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings original = await service.GetSettingsAsync(TestData.Gen2Off.Id);

        VmHardwareSettings bad = original with { Security = original.Security with { TpmEnabled = true } };
        await Assert.ThrowsAsync<HyperVmware.Services.HyperVServiceException>(() => service.ApplyAsync(original, bad));

        VmHardwareSettings good = original with { Security = original.Security with { TpmEnabled = true, CreateLocalKeyProtector = true } };
        await service.ApplyAsync(original, good);

        VmHardwareSettings stored = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        Assert.True(stored.Security.TpmEnabled);
        Assert.Equal(KeyProtectorKind.Local, stored.Security.KeyProtector.Kind);
        Assert.False(stored.Security.CreateLocalKeyProtector);
    }

    /// <summary>
    /// The demo settings of an encrypted sample have a key protector, and the page round-trip gives no changes.
    /// </summary>
    [Fact]
    public void EncryptedSampleRoundTrips()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Encrypted);
        Assert.Equal(VmProtection.Encrypted, settings.Security.Protection);
        Assert.True(settings.Security.KeyProtector.Exists);
        Assert.True(VmSettingsChangePlan.Create(settings, new VmSettingsEditor(settings).Build()).IsEmpty);
    }

    /// <summary>
    /// Gets the Access Control page of a new editor.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The page.</returns>
    private static SecurityPageViewModel Page(VmHardwareSettings settings) =>
        new VmSettingsEditor(settings).OptionsPages.OfType<SecurityPageViewModel>().Single();

    /// <summary>
    /// Gives the security settings that a page contributes.
    /// </summary>
    /// <param name="settings">The original settings.</param>
    /// <param name="page">The page.</param>
    /// <returns>The edited security settings.</returns>
    private static SecuritySettings Build(VmHardwareSettings settings, SecurityPageViewModel page)
    {
        var builder = new VmSettingsBuilder(settings);
        page.Contribute(builder);
        return builder.Security;
    }
}
