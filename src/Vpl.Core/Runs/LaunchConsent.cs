namespace Vpl.Core.Runs;

/// <summary>
/// Whether this run is allowed to start the application under test.
/// </summary>
/// <remarks>
/// 🔴 A PURE DECISION IN THE CORE, and the reason is the one this project keeps
/// paying for: the interesting branch is the one nobody can reach by hand. A refusal
/// that only happens in a pipeline, where there is no terminal to answer a question,
/// is a refusal nothing would guard if it lived beside the command.
///
/// D19 point 4 is the rule this implements, and ADR-30 is what widened it from the
/// repro file to the local launch profile. Both say the same shape: consent is given
/// by a PERSON, never by a file, and where no person can be asked the answer is no.
///
/// ⚠️ IT DECIDES, IT DOES NOT ASK. Putting the question to somebody is the command
/// line's job, and it happens AFTER the command has been shown in three forms. This
/// type only says whether asking is possible and what happens when it is not.
/// </remarks>
public static class LaunchConsent
{
    /// <summary>What a run may do about starting the application.</summary>
    public enum Decision
    {
        /// <summary>Nothing to start. No profile was given, so no question arises.</summary>
        NothingToLaunch = 0,

        /// <summary>A person is there. Show the command and ask them.</summary>
        AskThePerson = 1,

        /// <summary>Consent was given in advance by a person configuring this run.</summary>
        AlreadyConsented = 2,

        /// <summary>
        /// Nobody can be asked and nobody consented in advance, so the answer is no.
        /// </summary>
        Refused = 3,
    }

    /// <summary>Works out what this run may do, given what it was told.</summary>
    /// <param name="profileGiven">Whether the user pointed at a launch profile.</param>
    /// <param name="canAskAPerson">
    /// Whether there is somebody at a terminal to answer. Measured by the caller from
    /// the environment rather than assumed - a redirected pipeline looks like a person
    /// to anything that only checks whether a console exists.
    /// </param>
    /// <param name="consentGivenInAdvance">
    /// Whether an explicit flag was passed by whoever set this run up. 🔴 Never read
    /// from a file: a value that a downloaded artifact could carry would let the
    /// artifact consent on the user's behalf, which is the whole failure D18 exists to
    /// prevent.
    /// </param>
    public static Decision For(bool profileGiven, bool canAskAPerson, bool consentGivenInAdvance)
    {
        if (!profileGiven)
        {
            // Asked for nothing, so there is nothing to refuse. Reported as its own
            // state rather than folded into Refused, because "you may not" and "you
            // did not ask" send the reader somewhere completely different.
            return Decision.NothingToLaunch;
        }

        if (consentGivenInAdvance)
        {
            // The flag wins over the prompt on purpose. Somebody who already said yes
            // in the command should not be asked again, and a pipeline that passes it
            // must not hang waiting for an answer nobody will type.
            return Decision.AlreadyConsented;
        }

        return canAskAPerson ? Decision.AskThePerson : Decision.Refused;
    }

    /// <summary>The exit code a decision earns when the run stops there.</summary>
    /// <remarks>
    /// Only a refusal ends the run by itself. The other three carry on, and giving them
    /// a code here would invite a caller to end a healthy run on a value that only
    /// means "carry on".
    /// </remarks>
    public static ExitCode? StoppingCode(Decision decision) =>
        decision == Decision.Refused ? ExitCode.LaunchRefused : null;
}
