using Vpl.Core.Runs;

namespace Vpl.Application.Consent;

/// <summary>
/// The presentation of launch consent - the glossary's consentPrompt.
/// </summary>
/// <remarks>
/// 🔴 IT SHOWS AND ASKS, AND DECIDES NOTHING. The decision is LaunchConsent.For in the core,
/// and the order "show, settle, only then start" lives in the use case (ScenarioRun) - one copy
/// of the gate whatever the surface. A prompt that could decide would be a second gate, and a
/// second copy of that decision is exactly how a gate stops being one (architecture 4f, 1d).
/// </remarks>
public interface IConsentPrompt
{
    /// <summary>Whether there is a person here who could answer.</summary>
    /// <remarks>
    /// The surface knows: a terminal measures its channels, a window always has somebody in
    /// front of it. Never Environment.UserInteractive, which is true in a redirected pipeline.
    /// </remarks>
    bool CanAskAPerson { get; }

    /// <summary>Shows every part of the command on its own, in three forms, before anything runs.</summary>
    void ShowTheCommand(LaunchProfile profile);

    /// <summary>Puts the question and reports whether the answer was yes.</summary>
    /// <remarks>Asked only when the decision is to ask. Saying "declined" belongs to the use case.</remarks>
    bool Ask();
}
