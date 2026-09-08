using Vpl.Adapters.Storage;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// The one difference between reading a scenario and reading a launch profile.
/// </summary>
/// <remarks>
/// 🔴 THE ASYMMETRY IS THE POINT, AND IT IS LOAD BEARING IN BOTH DIRECTIONS. The two
/// loaders share every protection that is about the FILE and differ by exactly one
/// step: a scenario is refused for carrying execution fields, a profile is made of
/// them. Applying the guard to a profile makes profiles impossible; skipping it for a
/// scenario opens the hole the guard exists to close.
///
/// ⚠️ THE FIRST DIRECTION WAS FOUND BY RUNNING IT, NOT BY READING IT. The first version
/// of this slice sent profiles through the scenario loader and every profile came back
/// refused, reported as "the profile could not be read" - which sends somebody to look
/// at their own file rather than at the loader. Both directions have a test now so that
/// neither can be tidied into the other.
/// </remarks>
public sealed class LaunchProfileFileTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-profile-" + Guid.NewGuid().ToString("N"));

    public LaunchProfileFileTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    private string Write(string content)
    {
        string path = Path.Combine(this.directory, Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void AProfileCarryingExecutionFieldsIsAccepted()
    {
        string path = this.Write("executable: app.exe\narguments:\n  - --go\n");

        ScenarioLoadResult result = LaunchProfileFile.Load(path);

        Assert.NotNull(result.Document);
    }

    /// <summary>
    /// 🔴 The same file, refused as a scenario. One document, two opposite answers.
    /// </summary>
    [Fact]
    public void TheSameFileIsRefusedWhenItIsReadAsAScenario()
    {
        string path = this.Write("executable: app.exe\narguments:\n  - --go\n");

        ScenarioLoadResult asScenario = ScenarioFile.Load(path);

        Assert.Null(asScenario.Document);
        Assert.Equal(ScenarioLoadFailure.ForbiddenField, asScenario.Failure);
    }

    /// <summary>
    /// The protections that are about the FILE still apply to a profile.
    /// </summary>
    /// <remarks>
    /// ADR-30: local is not trusted. This tool runs elevated and any unprivileged
    /// process on the machine can write a file, so the intake that exists to stop a
    /// document attacking its reader is not something a profile gets to skip.
    /// </remarks>
    [Fact]
    public void AProfileIsStillSubjectToTheIntakeThatProtectsTheReader()
    {
        string path = this.Write("executable: &a app.exe\narguments:\n  - *a\n");

        ScenarioLoadResult result = LaunchProfileFile.Load(path);

        Assert.Null(result.Document);
        Assert.Equal(ScenarioLoadFailure.Refused, result.Failure);
    }

    [Fact]
    public void AProfileTooLargeToReadIsRefusedLikeAnyOtherDocument()
    {
        string path = this.Write(
            "executable: app.exe\n# " + new string('x', (int)ScenarioIntake.MaxSizeBytes));

        ScenarioLoadResult result = LaunchProfileFile.Load(path);

        Assert.Null(result.Document);
        Assert.Equal(IntakeVerdict.TooLarge, result.Intake);
    }

    [Fact]
    public void AProfileThatIsNotThereSaysSoRatherThanThrowing()
    {
        ScenarioLoadResult result =
            LaunchProfileFile.Load(Path.Combine(this.directory, "absent.yaml"));

        Assert.Equal(ScenarioLoadFailure.NotFound, result.Failure);
    }

    /// <summary>
    /// The floor. Both loaders have to be reading something real for the pair above
    /// to mean anything.
    /// </summary>
    [Fact]
    public void BothLoadersAcceptAnOrdinaryDocumentSoTheDifferenceIsNotAnAccident()
    {
        string path = this.Write(
            "scenarioSchema: 1\nmeta:\n  name: fixture\n"
            + "  description: written for this test\n  seed: 1\n"
            + "device:\n  sizeBytes: 1024\n");

        Assert.NotNull(LaunchProfileFile.Load(path).Document);
        Assert.NotNull(ScenarioFile.Load(path).Document);
    }
}
