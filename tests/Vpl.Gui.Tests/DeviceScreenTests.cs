using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Vpl.Core.Devices;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// The path from a typed in file name to a device plan, as both device screens take it.
/// </summary>
/// <remarks>
/// These run without a desktop because DeviceScreenModel touches no WPF type. That is
/// the reason the reading logic was pulled out of the windows rather than left in code
/// behind: a window needs a single threaded apartment and a message pump, and anything
/// that needs those stops being tested.
/// </remarks>
public sealed class DeviceScreenTests
{
    private static string LibraryScenario =>
        Path.Combine(ViewScan.RepositoryRoot(), "scenarios", "dying-pendrive.yaml");

    [Fact]
    public void AnEmptyPathIsNotReportedAsAFailure()
    {
        DeviceScreenOutcome outcome = DeviceScreenModel.Read("   ");

        // Somebody who has not typed anything yet has not done anything wrong. Reporting
        // this as a refusal would teach them the tool is broken.
        Assert.Equal(UiStrings.NothingLoadedYet, outcome.StatusKey);
        Assert.False(outcome.HasPlan);
    }

    [Fact]
    public void AMissingFileIsNamedAsMissingRatherThanAsSomethingElse()
    {
        string absent = Path.Combine(Path.GetTempPath(), "vpl-no-such-scenario-40e1f.yaml");

        DeviceScreenOutcome outcome = DeviceScreenModel.Read(absent);

        Assert.Equal(UiStrings.ScenarioNotFound, outcome.StatusKey);
        Assert.False(outcome.HasPlan);
    }

    [Fact]
    public void TheLibraryScenarioProducesAPlanAndSaysCreationIsReady()
    {
        // 🔴 THIS TEST SAID "BLOCKED" UNTIL 2026-09-07, AND IT WAS ASSERTING A DEFECT.
        // The shipped preset stated no sectorSize, so it could not create a device at
        // all - measured on the machine, where `vpl run --launch-profile` ended with
        // exit 4 and built nothing. The screen was reporting that faithfully and this
        // test was holding it in place, defect and all, with the word in its own name.
        //
        // ⚠️ THE FIXTURE WAS THE MISTAKE, NOT THE ASSERTION. A test needing "a scenario
        // that leaves something unsaid" borrowed a shipped file that happened to have a
        // hole, which put a countdown on itself: the day the library was completed, the
        // test either reddened or, worse, argued against completing it. The blocked path
        // is now held by the test below, on a scenario this suite writes itself.
        DeviceScreenOutcome outcome = DeviceScreenModel.Read(LibraryScenario);

        Assert.True(outcome.HasPlan, $"The library scenario did not produce a plan: {outcome.StatusKey}");
        Assert.Equal(UiStrings.CreateReady, outcome.StatusKey);
        Assert.Empty(outcome.Properties!.MissingForCreation);
    }

