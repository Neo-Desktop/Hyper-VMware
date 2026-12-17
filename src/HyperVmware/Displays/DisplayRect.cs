namespace HyperVmware.Displays;

/// <summary>
/// A rectangle in desktop pixels. The right and bottom edges are not part of the rectangle.
/// </summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width. It must not be negative.</param>
/// <param name="Height">The height. It must not be negative.</param>
public readonly record struct DisplayRect(int X, int Y, int Width, int Height)
{
    /// <summary>The right edge (not included).</summary>
    public int Right => X + Width;

    /// <summary>The bottom edge (not included).</summary>
    public int Bottom => Y + Height;

    /// <summary>True when the rectangle has no area.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>
    /// Makes a rectangle from its edges.
    /// </summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge (not included).</param>
    /// <param name="bottom">The bottom edge (not included).</param>
    /// <returns>The rectangle.</returns>
    public static DisplayRect FromEdges(int left, int top, int right, int bottom)
        => new(left, top, right - left, bottom - top);

    /// <summary>
    /// Gives the smallest rectangle that contains this rectangle and the other rectangle.
    /// </summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>The bounding rectangle.</returns>
    public DisplayRect Union(DisplayRect other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return FromEdges(
            Math.Min(X, other.X),
            Math.Min(Y, other.Y),
            Math.Max(Right, other.Right),
            Math.Max(Bottom, other.Bottom));
    }

    /// <summary>
    /// Gives true when the two rectangles overlap or share a part of an edge.
    /// Two rectangles that touch only at a corner do not touch.
    /// </summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>True when the rectangles touch.</returns>
    public bool Touches(DisplayRect other)
    {
        bool xOverlap = X < other.Right && other.X < Right;
        bool yOverlap = Y < other.Bottom && other.Y < Bottom;
        bool xAdjacent = X == other.Right || other.X == Right;
        bool yAdjacent = Y == other.Bottom || other.Y == Bottom;
        return (xOverlap && yOverlap) || (xOverlap && yAdjacent) || (yOverlap && xAdjacent);
    }

    /// <summary>
    /// Gives the square of the distance between the centers of the two rectangles.
    /// The square is enough to compare distances, and it does not need a square root.
    /// </summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>The squared distance, in pixels squared, times 4.</returns>
    public long CenterDistanceSquared(DisplayRect other)
    {
        // Doubled centers keep the values whole numbers.
        long dx = (2L * X + Width) - (2L * other.X + other.Width);
        long dy = (2L * Y + Height) - (2L * other.Y + other.Height);
        return (dx * dx) + (dy * dy);
    }
}
