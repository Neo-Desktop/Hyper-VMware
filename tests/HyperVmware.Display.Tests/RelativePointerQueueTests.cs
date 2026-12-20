using HyperVmware.Services;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for the PS/2 pointer path of the console: <see cref="RelativePointerQueue"/> and <see cref="RelativePointerInput"/>.
/// </summary>
public sealed class RelativePointerQueueTests
{
    /// <summary>
    /// Movements that wait for the host join into one event.
    /// </summary>
    [Fact]
    public void MovementsJoin()
    {
        var queue = new RelativePointerQueue();
        queue.Move(3, -2);
        queue.Move(4, 5);
        queue.Move(0, 0);

        Assert.Equal(1, queue.Count);
        Assert.True(queue.TryTake(out RelativePointerInput input));
        Assert.Equal(new RelativePointerInput(7, 3, 0, PointerButtons.None, PointerButtons.None), input);
        Assert.False(queue.TryTake(out _));
    }

    /// <summary>
    /// A click between two movements keeps its order and its press and release, so that the guest gets the click
    /// at the correct position.
    /// </summary>
    [Fact]
    public void ClickKeepsOrder()
    {
        var queue = new RelativePointerQueue();
        queue.Move(10, 0);
        queue.SetButtons(PointerButtons.Left);
        queue.SetButtons(PointerButtons.Left);
        queue.SetButtons(PointerButtons.None);
        queue.Move(0, 10);

        RelativePointerInput[] items = TakeAll(queue);
        Assert.Equal(
            new[]
            {
                new RelativePointerInput(10, 0, 0, PointerButtons.None, PointerButtons.None),
                new RelativePointerInput(0, 0, 0, PointerButtons.None, PointerButtons.Left),
                new RelativePointerInput(0, 0, 0, PointerButtons.Left, PointerButtons.None),
                new RelativePointerInput(0, 10, 0, PointerButtons.None, PointerButtons.None),
            },
            items);
    }

    /// <summary>
    /// A movement after a button change does not join the button event. It carries the buttons that are down, for a drag.
    /// </summary>
    [Fact]
    public void DragCarriesButtons()
    {
        var queue = new RelativePointerQueue();
        queue.SetButtons(PointerButtons.Right);
        queue.Move(1, 1);
        queue.Move(1, 1);
        queue.Wheel(-2);

        RelativePointerInput[] items = TakeAll(queue);
        Assert.Equal(3, items.Length);
        Assert.Equal(new RelativePointerInput(2, 2, 0, PointerButtons.Right, PointerButtons.Right), items[1]);
        Assert.Equal(new RelativePointerInput(0, 0, -2, PointerButtons.Right, PointerButtons.Right), items[2]);
        Assert.Equal(PointerButtons.Right, queue.Buttons);
    }

    /// <summary>
    /// A large movement divides into steps that fit in a signed byte, with the same sum and direction.
    /// </summary>
    [Fact]
    public void SplitFitsSignedByte()
    {
        var input = new RelativePointerInput(300, -130, 0, PointerButtons.None, PointerButtons.None);
        (sbyte Dx, sbyte Dy)[] steps = input.SplitMovement().ToArray();

        Assert.Equal(new (sbyte, sbyte)[] { (127, -127), (127, -3), (46, 0) }, steps);
        Assert.Equal(300, steps.Sum(s => s.Dx));
        Assert.Equal(-130, steps.Sum(s => s.Dy));
        Assert.Empty(new RelativePointerInput(0, 0, 1, PointerButtons.None, PointerButtons.None).SplitMovement());
    }

    /// <summary>
    /// Takes all waiting events.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <returns>The events, oldest first.</returns>
    private static RelativePointerInput[] TakeAll(RelativePointerQueue queue)
    {
        var list = new List<RelativePointerInput>();
        while (queue.TryTake(out RelativePointerInput input))
        {
            list.Add(input);
        }

        return list.ToArray();
    }
}
