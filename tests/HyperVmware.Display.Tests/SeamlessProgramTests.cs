using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="SeamlessProgram"/>.
/// </summary>
public class SeamlessProgramTests
{
    /// <summary>
    /// Makes sure that the parser splits a command line into the path and the arguments.
    /// </summary>
    /// <param name="line">The command line.</param>
    /// <param name="path">The expected path.</param>
    /// <param name="arguments">The expected arguments.</param>
    /// <param name="name">The expected display name.</param>
    [Theory]
    [InlineData("notepad.exe", "notepad.exe", "", "notepad")]
    [InlineData("  notepad.exe   C:\\a.txt ", "notepad.exe", "C:\\a.txt", "notepad")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" -x \"y z\"", "C:\\Program Files\\App\\app.exe", "-x \"y z\"", "app")]
    [InlineData("%SystemRoot%\\System32\\cmd.exe /k dir", "%SystemRoot%\\System32\\cmd.exe", "/k dir", "cmd")]
    [InlineData("C:/Tools/run", "C:/Tools/run", "", "run")]
    [InlineData(".hidden", ".hidden", "", ".hidden")]
    public void TryParse_SplitsPathAndArguments(string line, string path, string arguments, string name)
    {
        Assert.True(SeamlessProgram.TryParse(line, out SeamlessProgram? program));
        Assert.Equal(path, program!.ExecutablePath);
        Assert.Equal(arguments, program.Arguments);
        Assert.Equal(name, program.DisplayName);
    }

    /// <summary>
    /// Makes sure that the parser rejects an empty line and a quotation mark that is not closed.
    /// </summary>
    /// <param name="line">The command line.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"C:\\no end.exe")]
    [InlineData("\"\" -x")]
    public void TryParse_RejectsBadLines(string? line)
    {
        Assert.False(SeamlessProgram.TryParse(line, out SeamlessProgram? program));
        Assert.Null(program);
    }

    /// <summary>
    /// Makes sure that a parsed command line gives the same command line again.
    /// </summary>
    /// <param name="line">The command line, in its normal form.</param>
    [Theory]
    [InlineData("notepad.exe")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" -x")]
    [InlineData("cmd.exe /k echo %USERNAME%")]
    public void ToCommandLine_RoundTrips(string line)
    {
        Assert.True(SeamlessProgram.TryParse(line, out SeamlessProgram? program));
        Assert.Equal(line, program!.ToCommandLine());
    }

    /// <summary>
    /// Makes sure that the expand flags follow the environment variables in the values.
    /// </summary>
    [Fact]
    public void ExpandFlags_FollowEnvironmentVariables()
    {
        Assert.True(SeamlessProgram.Shell.ExpandPath);
        Assert.False(SeamlessProgram.Shell.ExpandArguments);

        var program = new SeamlessProgram("x", "C:\\x.exe", "%TEMP%\\a", "C:\\");
        Assert.False(program.ExpandPath);
        Assert.True(program.ExpandArguments);
        Assert.True((program with { WorkingDirectory = "%USERPROFILE%" }).ExpandPath);
    }

    /// <summary>
    /// Makes sure that the shell is the first built-in program.
    /// </summary>
    [Fact]
    public void BuiltIn_StartsWithShell()
    {
        Assert.Same(SeamlessProgram.Shell, SeamlessProgram.BuiltIn[0]);
        Assert.All(SeamlessProgram.BuiltIn, p => Assert.StartsWith("%SystemRoot%", p.ExecutablePath));
    }
}
