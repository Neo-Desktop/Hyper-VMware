namespace HyperVmware.Services;

/// <summary>
/// One relative pointer event for a PS/2 mouse: a movement, wheel steps and a change of the buttons.
/// </summary>
/// <param name="Dx">The horizontal movement in pixels. Positive moves to the right.</param>
/// <param name="Dy">The vertical movement in pixels, as on the screen. Positive moves down.</param>
/// <param name="WheelSteps">The wheel steps. Positive turns the wheel away from the user (scroll up).</param>
/// <param name="Previous">The buttons that were down before this event.</param>
/// <param name="Current">The buttons that are down after this event. The wheel bits are not used.</param>
public readonly record struct RelativePointerInput(int Dx, int Dy, int WheelSteps, PointerButtons Previous, PointerButtons Current)
{
    /// <summary>True when the event changes no button and turns no wheel step: it is only a movement.</summary>
    public bool IsMoveOnly => WheelSteps == 0 && Previous == Current;

    /// <summary>True when the event does nothing.</summary>
    public bool IsEmpty => IsMoveOnly && Dx == 0 && Dy == 0;

    /// <summary>
    /// Divides the movement into steps that each fit in a signed byte (-127 to 127), the parameter type of
    /// Msvm_Ps2Mouse.SetRelativePosition. The steps go in the same direction as the full movement.
    /// </summary>
    /// <returns>The steps. No step for an event with no movement.</returns>
    public IEnumerable<(sbyte Dx, sbyte Dy)> SplitMovement()
    {
        const int Max = sbyte.MaxValue;
        int dx = Dx, dy = Dy;
        while (dx != 0 || dy != 0)
        {
            int sx = Math.Clamp(dx, -Max, Max);
            int sy = Math.Clamp(dy, -Max, Max);
            dx -= sx;
            dy -= sy;
            yield return ((sbyte)sx, (sbyte)sy);
        }
    }
}

/// <summary>
/// Keeps the pointer events that wait for the host, in order. A movement joins the last waiting movement, so that a slow host
/// gets fewer, larger movements. A button change or a wheel step is always a separate event, so that no click is lost.
/// </summary>
/// <remarks>The class is not thread safe. The console uses it on the UI thread only.</remarks>
public sealed class RelativePointerQueue
{
    private readonly List<RelativePointerInput> _items = new();
    private PointerButtons _buttons;

    /// <summary>The buttons that are down after the last event that the queue got.</summary>
    public PointerButtons Buttons => _buttons;

    /// <summary>The number of waiting events.</summary>
    public int Count => _items.Count;

    /// <summary>
    /// Adds a movement. It joins the last waiting event when that event is only a movement.
    /// </summary>
    /// <param name="dx">The horizontal movement in pixels.</param>
    /// <param name="dy">The vertical movement in pixels, positive down.</param>
    public void Move(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
        {
            return;
        }

        int last = _items.Count - 1;
        if (last >= 0 && _items[last].IsMoveOnly)
        {
            RelativePointerInput item = _items[last];
            _items[last] = item with { Dx = item.Dx + dx, Dy = item.Dy + dy };
        }
        else
        {
            _items.Add(new RelativePointerInput(dx, dy, 0, _buttons, _buttons));
        }
    }

    /// <summary>
    /// Adds a change of the buttons. Nothing is added when the buttons do not change.
    /// </summary>
    /// <param name="buttons">The buttons that are down now.</param>
    public void SetButtons(PointerButtons buttons)
    {
        if (buttons == _buttons)
        {
            return;
        }

        _items.Add(new RelativePointerInput(0, 0, 0, _buttons, buttons));
        _buttons = buttons;
    }

    /// <summary>
    /// Adds wheel steps.
    /// </summary>
    /// <param name="steps">The steps. Positive scrolls up.</param>
    public void Wheel(int steps)
    {
        if (steps != 0)
        {
            _items.Add(new RelativePointerInput(0, 0, steps, _buttons, _buttons));
        }
    }

    /// <summary>
    /// Takes the oldest waiting event.
    /// </summary>
    /// <param name="input">The event.</param>
    /// <returns>False when no event waits.</returns>
    public bool TryTake(out RelativePointerInput input)
    {
        if (_items.Count == 0)
        {
            input = default;
            return false;
        }

        input = _items[0];
        _items.RemoveAt(0);
        return true;
    }
}
