namespace HyperVmware.Performance;

/// <summary>
/// Keeps the last values of one performance counter in a ring buffer of fixed size.
/// When the buffer is full, a new value replaces the oldest value. The class does not allocate after construction.
/// </summary>
public sealed class PerformanceHistory
{
    private readonly double[] _values;
    private int _start;
    private int _count;

    /// <summary>
    /// Makes an empty history.
    /// </summary>
    /// <param name="capacity">The maximum number of values. It must be 2 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is less than 2.</exception>
    public PerformanceHistory(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 2);
        _values = new double[capacity];
    }

    /// <summary>The maximum number of values.</summary>
    public int Capacity => _values.Length;

    /// <summary>The number of values in the history.</summary>
    public int Count => _count;

    /// <summary>The newest value. Zero when the history is empty.</summary>
    public double Latest => _count == 0 ? 0 : this[_count - 1];

    /// <summary>
    /// Gets a value by its position. Position 0 is the oldest value.
    /// </summary>
    /// <param name="index">The position, from 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The position is not in the history.</exception>
    public double this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            int i = _start + index;
            return _values[i >= _values.Length ? i - _values.Length : i];
        }
    }

    /// <summary>
    /// Adds a value. A value that is not a finite number, or that is less than zero, is kept as zero.
    /// </summary>
    /// <param name="value">The new value.</param>
    public void Add(double value)
    {
        double safe = double.IsFinite(value) && value > 0 ? value : 0;
        if (_count < _values.Length)
        {
            int i = _start + _count;
            _values[i >= _values.Length ? i - _values.Length : i] = safe;
            _count++;
            return;
        }

        _values[_start] = safe;
        _start = _start + 1 == _values.Length ? 0 : _start + 1;
    }

    /// <summary>
    /// Gives the largest value. Zero when the history is empty.
    /// The search is linear, but the history is small (one value for each sample on the screen).
    /// </summary>
    /// <returns>The largest value.</returns>
    public double Max()
    {
        double max = 0;
        for (int i = 0; i < _count; i++)
        {
            int j = _start + i;
            double v = _values[j >= _values.Length ? j - _values.Length : j];
            if (v > max)
            {
                max = v;
            }
        }

        return max;
    }

    /// <summary>
    /// Removes all values.
    /// </summary>
    public void Clear()
    {
        _start = 0;
        _count = 0;
    }
}
