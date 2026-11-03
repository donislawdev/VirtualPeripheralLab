namespace Vpl.Gui;

/// <summary>
/// Decides the one moment a window that sizes itself to its content lets go of that size - W18,
/// OBS-98.
/// </summary>
/// <remarks>
/// 🔴 THE FIRST LAYOUT IS NOT ALWAYS THE CONTENT. Since R11 both device screens read their
/// scenario after the window has opened, so the first layout holds a status line and nothing
/// else. Letting the size go then left the window as tall as that line - measured on the live
/// screen 2026-11-03: the preview showed the plan's heading and no more, and the create screen's
/// main action sat under the window's edge.
///
/// So a window that knows content is coming says so before it opens, and the size goes once
/// BOTH have happened: the first layout, and the content arriving or turning out not to come. A
/// window that waits for nothing lets go at its first layout, exactly as before.
///
/// ⚠️ ONCE. Every later answer is no, because a window that resizes itself while somebody is
/// looking at it reads as a fault in the tool, and a size the person dragged must stay theirs.
///
/// It touches no WPF type, so it is testable without a desktop. <see cref="WindowSizing"/>
/// keeps one for each window and does what it answers.
/// </remarks>
public sealed class SizeHandover
{
    private bool waiting;
    private bool laidOut;
    private bool handedOver;

    /// <summary>Content will arrive after the window opens, so the size waits for it.</summary>
    /// <remarks>
    /// Asked for once the size has gone, it changes nothing: taking the size back would be the
    /// resize nobody asked for.
    /// </remarks>
    public void WaitForContent() => this.waiting = true;

    /// <summary>The window has been laid out for the first time.</summary>
    /// <returns>True when the size is to be handed over now.</returns>
    public bool LaidOut()
    {
        this.laidOut = true;
        return this.HandOverIfDue();
    }

    /// <summary>The content the window waited for is in, or is not coming.</summary>
    /// <returns>True when the size is to be handed over now.</returns>
    public bool ContentSettled()
    {
        this.waiting = false;
        return this.HandOverIfDue();
    }

    private bool HandOverIfDue()
    {
        if (this.handedOver || !this.laidOut || this.waiting)
        {
            return false;
        }

        this.handedOver = true;
        return true;
    }
}
