using System.Windows.Media;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the one part of the title bar that can be wrong without anything saying so.
/// </summary>
/// <remarks>
/// The rest of that work cannot be tested here and it is worth writing down why rather than
/// leaving a gap that reads like coverage. Whether the window manager honoured the request is a
/// question about pixels on a live desktop, and this suite has no desktop - the answer to it is
/// a screenshot and a person, which is rule 13 section 8 and the reason that step exists.
///
/// The byte order is the opposite case. It is pure arithmetic, it is wrong in a way that
/// produces a PLAUSIBLE COLOUR rather than an error, and a plausible wrong colour on a title bar
/// is exactly the kind of thing that survives a glance at a screenshot.
/// </remarks>
public sealed class TitleBarTests
{
    [Fact]
    public void AColourIsPackedBlueHighAndRedLow()
    {
        // Three DIFFERENT bytes on purpose. The window manager wants 0x00BBGGRR, which is the
        // reverse of every other colour in this product, and a grey would pass whichever way
        // round it went - so a grey here would be a test that cannot fail.
        Color colour = Color.FromRgb(0x11, 0x22, 0x33);

        Assert.Equal(0x00332211, TitleBar.ToColorRef(colour));
    }

    [Fact]
    public void TheColourActuallyUsedSurvivesTheTrip()
    {
        // The window background this hands to the frame today. This one IS a grey and proves
        // nothing about order - it is here to catch a packing change that breaks the real
        // value while the test above still passes, which is a different mistake.
        Color surfaceBase = Color.FromRgb(0x1B, 0x1B, 0x1B);

        Assert.Equal(0x001B1B1B, TitleBar.ToColorRef(surfaceBase));
    }

    [Fact]
    public void TheTopByteIsLeftAloneBecauseTheWindowManagerReadsItAsZero()
    {
        // A colour with every channel at maximum must not spill into the high byte. If it does,
        // the value stops being a COLORREF and the frame gets a number rather than a colour.
        Color white = Color.FromRgb(0xFF, 0xFF, 0xFF);

        Assert.Equal(0x00FFFFFF, TitleBar.ToColorRef(white));
    }
}
