using HyperVmware.ViewModels;

namespace HyperVmware.Performance;

/// <summary>
/// The data of one performance graph: one or two series of values, the top of the scale and the current values as text.
/// The graph control draws it again each time <see cref="Revision"/> changes.
/// </summary>
public sealed class PerformanceGraph : ObservableObject
{
    private readonly Func<double, string> _format;
    private readonly Func<double, double> _scale;
    private int _revision;
    private double _maximum;

    /// <summary>
    /// Makes an empty graph.
    /// </summary>
    /// <param name="title">The title, for example "CPU".</param>
    /// <param name="capacity">The number of values that the graph shows.</param>
    /// <param name="format">Changes a value to text, for example "37%".</param>
    /// <param name="scale">Gives the top of the scale from the largest value in the graph.</param>
    /// <param name="primaryLabel">The name of the first series, for example "Read". Empty for a graph with one series.</param>
    /// <param name="secondaryLabel">The name of the second series, for example "Write". Null for a graph with one series.</param>
    public PerformanceGraph(
        string title,
        int capacity,
        Func<double, string> format,
        Func<double, double> scale,
        string primaryLabel = "",
        string? secondaryLabel = null)
    {
        Title = title;
        _format = format;
        _scale = scale;
        PrimaryLabel = primaryLabel;
        SecondaryLabel = secondaryLabel;
        Primary = new PerformanceHistory(capacity);
        Secondary = secondaryLabel is null ? null : new PerformanceHistory(capacity);
        _maximum = scale(0);
    }

    /// <summary>The title, for example "CPU".</summary>
    public string Title { get; }

    /// <summary>The name of the first series. Empty for a graph with one series.</summary>
    public string PrimaryLabel { get; }

    /// <summary>The name of the second series. Null for a graph with one series.</summary>
    public string? SecondaryLabel { get; }

    /// <summary>True when the graph has a second series.</summary>
    public bool HasSecondary => Secondary is not null;

    /// <summary>The values of the first series.</summary>
    public PerformanceHistory Primary { get; }

    /// <summary>The values of the second series. Null for a graph with one series.</summary>
    public PerformanceHistory? Secondary { get; }

    /// <summary>The top of the scale. The graph control draws this value at the top edge.</summary>
    public double Maximum => _maximum;

    /// <summary>The top of the scale as text, for example "100%" or "2 MB/s".</summary>
    public string MaximumText => _format(_maximum);

    /// <summary>The newest value of the first series as text.</summary>
    public string PrimaryText => _format(Primary.Latest);

    /// <summary>The newest value of the second series as text. An empty string for a graph with one series.</summary>
    public string SecondaryText => Secondary is null ? string.Empty : _format(Secondary.Latest);

    /// <summary>A number that changes each time the values change. The graph control watches it.</summary>
    public int Revision => _revision;

    /// <summary>
    /// Adds one value to each series and finds the scale again.
    /// </summary>
    /// <param name="primary">The value of the first series.</param>
    /// <param name="secondary">The value of the second series. Ignored for a graph with one series.</param>
    public void Add(double primary, double secondary = 0)
    {
        Primary.Add(primary);
        Secondary?.Add(secondary);
        Changed();
    }

    /// <summary>
    /// Removes all values.
    /// </summary>
    public void Clear()
    {
        Primary.Clear();
        Secondary?.Clear();
        Changed();
    }

    /// <summary>
    /// Finds the scale again, for example after the memory of the virtual machine changed.
    /// </summary>
    public void Rescale() => Changed();

    /// <summary>
    /// Finds the top of the scale and sends the change events.
    /// </summary>
    private void Changed()
    {
        double max = Math.Max(Primary.Max(), Secondary?.Max() ?? 0);
        _maximum = _scale(max);
        _revision++;
        OnPropertyChanged(nameof(Maximum));
        OnPropertyChanged(nameof(MaximumText));
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(SecondaryText));
        OnPropertyChanged(nameof(Revision));
    }
}
