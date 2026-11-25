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
/// Neither way decides whether the program may start. The run shows the command and asks first,
/// whichever way it was named.
/// </remarks>
public static class ApplicationChoice
{
    /// <summary>The launch the row asks for, or null when the row is empty.</summary>
    /// <remarks>Consent is never given in advance from a screen: the person sees the command and answers.</remarks>
    public static RequestedLaunch? LaunchFor(string? path) =>
        SourceFor(path) is { } source ? new RequestedLaunch(source, ConsentGivenInAdvance: false) : null;

    /// <summary>Where the profile comes from, or null when the row is empty.</summary>
    public static ILaunchProfileSource? SourceFor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        // Compared without regard to case, as LaunchProfile compares the extension it accepts,
        // so the two can never disagree about what counts as a program.
        return path.EndsWith(LaunchProfile.ProgramExtension, StringComparison.OrdinalIgnoreCase)
            ? new ProgramLaunchSource(path)
            : new LaunchProfileFileSource(path);
    }
}

/// <summary>A program named directly: started with no arguments, in the folder it lives in.</summary>
/// <remarks>
/// 🔴 THE PROFILE IS BUILT AS A DOCUMENT, NEVER AS YAML TEXT. Writing the path into a line of
/// YAML and reading it back would make the path's characters part of a syntax - a quote, a colon
/// or a newline in a folder name would change what was read. A document carries the path as one
/// value, and the run reads it through the same LaunchProfileReading every profile goes through,
/// so the checks that refuse a profile (ADR-60, ADR-61) refuse this one in the same words.
///
/// The working directory is named only when the path has a folder to give. A path typed without
/// one is not fully qualified, and ADR-61 refuses it with its own sentence before anything starts.
/// </remarks>
public sealed class ProgramLaunchSource(string path) : ILaunchProfileSource
{
    /// <inheritdoc/>
    public string Location { get; } = path;

    /// <inheritdoc/>
    public ScenarioLoadResult Load()
    {
        string? folder = Path.GetDirectoryName(Location);

        DocumentField[] fields = string.IsNullOrEmpty(folder)
            ? [DocumentField.Of(ProfileFields.Executable, Location)]
            : [DocumentField.Of(ProfileFields.Executable, Location), DocumentField.Of(ProfileFields.WorkingDirectory, folder)];

        return ScenarioLoadResult.Loaded(DocumentMap.Of(fields));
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
