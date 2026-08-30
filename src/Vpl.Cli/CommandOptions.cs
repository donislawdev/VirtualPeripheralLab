using Vpl.Core;

namespace Vpl.Cli;

/// <summary>
/// The options a command accepts after its words, separated from its arguments.
/// </summary>
/// <remarks>
/// 🔴 THE FIRST OPTIONS THIS TOOL HAS, and that is worth saying out loud because it
/// changes what the surface parity guard covers. That guard has an entry per FUNCTION
/// with a command side and a screen side, and no notion of an option at all - measured
/// 2026-08-30. So a flag added here widens the command past the screen and nothing
/// goes red. The gap is recorded as OBS-37 with a named trigger rather than left to be
/// rediscovered.
///
/// WHY OPTIONS AT ALL, given that. ADR-31: the path to a launch profile has to be
/// given by the user in the command. Every alternative - beside the scenario, in an
/// environment variable, in a fixed user directory - either lets a downloaded archive
/// carry a profile or hides which one a run used. An explicit flag is the only shape
/// with neither problem.
///
/// PARSED HERE RATHER THAN IN THE CORE. Command line syntax is interface, and the core
/// does not know the interface exists. What the core holds is the DECISION that follows
/// from these values - LaunchConsent - which is the half worth testing without a shell.
/// </remarks>
internal sealed record CommandOptions
{
    /// <summary>The flag that points at a local launch profile.</summary>
    public const string LaunchProfileFlag = "--launch-profile";

    /// <summary>The flag by which a person consents in advance to starting a program.</summary>
    /// <remarks>
    /// 🔴 SPELLED OUT RATHER THAN SHORTENED, and never given a single letter form. It
    /// is typed by somebody setting up a pipeline, once, and D19 point 4 requires the
    /// consent to be deliberate. A flag that is quick to type is a flag that ends up in
    /// a script by copying.
    /// </remarks>
    public const string AllowLaunchFlag = "--allow-launch";

    /// <summary>Arguments that were not options, in order.</summary>
    public required string[] Arguments { get; init; }

    /// <summary>Where the launch profile is, or null when none was named.</summary>
    public required string? LaunchProfilePath { get; init; }

    /// <summary>Whether consent to start a program was given in the command.</summary>
    public required bool LaunchAllowed { get; init; }

    /// <summary>Set when the options themselves were malformed.</summary>
    /// <remarks>
    /// A returned value rather than an exception, so the caller ends the run with a
    /// usage code and a sentence instead of a stack trace. An option given without the
    /// value it needs is the one case that matters here, and silently treating the next
    /// word as the value would be worse: a mistyped flag would then eat the scenario
    /// path and the run would report a missing file.
    /// </remarks>
    public string? MalformedOptionMessageKey { get; init; }

    /// <summary>Splits what follows a command into options and plain arguments.</summary>
    public static CommandOptions From(string[] remaining)
    {
        ArgumentNullException.ThrowIfNull(remaining);

        var arguments = new List<string>(remaining.Length);
        string? profilePath = null;
        bool allowed = false;
        string? malformed = null;

        for (int index = 0; index < remaining.Length; index++)
        {
            string word = remaining[index];

            if (string.Equals(word, AllowLaunchFlag, StringComparison.Ordinal))
            {
                allowed = true;
                continue;
            }

            if (string.Equals(word, LaunchProfileFlag, StringComparison.Ordinal))
            {
                if (index + 1 >= remaining.Length)
                {
                    // Named the flag and stopped. Reported rather than ignored: a run
                    // that quietly forgot the profile would print "nothing to launch"
                    // and look like a run nobody asked to launch anything.
                    malformed ??= Messages.LaunchProfilePathMissing;
                    break;
                }

                profilePath = remaining[++index];
                continue;
            }

            arguments.Add(word);
        }

        return new CommandOptions
        {
            Arguments = [.. arguments],
            LaunchProfilePath = profilePath,
            LaunchAllowed = allowed,
            MalformedOptionMessageKey = malformed,
        };
    }

    /// <summary>The exit code malformed options earn.</summary>
    public static ExitCode MalformedCode => ExitCode.Usage;
}
