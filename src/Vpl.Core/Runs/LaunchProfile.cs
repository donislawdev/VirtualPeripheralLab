namespace Vpl.Core.Runs;

/// <summary>
/// A local, user owned description of how to start the application under test.
/// </summary>
/// <remarks>
/// 🔴 NEVER PART OF A SCENARIO, and that is the entire point of the type existing
/// separately. A scenario is portable and arrives from strangers; this is local and
/// never travels (D18). A scenario downloaded from the internet cannot start anything
/// because there is nowhere in it to put this.
///
/// 🔴 THE FORBIDDEN LIST, INVERTED. ForbiddenFields refuses executable, arguments and
/// workingDirectory in a scenario. Here they are the whole content. Same names, two
/// opposite signs, and holding both in one head is easier than it sounds: the question
/// is never "is this name dangerous" but "which artifact is it in".
///
/// ⚠️ THE TOOL NEVER FINDS THIS FILE BY ITSELF (ADR-31). The path is given by the user
/// on the command line. Searching next to the scenario would have meant an archive
/// could carry a profile alongside, and then unpacking somebody else's download would
/// be enough to hand them execution - no bug required.
///
/// WHAT IT IS NOT: not a scenario, not a preset, not configuration in general. The
/// glossary entry for launchProfile carries the full set of neighbours.
/// </remarks>
public sealed record LaunchProfile
{
    /// <summary>The program to start. Nothing is inferred when it is absent.</summary>
    public string? Executable { get; init; }

    /// <summary>Arguments as written, in order. Absent means none.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Where to start it. Absent means the tool does not choose one.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// What is missing before this profile could start anything.
    /// </summary>
    /// <remarks>
    /// The same shape as the device model's list of missing properties, and for the
    /// same reason: a person fixing one blocker per run learns the next one only after
    /// rerunning. Naming every gap at once costs nothing here and saves a round trip.
    ///
    /// ⚠️ Only the executable is required. Arguments and a working directory are
    /// genuinely optional - a program with neither is an ordinary case, not an
    /// incomplete profile, and demanding them would be inventing a requirement the
    /// format does not have.
    /// </remarks>
    public IReadOnlyList<string> MissingForLaunch =>
        string.IsNullOrWhiteSpace(Executable) ? [ProfileFields.Executable] : [];

    /// <summary>Whether this profile carries enough to start anything at all.</summary>
    public bool CanStartAnything => MissingForLaunch.Count == 0;

    /// <summary>
    /// The command as one line, for showing to a person before anything happens.
    /// </summary>
    /// <remarks>
    /// 🔴 FOR DISPLAY, NEVER FOR EXECUTION. Joining a program and its arguments into
    /// one string is exactly how quoting bugs turn into command injection, so nothing
    /// may ever hand this back to a shell. The launcher takes the executable and the
    /// argument list separately, and this exists so that VerbatimDisplay has one value
    /// to render in its three forms.
    ///
    /// No quoting is added, deliberately. A value with a space in it looks wrong here,
    /// and looking wrong is the correct outcome - the person is being asked to check
    /// what is about to run, so the raw pieces serve them better than a tidied line
    /// that hides where one argument ends.
    /// </remarks>
    public string CommandForDisplay =>
        string.Join(' ', new[] { Executable ?? string.Empty }.Concat(Arguments)).Trim();
}

/// <summary>The field names a launch profile is read from.</summary>
/// <remarks>
/// Named here rather than spelled at each use, because these are the same strings
/// ForbiddenFields refuses inside a scenario. One list of names, read by two things
/// that want opposite answers - and a typo in either place would quietly break the
/// symmetry rather than fail loudly.
/// </remarks>
public static class ProfileFields
{
    public const string Executable = "executable";
    public const string Arguments = "arguments";
    public const string WorkingDirectory = "workingDirectory";
}
