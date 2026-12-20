using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Xml.Linq;
using HyperVmware.Themes;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the light and dark themes. Most tests read the XAML files as XML and do not start WPF.
/// </summary>
public sealed class ThemeTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// The registry value 0 is the dark theme. All other values, and a missing value, are the light theme.
    /// </summary>
    /// <param name="value">The value of AppsUseLightTheme.</param>
    /// <param name="expected">The expected theme.</param>
    [Theory]
    [InlineData(0, AppTheme.Dark)]
    [InlineData(1, AppTheme.Light)]
    [InlineData(null, AppTheme.Light)]
    [InlineData("0", AppTheme.Light)]
    public void RegistryValueGivesTheTheme(object? value, AppTheme expected) =>
        Assert.Equal(expected, WindowsSystemThemeSource.FromRegistryValue(value));

    /// <summary>
    /// The theme manager finds the palette in the merged dictionaries by its file name, with a relative or a pack URI.
    /// </summary>
    [Fact]
    public void PaletteFileNamesGiveTheTheme()
    {
        Assert.Equal(AppTheme.Light, ThemeManager.ThemeOfFile("Themes/Colors.Light.xaml"));
        Assert.Equal(AppTheme.Dark, ThemeManager.ThemeOfFile("pack://application:,,,/HyperVmware;component/Themes/Colors.Dark.xaml"));
        Assert.Null(ThemeManager.ThemeOfFile("Themes/Controls.xaml"));
    }

    /// <summary>
    /// The two palettes have the same brush keys, so that a change of theme leaves no color of the other theme.
    /// </summary>
    [Fact]
    public void PalettesHaveTheSameKeys()
    {
        var light = Palette(AppTheme.Light).Keys.Order().ToList();
        var dark = Palette(AppTheme.Dark).Keys.Order().ToList();
        Assert.Equal(light, dark);
    }

    /// <summary>
    /// Text has enough contrast in both palettes: at least 4.5 to 1, the WCAG AA value for normal text.
    /// </summary>
    /// <param name="theme">The theme.</param>
    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.Dark)]
    public void TextHasEnoughContrast(AppTheme theme)
    {
        var palette = Palette(theme);
        var pairs = new (string Text, string Back)[]
        {
            ("TextBrush", "PaneBrush"),
            ("TextBrush", "FrameBrush"),
            ("TextBrush", "ControlBrush"),
            ("TextBrush", "PopupBrush"),
            ("SubtleTextBrush", "PaneBrush"),
            ("SubtleTextBrush", "FrameBrush"),
            ("AccentBrush", "PaneBrush"),
            ("AccentDarkBrush", "FrameBrush"),
            ("SelectionTextBrush", "SelectionBrush"),
            ("ErrorBrush", "ErrorBackBrush"),
            ("TextBrush", "WarningBackBrush"),
            ("TextBrush", "ItemHoverBrush"),
            ("TextBrush", "ItemSelectedBrush"),
            ("TextBrush", "ItemSelectedInactiveBrush"),
            ("SubtleTextBrush", "ItemSelectedBrush"),
        };

        var failures = pairs
            .Select(p => (p.Text, p.Back, Ratio: Contrast(palette[p.Text], palette[p.Back])))
            .Where(p => p.Ratio < 4.5)
            .Select(p => $"{p.Text} on {p.Back}: {p.Ratio:F2}")
            .ToList();
        Assert.True(failures.Count == 0, $"{theme} palette has low contrast: " + string.Join(", ", failures));
    }

    /// <summary>
    /// The thumb and the arrows of a scroll bar can be seen on its track: a contrast of at least 3 to 1, as for other
    /// parts of a control that are not text.
    /// </summary>
    /// <param name="theme">The theme of the palette.</param>
    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.Dark)]
    public void ScrollBarThumbHasEnoughContrast(AppTheme theme)
    {
        Dictionary<string, string> palette = Palette(theme);
        string[] thumbs = { "ScrollBarThumbBrush", "ScrollBarThumbHoverBrush", "ScrollBarThumbPressedBrush" };

        var failures = thumbs
            .Select(t => (Thumb: t, Ratio: Contrast(palette[t], palette["ScrollBarTrackBrush"])))
            .Where(p => p.Ratio < 3)
            .Select(p => $"{p.Thumb} on ScrollBarTrackBrush: {p.Ratio:F2}")
            .ToList();
        Assert.True(failures.Count == 0, $"{theme} scroll bar has low contrast: " + string.Join(", ", failures));
    }

    /// <summary>
    /// The system colors of the dark palette have enough contrast: the standard templates of tree items, data grid cells,
    /// menus and tool tips put the system text color on the system background color.
    /// </summary>
    [Fact]
    public void DarkSystemColorsHaveEnoughContrast()
    {
        Dictionary<string, string> colors = SystemColors(AppTheme.Dark);
        var pairs = new (string Text, string Back)[]
        {
            ("WindowTextBrushKey", "WindowBrushKey"),
            ("ControlTextBrushKey", "ControlBrushKey"),
            ("HighlightTextBrushKey", "HighlightBrushKey"),
            ("InactiveSelectionHighlightTextBrushKey", "InactiveSelectionHighlightBrushKey"),
            ("MenuTextBrushKey", "MenuBrushKey"),
            ("InfoTextBrushKey", "InfoBrushKey"),
        };

        var failures = pairs
            .Select(p => (p.Text, p.Back, Ratio: Contrast(colors[p.Text], colors[p.Back])))
            .Where(p => p.Ratio < 4.5)
            .Select(p => $"{p.Text} on {p.Back}: {p.Ratio:F2}")
            .ToList();
        Assert.True(failures.Count == 0, "Dark system colors have low contrast: " + string.Join(", ", failures));
    }

    /// <summary>
    /// The item styles of lists, drop-down lists and data grids set their backgrounds from the item palette keys,
    /// so that no standard template paints a light background under light text.
    /// </summary>
    /// <param name="type">The item type.</param>
    [Theory]
    [InlineData("ListBoxItem")]
    [InlineData("ListViewItem")]
    [InlineData("ComboBoxItem")]
    [InlineData("DataGridRow")]
    [InlineData("DataGridCell")]
    [InlineData("TreeViewItem")]
    public void ItemStylesUseTheItemPalette(string type)
    {
        XElement root = XDocument.Load(SourceTree.AppFile("Themes/Controls.xaml")).Root!;
        XElement style = root.Elements(Presentation + "Style")
            .Single(s => s.Attribute(Xaml + "Key") is null && TypeName(s.Attribute("TargetType")!.Value) == type);

        // Follow BasedOn to the base style, because the triggers can be there.
        var chain = new List<XElement> { style };
        while (chain[^1].Attribute("BasedOn")?.Value is { } basedOn && basedOn.StartsWith("{StaticResource ", StringComparison.Ordinal))
        {
            string key = basedOn[16..^1].Trim();
            chain.Add(root.Elements(Presentation + "Style").Single(s => s.Attribute(Xaml + "Key")?.Value == key));
        }

        var backgrounds = chain.SelectMany(s => s.Descendants(Presentation + "Setter"))
            .Where(s => s.Attribute("Property")?.Value == "Background")
            .Select(s => s.Attribute("Value")?.Value ?? string.Empty)
            .ToList();
        Assert.NotEmpty(backgrounds);
        Assert.All(backgrounds, b => Assert.True(b == "Transparent" || b.StartsWith("{DynamicResource Item", StringComparison.Ordinal), $"{type} sets the background {b}."));
    }

    /// <summary>
    /// Lists, list views and scroll bars have their own templates. The standard Windows templates paint a disabled list white
    /// and a scroll bar light gray, also in the dark theme.
    /// </summary>
    /// <param name="type">The control type.</param>
    [Theory]
    [InlineData("ListBox")]
    [InlineData("ListView")]
    [InlineData("ScrollBar")]
    public void ControlsWithLightStandardTemplatesHaveTheirOwnTemplate(string type)
    {
        XElement style = XDocument.Load(SourceTree.AppFile("Themes/Controls.xaml")).Root!.Elements(Presentation + "Style")
            .Single(s => s.Attribute(Xaml + "Key") is null && TypeName(s.Attribute("TargetType")!.Value) == type);
        Assert.True(HasTemplateSetter(style), $"{type} has no template of its own.");
    }

    /// <summary>
    /// The menus, submenus and context menus have no scroll bar. Each scroll area in their templates uses the menu scroll style,
    /// which shows arrows only when the items are higher than the screen.
    /// </summary>
    [Fact]
    public void MenusHaveNoScrollBar()
    {
        XElement root = XDocument.Load(SourceTree.AppFile("Themes/Controls.xaml")).Root!;
        var menuTemplates = root.Descendants(Presentation + "ControlTemplate")
            .Where(t => TypeName(t.Attribute("TargetType")?.Value ?? string.Empty) is "MenuItem" or "ContextMenu")
            .ToList();
        var scrollViewers = menuTemplates.SelectMany(t => t.Descendants(Presentation + "ScrollViewer")).ToList();

        Assert.Equal(3, scrollViewers.Count);
        Assert.All(scrollViewers, v => Assert.Equal("{StaticResource MenuScrollViewer}", v.Attribute("Style")?.Value));
        Assert.DoesNotContain(
            root.Elements(Presentation + "Style").Single(s => s.Attribute(Xaml + "Key")?.Value == "MenuScrollViewer").Descendants(Presentation + "ScrollBar"),
            _ => true);
    }

    /// <summary>
    /// A view uses the palette brushes only with DynamicResource. A StaticResource reference would keep the color
    /// of the theme that was active when the view loaded.
    /// </summary>
    [Fact]
    public void ViewsUsePaletteBrushesDynamically()
    {
        var keys = Palette(AppTheme.Light).Keys.ToHashSet();
        var pattern = new Regex(@"\{StaticResource\s+(\w+)\s*\}", RegexOptions.CultureInvariant);
        var uses = new List<string>();
        foreach (string path in SourceTree.XamlFiles())
        {
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                uses.AddRange(pattern.Matches(lines[i])
                    .Where(m => keys.Contains(m.Groups[1].Value))
                    .Select(m => $"{Path.GetFileName(path)}:{i + 1} {m.Value}"));
            }
        }

        Assert.True(uses.Count == 0, "Use DynamicResource for palette brushes:" + Environment.NewLine + string.Join(Environment.NewLine, uses));
    }

    /// <summary>
    /// A style for a control that Controls.xaml styles must be based on that style, or set its own template.
    /// Otherwise the control gets the standard Windows template, which has light colors in the dark theme.
    /// </summary>
    [Fact]
    public void StylesOfThemedControlsAreBasedOnTheThemeStyle()
    {
        string controlsPath = SourceTree.AppFile("Themes/Controls.xaml");
        var themed = XDocument.Load(controlsPath).Root!.Elements(Presentation + "Style")
            .Where(s => s.Attribute(Xaml + "Key") is null)
            .Select(s => TypeName(s.Attribute("TargetType")!.Value))
            .ToHashSet();
        Assert.Contains("Button", themed);

        var problems = new List<string>();
        foreach (string path in SourceTree.XamlFiles().Where(p => !p.Equals(controlsPath, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (XElement style in XDocument.Load(path, LoadOptions.SetLineInfo).Descendants(Presentation + "Style"))
            {
                if (style.Attribute("TargetType") is not { } target || !themed.Contains(TypeName(target.Value)) ||
                    style.Attribute("BasedOn") is not null || HasTemplateSetter(style))
                {
                    continue;
                }

                problems.Add($"{Path.GetFileName(path)}:{((System.Xml.IXmlLineInfo)style).LineNumber} {target.Value}");
            }
        }

        Assert.True(problems.Count == 0, "Add BasedOn=\"{StaticResource {x:Type ...}}\" to:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// Reads the brushes of a palette file.
    /// </summary>
    /// <param name="theme">The theme of the palette.</param>
    /// <returns>The colors by key. System color keys are not included.</returns>
    private static Dictionary<string, string> Palette(AppTheme theme) =>
        XDocument.Load(SourceTree.AppFile($"Themes/Colors.{theme}.xaml")).Root!
            .Elements(Presentation + "SolidColorBrush")
            .Select(e => (Key: e.Attribute(Xaml + "Key")!.Value, Color: e.Attribute("Color")!.Value))
            .Where(e => !e.Key.StartsWith('{'))
            .ToDictionary(e => e.Key, e => e.Color);

    /// <summary>
    /// Reads the Windows system colors that a palette file sets.
    /// </summary>
    /// <param name="theme">The theme of the palette.</param>
    /// <returns>The colors by the name of the SystemColors key, for example "HighlightBrushKey".</returns>
    private static Dictionary<string, string> SystemColors(AppTheme theme) =>
        XDocument.Load(SourceTree.AppFile($"Themes/Colors.{theme}.xaml")).Root!
            .Elements(Presentation + "SolidColorBrush")
            .Select(e => (Key: e.Attribute(Xaml + "Key")!.Value, Color: e.Attribute("Color")!.Value))
            .Where(e => e.Key.StartsWith("{x:Static SystemColors.", StringComparison.Ordinal))
            .ToDictionary(e => e.Key["{x:Static SystemColors.".Length..^1], e => e.Color);

    /// <summary>
    /// Finds whether a style sets the Template property.
    /// </summary>
    /// <param name="style">The style element.</param>
    /// <returns>True when a direct setter of the style sets Template.</returns>
    private static bool HasTemplateSetter(XElement style) =>
        style.Elements(Presentation + "Setter").Any(s => s.Attribute("Property")?.Value == "Template");

    /// <summary>
    /// Gets the type name of a TargetType value: "Button" for both "Button" and "{x:Type Button}".
    /// </summary>
    /// <param name="targetType">The value of the TargetType attribute.</param>
    /// <returns>The type name.</returns>
    private static string TypeName(string targetType) =>
        targetType.StartsWith("{x:Type ", StringComparison.Ordinal) ? targetType[8..^1].Trim() : targetType;

    /// <summary>
    /// Menus open to the right, as in other Windows applications, also when the Windows handedness setting is "Right-handed".
    /// The test sets the cached WPF value to true, as Windows does for that setting, then applies the override.
    /// The test fails if a new version of WPF removes the private field that the override changes.
    /// </summary>
    [Fact]
    public void MenusOpenToTheRight()
    {
        FieldInfo? field = typeof(SystemParameters).GetField(
            StandardMenuPlacement.CacheFieldName, BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(field);

        _ = SystemParameters.MenuDropAlignment;
        field.SetValue(null, true);
        Assert.True(SystemParameters.MenuDropAlignment);

        Assert.True(StandardMenuPlacement.Apply());
        Assert.False(SystemParameters.MenuDropAlignment);
    }

    /// <summary>
    /// Calculates the WCAG contrast ratio of two colors.
    /// </summary>
    /// <param name="first">A color as #RRGGBB.</param>
    /// <param name="second">A color as #RRGGBB.</param>
    /// <returns>The ratio, from 1 to 21.</returns>
    private static double Contrast(string first, string second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>
    /// Calculates the relative luminance of a color, as WCAG 2 defines it.
    /// </summary>
    /// <param name="color">A color as #RRGGBB.</param>
    /// <returns>The luminance, from 0 to 1.</returns>
    private static double Luminance(string color)
    {
        Assert.Matches("^#[0-9A-Fa-f]{6}$", color);
        double Channel(int start)
        {
            double c = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }
}
