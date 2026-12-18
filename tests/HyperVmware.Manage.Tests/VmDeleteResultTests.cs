using HyperVmware.Manage;
using Xunit;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests the user text of <see cref="VmDeleteResult"/>.
/// </summary>
public class VmDeleteResultTests
{
    /// <summary>
    /// When all the disks were deleted, there is no text.
    /// </summary>
    [Fact]
    public void NoTextWhenAllDeleted()
    {
        Assert.Null(VmDeleteResult.Empty.Describe("A"));
        Assert.Null(new VmDeleteResult(new[] { @"D:\a.vhdx" }, Array.Empty<string>(), Array.Empty<string>()).Describe("A"));
    }

    /// <summary>
    /// The text lists the kept and the failed disks.
    /// </summary>
    [Fact]
    public void TextListsKeptAndFailedDisks()
    {
        string? text = new VmDeleteResult(Array.Empty<string>(), new[] { @"D:\kept.vhdx" }, new[] { @"D:\failed.vhdx" }).Describe("Web");

        Assert.NotNull(text);
        Assert.Contains("\"Web\" was deleted.", text);
        Assert.Contains(@"D:\kept.vhdx", text);
        Assert.Contains(@"D:\failed.vhdx", text);
    }
}
