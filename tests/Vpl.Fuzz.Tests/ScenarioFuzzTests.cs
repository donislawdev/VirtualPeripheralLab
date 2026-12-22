using System.Text;
using CsCheck;
using Vpl.Adapters.Storage;
using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;
using Vpl.Gui;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>A scenario or a launch profile somebody else wrote, in any state.</summary>
/// <remarks>
/// The promise is the one a user meets: whatever is in the file, the program either reads it or
/// refuses it with a documented exit code and something to say about where. An exception out of
/// here would reach that user as "unexpected error", with no line to go and fix.
/// </remarks>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class ScenarioFuzzTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("vpl-fuzz-");

    private readonly ThreadLocal<string> file;

    public ScenarioFuzzTests()
    {
        this.file = new(() => Path.Combine(this.folder.FullName, $"{Environment.CurrentManagedThreadId}.yaml"));
    }

    public void Dispose()
    {
        this.file.Dispose();
        this.folder.Delete(recursive: true);
    }

    [Fact]
    public void ADamagedScenarioIsReadOrRefusedWithAReason() =>
        Inputs.DamagedScenario().Holds(
            2_000,
            text => ReadOrRefused(ScenarioFile.AsScenario(ScenarioFile.DocumentIn(text, text.Length))),
            Inputs.Show);

    /// <summary>
    /// The same through a file and the window's own reading of it. Few, because an antivirus scans
    /// every file written, and that takes longer than reading it a thousand times.
    /// </summary>
    [Fact]
    public void AFileOfAnyBytesIsReadOrRefusedWithAReason() =>
        Gen.OneOf(Gen.Byte.Array[0, 200], Inputs.DamagedScenario().Select(Encoding.UTF8.GetBytes), Inputs.DamagedScenario().Select(Encoding.Unicode.GetBytes))
            .Holds(
                40,
                contents =>
                {
                    File.WriteAllBytes(this.file.Value!, contents);
                    ScenarioLoadResult loaded = ScenarioFile.Load(this.file.Value!);
                    DeviceScreenOutcome shown = DeviceScreenModel.Read(this.file.Value!);

                    ReadOrRefused(loaded);
                    Assert.NotEmpty(shown.StatusKey);
                    Assert.True(loaded.IsLoaded || !shown.HasPlan, "the window plans a device from a file that was refused");
                    Assert.True(shown.Properties is not { } plan || DeviceScreenModel.PlanRows(plan).Count > 0);
                },
                Inputs.Show);

    [Fact]
    public void ALaunchProfileIsReadOrRefusedAndNeverHalfUnderstood() =>
        Inputs.Damaged(["executable: 'C:\\tools\\app.exe'\narguments:\n  - --out\n  - 'E:\\file.bin'\nworkingDirectory: 'C:\\tools'\nmountPath: 'C:\\mount'\n"])
            .Holds(2_000, profile => ProfileIsWhole(profile), Inputs.Show);

    [Fact]
    public void AFieldThatNamesAProgramIsRefusedWhereverItStands() =>
        TreesWithAForbiddenField.Holds(
            2_000,
            tree => Assert.False(ScenarioShapeGuard.Inspect(tree).IsAccepted),
            tree => $"{tree}");

    /// <summary>What every command and the window ask of a scenario file, in the order they ask it.</summary>
    private static void ReadOrRefused(ScenarioLoadResult loaded)
    {
        if (loaded.Document is not { } document)
        {
            Assert.NotNull(loaded.Failure);
            Assert.Contains(loaded.ExitCode, (ExitCode[])[ExitCode.Config, ExitCode.InputRefused, ExitCode.SchemaTooNew]);
            Assert.True(SaysWhere(loaded), $"{loaded.Failure} says nothing about what is wrong");
            return;
        }

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);
        _ = RequestedFaults.Count(document, steps);
        _ = RequestedAssertions.Read(document);
        _ = Timeline.AsksForAWriteBackCache(steps);

        if (steps.All(step => step.IsCarriable))
        {
            Assert.Equal(steps.Count(step => step.Trigger is not null), Timeline.ScheduleFor(steps, seed: 1).Entries.Count);
        }

        DeviceReadResult device = DeviceSection.Read(document);
        Assert.True(device.IsAccepted || device.IsMissing || device.OffendingField is { Length: > 0 }, "a refused device names no field");
    }

    private static bool SaysWhere(ScenarioLoadResult refused) => refused.Failure switch
    {
        ScenarioLoadFailure.NotParseable => refused.Problem is { Line: > 0 },
        ScenarioLoadFailure.ForbiddenField => refused.OffendingField is { Length: > 0 },
        ScenarioLoadFailure.SchemaRefused => refused.Schema is not null,
        ScenarioLoadFailure.MetaRefused => refused.MetaRefusals.Count > 0,
        ScenarioLoadFailure.SectionsRefused => refused.SectionRefusals.Count > 0,
        ScenarioLoadFailure.Refused => refused.Intake != IntakeVerdict.Accepted,
        _ => false,
    };

    /// <summary>A profile that can start something names one program and holds every argument the file does.</summary>
    private static void ProfileIsWhole(string text)
    {
        ScenarioLoadResult read = ScenarioFile.DocumentIn(text, text.Length);

        if (read.Document is not { } document)
        {
            Assert.True(SaysWhere(read), $"{read.Failure} says nothing about what is wrong");
            return;
        }

        LaunchProfile profile = LaunchProfileReading.From(document);
        _ = profile.NotWrittenInFull;
        _ = profile.LooksHostile;

        if (LaunchProfileReading.FieldOfTheWrongNodeKind(document) is null
            && document is DocumentMap map
            && map.Find(ProfileFields.Arguments) is DocumentSequence written)
        {
            Assert.Equal(written.Items.Cast<DocumentScalar>().Select(item => item.Value), profile.Arguments);
        }
    }

    private static readonly Gen<string> FieldName = Gen.OneOf(Gen.OneOf("device", "steps", "apply", "", " ", "note"), Inputs.Text(6));

    private static readonly Gen<string> ForbiddenName =
        Gen.Select(Gen.OneOf([.. ForbiddenFields.KnownNames]), Gen.Bool, Gen.OneOf("", " ", "\t"))
            .Select(drawn => (drawn.Item2 ? drawn.Item1.ToUpperInvariant() : drawn.Item1) + drawn.Item3);

    /// <summary>A forbidden field under up to eight levels of maps and lists, with ordinary fields around it.</summary>
    private static readonly Gen<DocumentNode> TreesWithAForbiddenField =
        Gen.Select(ForbiddenName, Gen.Select(Gen.Bool, FieldName, FieldName).Array[0, 8], (forbidden, levels) =>
            levels.Aggregate<(bool InAList, string Name, string Beside), DocumentNode>(
                DocumentMap.Of(DocumentField.Of(forbidden, "x")),
                (inner, level) => level.InAList
                    ? DocumentSequence.Of(new DocumentScalar(level.Beside), inner)
                    : DocumentMap.Of(DocumentField.Of(level.Beside, "1"), new DocumentField(level.Name, inner))));
}
