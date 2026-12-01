using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// When a log keeps a turn of the mouse wheel and when it hands it to the page (2026-12-01).
/// </summary>
/// <remarks>
/// Positive turns go towards the top, negative towards the bottom, as WPF reports them. Each
/// end is checked from both sides, so a rule that kept the wheel at an end - the fault being
/// repaired - or handed it over in the middle fails a row.
/// </remarks>
public sealed class WheelHandoverTests
{
    [Theory]

    // In the middle the log scrolls, either way.
    [InlineData(100, 300, 120, true)]
    [InlineData(100, 300, -120, true)]

    // At the top, up goes to the page and down stays.
    [InlineData(0, 300, 120, false)]
    [InlineData(0, 300, -120, true)]

    // At the bottom, down goes to the page and up stays.
    [InlineData(300, 300, -120, false)]
    [InlineData(300, 300, 120, true)]

    // Within half a pixel of an end counts as the end.
    [InlineData(299.7, 300, -120, false)]
    [InlineData(0.3, 300, 120, false)]

    // A log with nothing to scroll - empty, or short - never keeps the wheel.
    [InlineData(0, 0, 120, false)]
    [InlineData(0, 0, -120, false)]

    // No turn at all keeps nothing.
    [InlineData(100, 300, 0, false)]
    public void ALogKeepsTheWheelOnlyWhileItCanMoveThatWay(double offset, double scrollable, int delta, bool keeps)
    {
        Assert.Equal(keeps, WheelHandover.Keeps(offset, scrollable, delta));
    }
}
