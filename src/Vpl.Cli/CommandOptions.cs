using System.Globalization;
using Vpl.Core;
using Vpl.Core.Runs;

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

    /// <summary>The flag that asks for the run as a JUnit XML test report - ADR-63.</summary>
    /// <remarks>
    /// Followed by a path, or by a single dash for the data channel, where the JUnit document then
    /// takes the JSON report's place (rule 09 section 3, point 5: a dash means standard output).
    /// </remarks>
    public const string JUnitFlag = "--junit";

    /// <summary>The value of <see cref="JUnitFlag"/> that means the data channel rather than a file.</summary>
    public const string DataChannel = "-";

    /// <summary>Arguments that were not options, in order.</summary>
    public required string[] Arguments { get; init; }

    /// <summary>Where the launch profile is, or null when none was named.</summary>
    public required string? LaunchProfilePath { get; init; }

    /// <summary>Where the JUnit report goes, <see cref="DataChannel"/> for standard output, or null when none was asked for.</summary>
    public string? JUnitPath { get; init; }

    /// <summary>Whether consent to start a program was given in the command.</summary>
    public required bool LaunchAllowed { get; init; }

    /// <summary>Set when the options themselves were malformed.</summary>
    /// <remarks>
    /// A returned value rather than an exception, so the caller ends the run with a
    /// usage code and a sentence instead of a stack trace.
    /// </remarks>
    public string? MalformedOptionMessageKey { get; init; }

    /// <summary>What the malformed message needs filling in, already safe to print.</summary>
    /// <remarks>
    /// Null when the message needs nothing. The value is passed through VerbatimDisplay
    /// before it gets here, because the word being complained about came off somebody's
    /// command line and a diagnostic channel is a terminal.
    /// </remarks>
    public string? MalformedOptionArgument { get; init; }

    /// <summary>Splits what follows a command into options and plain arguments.</summary>
    /// <remarks>
    /// 🔴 THE ACCEPTED LIST COMES FROM THE COMMAND, not from this type, and that is what
    /// makes an option belonging to another command an error here. Until 2026-09-03 the
    /// two device commands did not parse options at all - they read their argument out of
    /// position zero - so anything else on the line was accepted and silently dropped.
    ///
    /// 🔴 A VALUE THAT LOOKS LIKE AN OPTION IS NOT A VALUE. Measured: writing
    /// "--launch-profile --allow-launch" took the second flag as the profile path and
    /// ended with "the launch profile at --allow-launch could not be read", naming a file
    /// the person never mentioned - and, worse, consent was never given while the line
    /// plainly asked for it. The old comment here named this exact risk for the scenario
    /// path and then guarded only the end of the array.
    /// </remarks>
    public static CommandOptions From(string[] remaining, string[] acceptedOptions, int maximumArguments)
    {
        ArgumentNullException.ThrowIfNull(remaining);
        ArgumentNullException.ThrowIfNull(acceptedOptions);

        var arguments = new List<string>(remaining.Length);
        string? profilePath = null;
        string? junitPath = null;
        bool allowed = false;
        string? malformed = null;
        string? malformedArgument = null;

        for (int index = 0; index < remaining.Length; index++)
        {
            string word = remaining[index];

            if (!LooksLikeAnOption(word))
            {
                arguments.Add(word);
                continue;
            }

            if (!acceptedOptions.Contains(word, StringComparer.Ordinal))
            {
                malformed = Messages.UsageUnknownOption;
                malformedArgument = VerbatimDisplay.Of(word).Source;
                break;
            }

            if (string.Equals(word, AllowLaunchFlag, StringComparison.Ordinal))
            {
                allowed = true;
                continue;
            }

            bool forJUnit = string.Equals(word, JUnitFlag, StringComparison.Ordinal);

            if (index + 1 >= remaining.Length || LooksLikeAnOption(remaining[index + 1]))
            {
                // Named the flag and then named no path, either by stopping or by writing
                // another option. Reported rather than ignored: a run that quietly forgot
                // the profile would print "nothing to launch" and look like a run nobody
                // asked to launch anything, and one that forgot the JUnit path would leave a
                // pipeline publishing whatever file an earlier build left there.
                malformed = forJUnit ? Messages.JUnitPathMissing : Messages.LaunchProfilePathMissing;
                break;
            }

            // 🔴 A VALUE GIVEN TWICE IS REFUSED, NOT RESOLVED BY POSITION. Until 2026-11-30 the
            // second profile path quietly replaced the first, so a line naming two profiles ran
            // with one of them and said nothing about the other. Which one a person meant is not
            // something this parser can know.
            if ((forJUnit ? junitPath : profilePath) is not null)
            {
                malformed = Messages.UsageRepeatedOption;
                malformedArgument = word;
                break;
            }

            if (forJUnit)
            {
                junitPath = remaining[++index];
            }
            else
            {
                profilePath = remaining[++index];
            }
        }

        if (malformed is null && arguments.Count > maximumArguments)
        {
            // Extra words that are not options are not silently dropped either. Picking
            // the first and ignoring the rest is how a line that says one thing gets a run
            // that does another.
            malformed = Messages.UsageTooManyArguments;
            malformedArgument = maximumArguments.ToString(CultureInfo.InvariantCulture);
        }

        return new CommandOptions
        {
            Arguments = [.. arguments],
            LaunchProfilePath = profilePath,
            JUnitPath = junitPath,
            LaunchAllowed = allowed,
            MalformedOptionMessageKey = malformed,
            MalformedOptionArgument = malformedArgument,
        };
    }

    /// <summary>Whether a word is meant as an option rather than as a value.</summary>
    /// <remarks>
    /// Two dashes, and nothing cleverer. A single dash is not used by this tool, and a
    /// rule based on a list of known flags would still let a MISTYPED flag be swallowed
    /// as a path, which is the half of the defect that hurts.
    /// </remarks>
    private static bool LooksLikeAnOption(string word) =>
        word.StartsWith("--", StringComparison.Ordinal);

    /// <summary>The exit code malformed options earn.</summary>
    public static ExitCode MalformedCode => ExitCode.Usage;
}
