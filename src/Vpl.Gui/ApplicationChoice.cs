using System.Diagnostics.CodeAnalysis;
using System.IO;
using Vpl.Adapters.Storage;
using Vpl.Application.Runs;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Gui;

/// <summary>
/// What the application row on the run screen names: a program, a launch profile, or nothing.
/// </summary>
/// <remarks>
/// 🔴 ONLY BECAUSE THE PERSON NAMED IT (ADR-31). Nothing here looks beside the scenario, and an
/// empty row means a run that creates nothing - the reading the run has always been without an
/// application (ADR-33).
///
/// TWO WAYS TO NAME AN APPLICATION, decided by the file and nothing else. A path ending in .exe
/// is a program to start with no arguments, in its own folder - what a person picking a program
/// in a file dialog expects, and what starting it from the file manager does. Anything else is a
/// launch profile, the file the command line takes after --launch-profile, for a program that
/// needs arguments or another working directory.
///
/// THE FOLDER FOR THE DEVICE (ADR-64) goes with a program named directly, as the mountPath field
/// of the profile built for it. A launch profile file names its own folder, so the row is not
/// read then - one source per run, never two that could disagree.
///
/// Neither way decides whether the program may start. The run shows the command and asks first,
/// whichever way it was named.
/// </remarks>
public static class ApplicationChoice
{
    /// <summary>The launch the row asks for, or null when the row is empty.</summary>
    /// <remarks>Consent is never given in advance from a screen: the person sees the command and answers.</remarks>
    public static RequestedLaunch? LaunchFor(string? path, string? mountFolder = null) =>
        SourceFor(path, mountFolder) is { } source ? new RequestedLaunch(source, ConsentGivenInAdvance: false) : null;

    /// <summary>Whether the row names an application at all - a program or a launch profile.</summary>
    /// <remarks>The one test of "a run with an application", so the screen and the launch can never disagree about it.</remarks>
    public static bool NamesAnApplication([NotNullWhen(true)] string? path) => !string.IsNullOrWhiteSpace(path);

    /// <summary>Whether the row names a program directly, the one case the folder row applies to.</summary>
    public static bool NamesAProgram(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && path.EndsWith(LaunchProfile.ProgramExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Where the profile comes from, or null when the row is empty.</summary>
    public static ILaunchProfileSource? SourceFor(string? path, string? mountFolder = null)
    {
        if (!NamesAnApplication(path))
        {
            return null;
        }

        // Compared without regard to case, as LaunchProfile compares the extension it accepts,
        // so the two can never disagree about what counts as a program.
        return NamesAProgram(path)
            ? new ProgramLaunchSource(path, mountFolder)
            : new LaunchProfileFileSource(path);
    }
}

/// <summary>A program named directly: started with no arguments, in the folder it lives in.</summary>
/// <remarks>
/// 🔴 THE PROFILE IS BUILT AS A DOCUMENT, NEVER AS YAML TEXT. Writing the path into a line of
/// YAML and reading it back would make the path's characters part of a syntax - a quote, a colon
/// or a newline in a folder name would change what was read. A document carries the path as one
/// value, and the run reads it through the same LaunchProfileReading every profile goes through,
/// so the checks that refuse a profile (ADR-60, ADR-61, ADR-64) refuse this one in the same words.
///
/// The working directory is named only when the path has a folder to give. A path typed without
/// one is not fully qualified, and ADR-61 refuses it with its own sentence before anything starts.
/// The folder for the device is named only when the row holds one.
/// </remarks>
public sealed class ProgramLaunchSource(string path, string? mountFolder = null) : ILaunchProfileSource
{
    /// <inheritdoc/>
    public string Location { get; } = path;

    /// <inheritdoc/>
    public ScenarioLoadResult Load()
    {
        string? folder = Path.GetDirectoryName(Location);

        var fields = new List<DocumentField> { DocumentField.Of(ProfileFields.Executable, Location) };

        if (!string.IsNullOrEmpty(folder))
        {
            fields.Add(DocumentField.Of(ProfileFields.WorkingDirectory, folder));
        }

        if (!string.IsNullOrWhiteSpace(mountFolder))
        {
            fields.Add(DocumentField.Of(ProfileFields.MountPath, mountFolder));
        }

        return ScenarioLoadResult.Loaded(DocumentMap.Of([.. fields]));
    }
}

/// <summary>A launch profile file the person named, read through the same intake as a scenario (ADR-30).</summary>
public sealed class LaunchProfileFileSource(string path) : ILaunchProfileSource
{
    /// <inheritdoc/>
    public string Location { get; } = path;

    /// <inheritdoc/>
    public ScenarioLoadResult Load() => LaunchProfileFile.Load(Location);
}
