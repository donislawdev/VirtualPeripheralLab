namespace Vpl.Application.Narration;

/// <summary>
/// The port a use case speaks through - the glossary's narrator.
/// </summary>
/// <remarks>
/// Each surface renders a line with its own catalogue: the command line on its diagnostic
/// channel, in English, and a screen in the language it was opened in. The use case decides
/// WHICH sentence and in what order. It never decides the words, and it hands over a path or a
/// name as it is: making it safe to show is the renderer's part (VerbatimDisplay.InASentence).
///
/// ⚠️ NOT A LOG. Nothing said here is kept, and the machine report is a different thing on a
/// different channel - the separation of channels is a contract (rule 09 section 7).
/// </remarks>
public interface INarrator
{
    /// <summary>Says one line now.</summary>
    /// <remarks>
    /// May throw when the surface cannot say it - a full disk under a redirected channel does.
    /// That is deliberate: a run that lost its diagnostic channel ends as a failure after the
    /// device is released, instead of carrying on with nobody hearing it.
    /// </remarks>
    void Say(NarratorLine line);

    /// <summary>Says one line unless saying it is what fails. Never throws.</summary>
    /// <remarks>
    /// For the paths where the channel itself may be the thing that broke: the application's
    /// output could not be relayed, or the run is leaving on an exception and releasing on the
    /// way out. An exception here would replace the report it was trying to make.
    /// </remarks>
    void TrySay(NarratorLine line);

    /// <summary>The words a line renders to, for a carrier that is not this narrator.</summary>
    /// <remarks>
    /// The last resort carries finished sentences across threads to whoever ends the process,
    /// so the release a use case registers there has to hand it words, not keys.
    /// </remarks>
    string Render(NarratorLine line);
}
