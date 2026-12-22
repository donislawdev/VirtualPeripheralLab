namespace Vpl.Core.Runs;

/// <summary>
/// A local, user owned description of how to start the application under test.
/// </summary>
/// <remarks>
/// 🔴 NEVER PART OF A SCENARIO, and that is the entire point of the type existing
/// separately. A scenario is portable and arrives from strangers. This is local and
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

    /// <summary>The empty folder the device is mounted in for this run, besides any drive letter - ADR-64.</summary>
    /// <remarks>
    /// 🔴 HERE AND NOT IN THE SCENARIO, decided by the owner 2026-11-30. The folder is a place on
    /// THIS machine, chosen for THIS application - where it saves, imports to or keeps its data -
    /// which is the same kind of fact as how to start it. In a scenario it would make the file
    /// useless on any other machine (D6) and let a downloaded file pick a place on somebody's disk
    /// (the D18 reasoning). The scenario field of the same name is refused with a sentence that
    /// sends the reader here.
    /// </remarks>
    public string? MountPath { get; init; }

    /// <summary>Whether the profile names a folder for the device at all. Blank counts as not named.</summary>
    public bool NamesAMountPath => !string.IsNullOrWhiteSpace(MountPath);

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

    /// <summary>Whether the profile names a working directory at all.</summary>
    /// <remarks>
    /// One answer for the launcher, the consent screen and the check below. Blank counts
    /// as not named, the way a blank executable counts as missing, and the screen has to
    /// say exactly what the launcher will do with it.
    /// </remarks>
    public bool NamesAWorkingDirectory => !string.IsNullOrWhiteSpace(WorkingDirectory);

    /// <summary>Whether any part shown before the question could rewrite what a screen shows.</summary>
    /// <remarks>
    /// One answer for the terminal and the window, so a profile one of them warns about is never one
    /// the other lets through. A folder counts only when it is named: a blank one made of tabs is not
    /// shown, and a warning about a value nobody can see would send the reader looking for it.
    /// </remarks>
    public bool LooksHostile =>
        VerbatimDisplay.LooksHostile(Executable)
        || Arguments.Any(VerbatimDisplay.LooksHostile)
        || (NamesAWorkingDirectory && VerbatimDisplay.LooksHostile(WorkingDirectory))
        || (NamesAMountPath && VerbatimDisplay.LooksHostile(MountPath));

    /// <summary>
    /// The fields Windows would interpret rather than use as written, in profile order.
    /// </summary>
    /// <remarks>
    /// 🔴 ADR-61. The consent screen shows what the profile says, and this list is every way
    /// the program that starts could still differ from that. Measured on .NET 10
    /// (tools/sondy/w17-zgoda): a bare name is looked up in this tool's own folder, the
    /// folder it was started from, the system folders and PATH, never in the working
    /// directory. A relative path and a relative working directory are both taken from the
    /// folder this tool was started from. A batch file is handed to cmd.exe, which reads the
    /// arguments by rules of its own, so one argument shown on the screen ran a second
    /// command. The tool runs elevated, so each of those is somebody else's program.
    ///
    /// The question is a closed one about what the value IS - a full path ending in .exe -
    /// rather than a list of extensions that are dangerous. A list loses to the first one
    /// nobody thought of, and the measured trap of an extension Windows adds on its own
    /// (C:\Tools\app runs C:\Tools\app.exe, whatever the documentation says) is closed by
    /// the same rule.
    ///
    /// ⚠️ WHAT IT DOES NOT ASK: whether the file is there, and whether the program named is
    /// itself an interpreter. A missing file is reported by the launcher, and cmd.exe named
    /// as the program is a choice the screen shows plainly.
    /// </remarks>
    public IReadOnlyList<string> NotWrittenInFull
    {
        get
        {
            var fields = new List<string>(2);

            if (!IsAFullPathToAProgram(Executable))
            {
                fields.Add(ProfileFields.Executable);
            }

            if (NamesAWorkingDirectory && !Path.IsPathFullyQualified(WorkingDirectory!))
            {
                fields.Add(ProfileFields.WorkingDirectory);
            }

            if (NamesAMountPath && !IsAFolderOnALocalDrive(MountPath!))
            {
                fields.Add(ProfileFields.MountPath);
            }

            return fields;
        }
    }

    /// <summary>Whether a mount folder is written as a full path to a folder below the root of a lettered drive.</summary>
    /// <remarks>
    /// 🔴 THE NETWORK IS REFUSED BY ITS SHAPE, BEFORE ANYTHING IS OPENED - threat model 5a. A path
    /// starting with two separators is a share (\\server\share) or a device path (\\?\, \\.\), and
    /// asking the system anything about it can already be a connection under the user's identity.
    /// A drive root is refused too: Windows mounts a volume in a folder, and C:\ is not one anybody
    /// can give away. Whether the drive is local, fixed and NTFS is asked by the adapter, which is
    /// the only place that can look at the machine.
    /// </remarks>
    public static bool IsAFolderOnALocalDrive(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        string trimmed = Path.TrimEndingDirectorySeparator(path);
        string? root = Path.GetPathRoot(path);

        return root is not null && !string.Equals(Path.TrimEndingDirectorySeparator(root), trimmed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The one extension this tool starts, compared without regard to case.</summary>
    public const string ProgramExtension = ".exe";

    private static bool IsAFullPathToAProgram(string? executable) =>
        executable is not null
        && Path.IsPathFullyQualified(executable)
        && executable.EndsWith(ProgramExtension, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>The folder the device is mounted in - ADR-64. Refused in a scenario's device section, read here.</summary>
    public const string MountPath = "mountPath";
}