    [Fact]
    public void AScenarioLeavingAPropertyUnsaidSaysCreationIsBlockedAndNamesIt()
    {
        // The other half of the pair above, and the reason both exist: a screen that
        // always said "ready" would pass that one, and a screen that always said
        // "blocked" would pass this one. Neither passes both.
        string path = WriteScenarioWithoutSectorSize("vpl-gui-unsaid-sector.yaml");
        try
        {
            DeviceScreenOutcome outcome = DeviceScreenModel.Read(path);

            Assert.True(outcome.HasPlan, $"The scenario did not produce a plan: {outcome.StatusKey}");
            Assert.Equal(UiStrings.CreateBlocked, outcome.StatusKey);
            Assert.Contains("sectorSize", outcome.Properties!.MissingForCreation);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 🔴 ADR-60 on this surface: a section of the wrong node kind is refused here too.
    /// </summary>
    /// <remarks>
    /// The refusal lives in the loader every surface shares, and this is the test that it
    /// reaches the window rather than only the command line. Until 2026-11-02 a device
    /// written as a list read as no device section, and a timeline written as a block read
    /// as no timeline, with the screen saying "ready".
    /// </remarks>
    [Fact]
    public void ASectionOfTheWrongNodeKindIsRefusedWithItsOwnSentence()
    {
        string path = Path.Combine(Path.GetTempPath(), "vpl-gui-wrong-kind-" + System.Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(
            path,
            "scenarioSchema: 1\nmeta:\n  name: fixture\n  description: written for this test\n  seed: 1\n"
            + "device:\n  sizeBytes: 16777216\n  sectorSize: 512\n  removable: true\ntimeline: {}\n");
        try
        {
            DeviceScreenOutcome outcome = DeviceScreenModel.Read(path);

            Assert.Equal(UiStrings.ScenarioSectionWrongNodeKind, outcome.StatusKey);
            Assert.False(outcome.HasPlan);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 🔴 The screen shows the core's device plan, every field and in its order.
    /// </summary>
    /// <remarks>
    /// Held against DevicePlan.Of rather than against a list of its own, and that is the
    /// repair. Until 2026-10-15 this test was called ThePlanNamesEveryFieldTheCommandPrints
    /// and compared the screen with a third hand written copy - and both lacked driveLetter
    /// while the command printed it, so the test promised parity it never measured. OBS-69.
    /// The names, the order and the values themselves are pinned in DevicePlanTests, where
    /// the list is written out once.
    /// </remarks>
    [Fact]
    public void ThePlanShowsEveryFieldOfTheDevicePlanInItsOrder()
    {
        DeviceScreenOutcome outcome = DeviceScreenModel.Read(LibraryScenario);
        DeviceProperties device = outcome.Properties!;

        string[] planned = [.. DevicePlan.Of(device).Select(field => field.Name)];
        string[] shown = [.. DeviceScreenModel.PlanRows(device).Select(row => row.Field)];

        Assert.Equal(planned, shown);

        // The floor, and it names the field this test exists because of. Two empty lists
        // are equal, so equality alone would pass a plan that lost every field at once.
        Assert.Contains("driveLetter", shown);
    }

    [Fact]
    public void EveryValueOnTheScreenIsThePlansValueWithAbsenceWrittenOut()
    {
        // The library scenario leaves the drive letter and the volume label unsaid, so this
        // compares stated values and absent ones in one pass.
        DeviceScreenOutcome outcome = DeviceScreenModel.Read(LibraryScenario);
        DeviceProperties device = outcome.Properties!;

        string[] planned = [.. DevicePlan.Of(device).Select(field => field.Value ?? DeviceScreenModel.Absent)];
        string[] shown = [.. DeviceScreenModel.PlanRows(device).Select(row => row.Value)];

        Assert.Equal(planned, shown);
        Assert.Contains(DeviceScreenModel.Absent, shown);
    }

    [Fact]
    public void AnUnstatedPropertyIsShownAsAbsentRatherThanAsBlankOrAGuess()
    {
        // Written here rather than borrowed from the library, because the library is
        // meant to state everything and did not only by accident - see the pair above.
        string path = WriteScenarioWithoutSectorSize("vpl-gui-absent-sector.yaml");
        try
        {
            DeviceScreenOutcome outcome = DeviceScreenModel.Read(path);
            IReadOnlyList<DevicePlanRow> rows = DeviceScreenModel.PlanRows(outcome.Properties!);

            DevicePlanRow sector = rows.Single(row => row.Field == "sectorSize");

            // A blank cell reads as a value of nothing. The preview's job is to show what
            // the scenario SAYS, and this one says nothing about sector size - ADR-16.
            Assert.Equal(DeviceScreenModel.Absent, sector.Value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A scenario that previews cleanly and cannot be created.</summary>
    private static string WriteScenarioWithoutSectorSize(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), name);
        File.WriteAllLines(
            path,
            [
                "scenarioSchema: 1",
                "meta:",
                "  name: fixture",
                "  description: written for this test and for nothing else",
                "  seed: 1",
                "device:", "  sizeBytes: 67108864", "  fileSystem: exFAT", "  removable: true"]);
        return path;
    }

    /// <summary>
    /// Every key the interface names has a sentence behind it, in every language.
    /// </summary>
    /// <remarks>
    /// The parity check next door compares the two language tables against EACH OTHER,
    /// so a key missing from both passes it. This compares them against the keys the
    /// code actually asks for, which is the case that reaches the screen: Render falls
    /// back to printing the key in brackets, so the fault is visible but only to
    /// somebody who happens to open that screen in that state.
    ///
    /// WHAT THIS DOES NOT COVER, said rather than left to be discovered: the executor's
    /// own keys. AdapterMessageKeys is declared in Vpl.Adapters.Iscsi, so it is not among
    /// the constants this test reflects over.
    ///
    /// ✅ THAT GAP IS COVERED SINCE 2026-09-05, by AdapterMessageTests, which reads those
    /// keys from the adapter's source. This paragraph used to end by predicting that a
    /// twelfth key would reach the screen bracketed with nothing reddening. It was right:
    /// by the time anything watched, the executor declared 25 keys and TEN had no sentence
    /// in either language.
    ///
    /// ⚠️ It also said this suite "does not reference" the adapter, and that was too
    /// strong. Vpl.Gui references it and project references are transitive, so naming the
    /// type here compiles - measured 2026-09-05 by building it. What holds is narrower:
    /// the suite does not DECLARE that reference, which is what the matrix judges.
    /// </remarks>
    [Fact]
    public void EveryKeyTheInterfaceNamesHasASentenceInEveryLanguage()
    {
        string[] keys =
        [
            .. typeof(UiStrings)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (string)field.GetRawConstantValue()!)
        ];

        Assert.True(keys.Length > 0, "No translation keys were found, so this guard checked nothing.");

        var offences = new List<string>();
        foreach (string culture in UiStrings.Languages.Keys)
        {
            foreach (string key in keys)
            {
                if (!UiStrings.Languages[culture].ContainsKey(key))
                {
                    offences.Add($"{culture} has no sentence for {key}, so the screen shows [{key}].");
                }
            }
        }

        // Assert.True with a joined message rather than Assert.Empty, because Assert.Empty
        // prints the collection ELIDED - the verdict arrives and the sentence saying what
        // to do about it does not.
        Assert.True(offences.Count == 0, string.Join(Environment.NewLine, offences));
    }
}
