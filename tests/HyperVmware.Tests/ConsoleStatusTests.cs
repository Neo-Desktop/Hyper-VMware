using System.Windows;
using HyperVmware.Consoles;
using HyperVmware.Converters;
using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the console bar status: the short state, the messages of the console and the narrow toolbar.
/// </summary>
public sealed class ConsoleStatusTests
{
    /// <summary>
    /// The short state has one word for each state. The full status stays in StatusText, for the tooltip.
    /// </summary>
    [Fact]
    public void StateTextIsShort()
    {
        var console = new TestConsole();
        Assert.Equal("Disconnected", console.StateText);

        console.SetState(ConsoleState.Connecting);
        Assert.Equal("Connecting...", console.StateText);

        console.SetState(ConsoleState.Connected);
        Assert.Equal("Connected", console.StateText);
        Assert.Equal("Connected (test)", console.StatusText);
    }

    /// <summary>
    /// An error of a disconnected console shows as an error box. The next connection removes it.
    /// An error text of a connected console shows as a warning, and stays after a new connection.
    /// </summary>
    [Fact]
    public void ErrorTextShowsNotices()
    {
        var console = new TestConsole();
        console.SetError("Remote Desktop disconnect reason 2308.");
        ConsoleNotice error = Assert.Single(console.Notices);
        Assert.Equal(NoticeSeverity.Error, error.Severity);

        console.SetState(ConsoleState.Connected);
        Assert.Empty(console.Notices);

        console.SetError("The console uses a basic session.");
        Assert.Equal(NoticeSeverity.Warning, Assert.Single(console.Notices).Severity);

        console.SetState(ConsoleState.Connecting);
        console.SetState(ConsoleState.Connected);
        Assert.Single(console.Notices);
    }

    /// <summary>
    /// ShowNotice adds an information box that closes by itself.
    /// </summary>
    [Fact]
    public void ShowNoticeAddsInformation()
    {
        var console = new TestConsole();
        console.ShowNotice("12 characters were not typed.", NoticeSeverity.Info);
        Assert.NotNull(Assert.Single(console.Notices).ExpiresAt);
    }

    /// <summary>
    /// The toolbar button goes between the real size and the last stretch mode, and the console tells its owner to keep each change.
    /// Settings that come from the owner change the view, but do not go back to the owner.
    /// </summary>
    [Fact]
    public void ScaleModeChangesViewAndSettings()
    {
        var console = new TestConsole();
        int saves = 0;
        console.SessionSettingsChanged += (_, _) => saves++;
        Assert.Equal(DisplayScaleMode.KeepAspectRatio, console.ScaleMode);

        console.ScaleModeCommand.Execute(DisplayScaleMode.FreeStretch);
        console.ToggleStretchCommand.Execute(null);
        Assert.False(console.IsStretched);
        console.ToggleStretchCommand.Execute(null);
        Assert.Equal(DisplayScaleMode.FreeStretch, console.SessionSettings.ScaleMode);
        Assert.Equal([DisplayScaleMode.FreeStretch, DisplayScaleMode.RealSize, DisplayScaleMode.FreeStretch], console.AppliedModes);
        Assert.Equal(3, saves);

        console.UseSessionSettings(new VmDisplaySettings());
        Assert.Equal(DisplayScaleMode.KeepAspectRatio, console.AppliedModes[^1]);
        Assert.Equal(3, saves);
    }

    /// <summary>
    /// The toolbar labels hide below their width, and show before the first layout.
    /// </summary>
    /// <param name="width">The toolbar width.</param>
    /// <param name="expected">The expected visibility.</param>
    [Theory]
    [InlineData(1200.0, Visibility.Visible)]
    [InlineData(1150.0, Visibility.Visible)]
    [InlineData(1149.0, Visibility.Collapsed)]
    [InlineData(0.0, Visibility.Visible)]
    public void LabelsHideWhenNarrow(double width, Visibility expected)
    {
        var converter = new WidthToVisibilityConverter();
        Assert.Equal(expected, converter.Convert(width, typeof(Visibility), "1150", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expected, converter.Convert(width, typeof(Visibility), 1150.0, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A console for the tests. It does not connect and has no view.
    /// </summary>
    private sealed class TestConsole : VmConsoleBase
    {
        /// <summary>
        /// Makes the test console.
        /// </summary>
        public TestConsole()
            : base(Guid.NewGuid().ToString(), "Test")
        {
        }

        /// <inheritdoc />
        public override FrameworkElement View => throw new NotSupportedException();

        /// <inheritdoc />
        public override string KindText => "test";

        /// <summary>The scale modes that the console applied, in order.</summary>
        public List<DisplayScaleMode> AppliedModes { get; } = [];

        /// <summary>
        /// Changes the state, as a connection does.
        /// </summary>
        /// <param name="state">The new state.</param>
        public void SetState(ConsoleState state)
        {
            State = state;
            if (state == ConsoleState.Connected)
            {
                ErrorText = null;
            }
        }

        /// <summary>
        /// Sets the error text, as a failed connection does.
        /// </summary>
        /// <param name="text">The error text.</param>
        public void SetError(string text) => ErrorText = text;

        /// <inheritdoc />
        public override void Connect()
        {
        }

        /// <inheritdoc />
        public override void Disconnect()
        {
        }

        /// <inheritdoc />
        protected override void ApplyScaleMode(DisplayScaleMode mode) => AppliedModes.Add(mode);
    }
}
