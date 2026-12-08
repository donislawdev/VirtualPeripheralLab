using Vpl.Application.Narration;

namespace Vpl.Gui;

/// <summary>The narrator of the run screen: every line in the screen's language, into its log.</summary>
/// <remarks>
/// 🔴 IT NEVER WAITS FOR THE INTERFACE THREAD. The run speaks from a worker thread, and a line
/// handed over synchronously would make the run wait for the screen - which is how a screen
/// that is itself waiting for the run turns into a deadlock. So a line is rendered here, on the
/// run's thread, and handed to the log to be added when the interface gets to it. Lines keep
/// their order, because the hand over keeps the order it was given.
///
/// Rendering is pure - a catalogue lookup and a format - so it is safe from any thread, which
/// the last resort needs: it renders the release sentences on whichever thread ends the
/// process.
///
/// It touches no WPF type. What carries a line to the screen is handed in, so a test can
/// collect the lines in a list.
/// </remarks>
public sealed class ScreenNarrator : INarrator
{
    private readonly string culture;
    private readonly Action<string> handOver;

    /// <param name="culture">The language the screen was opened in.</param>
    /// <param name="handOver">
    /// Takes a finished line to the screen without waiting for it to be shown - the screen
    /// passes a queued call onto its own thread.
    /// </param>
    public ScreenNarrator(string culture, Action<string> handOver)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(handOver);

        this.culture = culture;
        this.handOver = handOver;
    }

    /// <inheritdoc/>
    public void Say(NarratorLine line) => this.handOver(this.Render(line));

    /// <inheritdoc/>
    /// <remarks>
    /// The same as Say. Queuing a line for the interface thread does not fail the way a full
    /// disk under a redirected channel does - a screen that has already closed simply never
    /// runs the queued call - so there is nothing here for this method to swallow.
    /// </remarks>
    public void TrySay(NarratorLine line) => this.Say(line);

    /// <inheritdoc/>
    /// <remarks>
    /// An argument that is itself a line is rendered first, as on the command line: the reason
    /// a rule could not be judged is a key, and its sentence sits inside the sentence about that
    /// rule.
    /// </remarks>
    public string Render(NarratorLine line) => Render(line, this.culture);

    /// <summary>A line in the given language, for a screen that shows one without a log - the result card.</summary>
    public static string Render(NarratorLine line, string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (line.AsIs is { } words)
        {
            return words;
        }

        object?[] arguments = [.. line.Arguments.Select(argument => argument is NarratorLine inner ? Render(inner, culture) : argument)];

        return UiStrings.Render(line.Key!, culture, arguments!);
    }
}
