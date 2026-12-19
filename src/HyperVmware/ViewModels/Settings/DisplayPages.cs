using System.Globalization;
using HyperVmware.Models.Settings;
using HyperVmware.SettingsRules;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The "Display" hardware page: the screen resolution of the synthetic display controller, as Set-VMVideo does.
/// Hyper-V accepts a change only while the virtual machine is off.
/// </summary>
public sealed class DisplayPageViewModel : SettingsPageViewModel
{
    private readonly VideoSettings _video;
    private VideoResolutionMode _mode;
    private int _width;
    private int _height;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="video">The display settings.</param>
    public DisplayPageViewModel(VmHardwareSettings original, VideoSettings video)
        : base(original)
    {
        _video = video;
        _mode = video.Mode;
        _width = video.Width;
        _height = video.Height;
    }

    /// <summary>The choices for the resolution mode.</summary>
    public static IReadOnlyList<Choice<VideoResolutionMode>> ModeChoices { get; } = new[]
    {
        new Choice<VideoResolutionMode>(VideoResolutionMode.Default, "Use the default resolution"),
        new Choice<VideoResolutionMode>(VideoResolutionMode.Maximum, "Allow all resolutions up to the maximum"),
        new Choice<VideoResolutionMode>(VideoResolutionMode.Single, "Use only one resolution"),
    };

    /// <summary>The screen sizes in the drop-down list, for example "1920 x 1080".</summary>
    public static IReadOnlyList<string> SizePresets { get; } =
        SettingsFieldRules.ResolutionPresets.Select(p => FormatSize(p.Width, p.Height)).ToList();

    /// <inheritdoc />
    public override string Title => "Display";

    /// <inheritdoc />
    public override string Glyph => "\uE7F4";

    /// <inheritdoc />
    public override string Summary => Mode == VideoResolutionMode.Default ? "Default resolution" : FormatSize(Width, Height);

    /// <inheritdoc />
    public override int SortRank => 70;

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;

    /// <summary>How Hyper-V selects the resolutions.</summary>
    public VideoResolutionMode Mode
    {
        get => _mode;
        set
        {
            if (Edit(ref _mode, value))
            {
                OnPropertyChanged(nameof(UsesSize));
            }
        }
    }

    /// <summary>True when the width and the height apply: the maximum and the single modes.</summary>
    public bool UsesSize => Mode != VideoResolutionMode.Default;

    /// <summary>The horizontal resolution in pixels.</summary>
    public int Width
    {
        get => _width;
        set
        {
            if (Edit(ref _width, value))
            {
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    /// <summary>The vertical resolution in pixels.</summary>
    public int Height
    {
        get => _height;
        set
        {
            if (Edit(ref _height, value))
            {
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    /// <summary>
    /// The size as text, for example "1920 x 1080", for the drop-down list. Text that is not a size does not change the values.
    /// </summary>
    public string SizeText
    {
        get => FormatSize(Width, Height);
        set
        {
            if (TryParseSize(value, out int width, out int height))
            {
                Width = width;
                Height = height;
            }
        }
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.Video = _video with { Mode = Mode, Width = Width, Height = Height };

    /// <inheritdoc />
    protected override string? Validate() => UsesSize ? SettingsFieldRules.ValidateResolution(Width, Height) : null;

    /// <summary>
    /// Writes a screen size as text.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>The text, for example "1920 x 1080".</returns>
    public static string FormatSize(int width, int height) =>
        string.Create(CultureInfo.InvariantCulture, $"{width} x {height}");

    /// <summary>
    /// Reads a screen size text such as "1920 x 1080" or "1920x1080".
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>True when the text has two numbers.</returns>
    public static bool TryParseSize(string? text, out int width, out int height)
    {
        width = 0;
        height = 0;
        string[] parts = (text ?? string.Empty).Split(new[] { 'x', 'X', '×' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out width)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out height);
    }
}

/// <summary>
/// The "Battery" hardware page. With a virtual battery, the guest sees the battery of the host, for example on a laptop.
/// Hyper-V accepts a change only while the virtual machine is off.
/// </summary>
public sealed class BatteryPageViewModel : SettingsPageViewModel
{
    private readonly BatterySettings _battery;
    private bool _enabled;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="battery">The battery settings.</param>
    public BatteryPageViewModel(VmHardwareSettings original, BatterySettings battery)
        : base(original)
    {
        _battery = battery;
        _enabled = battery.Enabled;
    }

    /// <inheritdoc />
    public override string Title => "Battery";

    /// <inheritdoc />
    public override string Glyph => "\uE83F";

    /// <inheritdoc />
    public override string Summary => Enabled ? "Host battery" : "Not present";

    /// <inheritdoc />
    public override int SortRank => 71;

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;

    /// <summary>True to give the virtual machine a battery that shows the battery of the host.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Edit(ref _enabled, value);
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.Battery = _battery with { Enabled = Enabled };
}
