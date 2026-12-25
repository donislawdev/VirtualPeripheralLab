using System.Text;
using System.Text.Json;
using Vpl.Core;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// Holds the promise the walking skeleton exists to make: a run that injected no
/// fault says so, and ends with a code that tells a pipeline not to trust it.
/// </summary>
/// <remarks>
/// These assertions are deliberately about what did NOT happen - a channel that
/// stayed empty, a report that claims nothing was examined - because this project
/// has measured three times that an assertion on a returned flag survives the very
/// mutation it was written to catch.
///
/// The exit code assertions run against a real process. The unit tests covering
/// exit code precedence stayed green when the entry point was changed to return a
/// constant zero, which is exactly the failure this file exists to catch.
/// </remarks>
public sealed class CommandSurfaceTests
{
    private const string LibraryScenario = "scenarios/dying-pendrive.yaml";

    [Fact]
    public void LibraryScenario_EndsWithFaultNotInjected()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Equal((int)ExitCode.FaultNotInjected, result.ExitCode);
    }

    [Fact]
    public void LibraryScenario_SaysOutLoudThatItProvedNothing()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("proved nothing", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void LibraryScenario_ReportsThatNothingWasInjectedAndNothingPassed()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        // The absence is the point. A report that quietly omitted these would read
        // like a clean run to anything parsing it.
        Assert.Contains("\"faultsInjected\": 0", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"rulesPassed\": 0", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"anythingUnexamined\": true", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 A scenario from a newer contract ends with its own code on EVERY command.
    /// </summary>
    /// <remarks>
    /// ADR-52, and the theory is the assertion rather than three copies of one test. The
    /// refusal lives in the one load path all three commands share, so the thing worth
    /// proving is that no command grew its own way past it - which is exactly what a
    /// single command's test would not have seen.
    ///
    /// ⚠️ Until 2026-09-08 the code 6 stood in the enum, was printed by the help as a
    /// value this tool can return, and nothing returned it. This is the test that would
    /// have been red for three weeks.
    /// </remarks>
    [Theory]
    [InlineData("run")]
    [InlineData("device", "preview")]
    public void AScenarioFromANewerContractEndsWithSixWhicheverCommandReadsIt(
        string command, string? subcommand = null)
    {
        string path = WriteTemporaryScenario(
            "vpl-from-the-future.yaml",
            ["scenarioSchema: 99", "device:", "  sizeBytes: 1000"]);
        try
        {
            CommandResult result = subcommand is null
                ? CommandRunner.Run(command, path)
                : CommandRunner.Run(command, subcommand, path);

            Assert.Equal(6, result.ExitCode);

            // The sentence carries BOTH numbers. "Too new" without them is a refusal
            // nobody can act on.
            Assert.Contains("version 99", result.StandardError, StringComparison.Ordinal);
            Assert.Contains("version 1", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The old spelling of the version field is named, not merely refused.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE ONE A PERSON MEETS, because every scenario this project shipped
    /// carried the old spelling until ADR-52 and our own examples taught it. Refusing
    /// without naming it would send somebody looking for a field they believe they wrote.
    /// </remarks>
    [Fact]
    public void TheFormerSpellingOfTheVersionFieldIsNamedInTheRefusal()
    {
        string path = WriteTemporaryScenario(
            "vpl-old-spelling.yaml",
            ["schemaVersion: 1", "device:", "  sizeBytes: 1000"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            Assert.Equal(3, result.ExitCode);
            Assert.Contains("schemaVersion", result.StandardError, StringComparison.Ordinal);
            Assert.Contains("scenarioSchema", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A scenario saying nothing about itself is told all three things at once.</summary>
    /// <remarks>
    /// Format section 12: fixing one error per run is the cheapest way to put somebody off
    /// a tool. The assertion is on all three sentences together, because a reader stopping
    /// at the first would satisfy any test that only looked for one of them.
    /// </remarks>
    [Fact]
    public void AnEmptyMetaBlockIsAnsweredWithEveryReasonAtOnce()
    {
        string path = WriteTemporaryScenario(
            "vpl-no-meta.yaml",
            ["scenarioSchema: 1", "device:", "  sizeBytes: 1000"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            Assert.Equal(3, result.ExitCode);
            Assert.Contains("no 'meta' block", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The run report names the seed the run was driven from.</summary>
    /// <remarks>
    /// 🔴 ADR-52. The format makes a seed mandatory even where nothing is random, and a
    /// report that could not name it would describe a run nobody can repeat from the
    /// report alone. The value is asserted rather than the key, because a key printing
    /// null would pass any test that only looked for the name.
    /// </remarks>
    [Fact]
    public void LibraryScenario_NamesTheSeedItWasDrivenFrom()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("\"scenarioSeed\": 20260908", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>The run report names where every scheduled switch landed.</summary>
    /// <remarks>
    /// 🔴 ADR-51, AND THE EMPTY LIST IS THE ASSERTION RATHER THAN A WEAKER ONE. This
    /// command creates no device without a launch profile, so nothing can have switched
    /// and the honest answer is a list with nothing in it - which is exactly what a
    /// dropped field would also look like if the test only checked the name. So both are
    /// asserted together: the key is there, and it says the run switched nothing.
    ///
    /// ⚠️ THE OTHER REPORT CARRYING THIS FIELD CANNOT BE REACHED THIS WAY. Creation needs
    /// the measurement machine, so its copy is pinned by the source reading guard in
    /// Vpl.Structure.Tests - the arrangement ADR-43 had to build once already, for a
    /// report whose every field was unguarded.
    /// </remarks>
    [Fact]
    public void LibraryScenario_SaysWhereEachScheduledSwitchLanded()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("\"faultFiredAtBytes\": []", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>The run report lists every timeline step, each saying why nothing carried it.</summary>
    /// <remarks>
    /// 🔴 ADR-59. faultsRequested counts the preset's three steps and faultSteps holds three
    /// entries, so a pipeline can match the count to the list. Without a launch profile no
    /// device exists, so every step's reason is noDevice and nothing is injected - asserted
    /// with the values, because a dropped field would pass a test that looked for the key.
    /// </remarks>
    [Fact]
    public void LibraryScenario_ListsEveryStepWithTheReasonNothingCarriedIt()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("\"faultsRequested\": 3", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"faultSteps\": [", result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal(3, CountOf(result.StandardOutput, "\"reason\": \"noDevice\""));
        Assert.Contains("\"thresholdBytes\": 8000000", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"firedAtBytes\": null", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>An "apply" outside the timeline is named, and counted as asked for and not injected.</summary>
    /// <remarks>
    /// 🔴 ADR-59. The format ignores a field it does not have (section 3b), but a run claiming it
    /// injected everything asked of it would then be keeping quiet about it. Two requested,
    /// nothing injected: the step and the stray "apply".
    /// </remarks>
    [Fact]
    public void AnApplyOutsideTheTimelineIsNamedAndCountedAsAskedFor()
    {
        string path = WriteTemporaryScenario(
            "vpl-stray-apply.yaml",
            [
                "scenarioSchema: 1",
                "meta:",
                "  name: stray-apply",
                "  description: an apply outside the timeline",
                "  seed: 1",
                "device:",
                "  sizeBytes: 1000000",
                "apply: write-error",
                "timeline:",
                "  - on: { start: true }",
                "    apply: write-error",
            ]);
        try
        {
            CommandResult result = CommandRunner.Run("run", path);

            Assert.Equal((int)ExitCode.FaultNotInjected, result.ExitCode);
            Assert.Contains("'apply' outside the timeline (1 in all)", result.StandardError, StringComparison.Ordinal);
            Assert.Contains("\"faultsRequested\": 2", result.StandardOutput, StringComparison.Ordinal);
            Assert.Equal(1, CountOf(result.StandardOutput, "\"step\": "));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static int CountOf(string text, string fragment)
    {
        int count = 0;

        for (int at = text.IndexOf(fragment, StringComparison.Ordinal); at >= 0;
            at = text.IndexOf(fragment, at + fragment.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [Fact]
    public void LibraryScenario_KeepsProseOutOfTheDataChannel()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("\"exitCode\": 12", result.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("proved nothing", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// The run report carries the three fields the write cache fault is proven by, and
    /// without a device they all say zero.
    /// </summary>
    /// <remarks>
    /// The same arrangement as faultFiredAtBytes above: no launch profile means no
    /// device, so the honest value is zero, and the key is asserted together with it so
    /// that a dropped field cannot pass as a zero. The creation report's copy of these is
    /// pinned by the source reading guard in Vpl.Structure.Tests, for the reason ADR-43
    /// gives.
    /// </remarks>
    [Fact]
    public void UnflushedScenario_ReportsTheThreeCountsTheFaultIsProvenBy()
    {
        CommandResult result = CommandRunner.Run("run", "tests/scenarios/unflushed-write-cache-at-start.yaml");

        Assert.Contains("\"exitCode\": 12", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"faultUnflushedBytes\": 0", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"faultFlushedBytes\": 0", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"faultFlushRequests\": 0", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 THE PLAN SAYS WHETHER THE DEVICE WILL ADVERTISE A WRITE CACHE, AND IT FOLLOWS
    /// THE TIMELINE.
    /// </summary>
    /// <remarks>
    /// Two test scenarios with the same device block and a different fault: one asks
    /// for the cache, one does not. Asserted on both, because a preview printing true
    /// for every scenario would pass a test that only looked at the first - and would
    /// make every device answer MODE SENSE differently from the one the four measured
    /// faults were measured under.
    /// </remarks>
    [Fact]
    public void DevicePreview_AdvertisesAWriteCacheExactlyWhenTheTimelineNeedsOne()
    {
        CommandResult withholding = CommandRunner.Run("device", "preview", "tests/scenarios/unflushed-write-cache-at-start.yaml");
        CommandResult slow = CommandRunner.Run("device", "preview", "tests/scenarios/latency-at-start.yaml");

        Assert.Equal(0, withholding.ExitCode);
        Assert.Contains("\"advertisesWriteCache\": true", withholding.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"advertisesWriteCache\": false", slow.StandardOutput, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    [InlineData("")]
    public void AskingForHelp_SucceedsAndLeavesTheErrorChannelEmpty(string flag)
    {
        // The empty case is the tool run with nothing after it, which the rules put
        // in the same group as the two flags rather than among mistakes.
        string[] arguments = flag.Length == 0 ? [] : [flag];

        CommandResult result = CommandRunner.Run(arguments);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.Equal(string.Empty, result.StandardError);
        Assert.Contains("Usage:", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void Help_ListsEveryExitCodeInTheContract()
    {
        CommandResult result = CommandRunner.Run("--help");

        foreach (ExitCode code in Enum.GetValues<ExitCode>())
        {
            Assert.Contains(ContractName(code), result.StandardOutput, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Help_LeavesNoExitCodeWithoutAWordedDescription()
    {
        CommandResult result = CommandRunner.Run("--help");

        // An unrendered key prints as its own name in brackets rather than blank, so
        // a code added without a description shows up here instead of in a release.
        Assert.DoesNotContain("[help.", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_SucceedsAndPutsThePlanOnTheDataChannel()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.Contains("\"removable\": true", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_NamesWhatTheScenarioLeftUnsaidInsteadOfInventingIt()
    {
        // 🔴 THE SCENARIO IS WRITTEN HERE, AND IT USED TO BE BORROWED FROM THE LIBRARY.
        // Until 2026-09-07 this read the shipped preset, which stated no sectorSize -
        // and that hole was a defect, not a fixture: the preset could not create a
        // device at all, measured on the machine. A test needing an incomplete scenario
        // has to write one, or it quietly argues for leaving the library incomplete.
        string path = WriteTemporaryScenario(
            "vpl-preview-unsaid.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: 67108864", "  fileSystem: exFAT", "  removable: true"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            // The preview must say the field is unstated rather than print a plausible
            // number - the format contract does not make it mandatory, so any default
            // here would be invented contract.
            Assert.Contains("\"sectorSize\": null", result.StandardOutput, StringComparison.Ordinal);
            Assert.Contains("\"unspecified\": [\"sectorSize\"]", result.StandardOutput, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 🔴 The preview no longer tells anyone that removability turns write caching off.
    /// </summary>
    /// <remarks>
    /// It used to, and this test used to demand it. The sentence was a prediction made
    /// before anything was measured, and the measurement refuted both of its halves -
    /// OBS-66. Our removable device is not in the quick removal policy at all, and with
    /// the policy forced on, the unflushed-write-cache fault behaved identically to the
    /// byte: no MODE SELECT in 21138 commands, every flush delivered one to one. What
    /// decides that fault is the bit the device advertises, which the plan shows as
    /// advertisesWriteCache.
    ///
    /// ⚠️ DELIBERATELY BROAD. Any sentence about write caching on this channel reddens
    /// this, including a reworded version of the same claim. That is the point: the claim
    /// first arrived dressed as a measurement, so a new sentence here has to be argued for
    /// again rather than slip in under different words.
    /// </remarks>
    [Fact]
    public void DevicePreview_NoLongerClaimsThatRemovabilityTurnsWriteCachingOff()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.DoesNotContain("write caching", result.StandardError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("write caching", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 🔴 THE KEY STAYS, with the value it always had, although its meaning is refuted.
    /// </summary>
    /// <remarks>
    /// writeCachingDisabled is a public key of the plan, so it does not disappear without
    /// a schema version to announce it - inviolable rule 3. The preview output has no
    /// schema version yet, so the key goes the day it gets its first one. Until then it
    /// carries exactly what it carried before, a copy of removable, because a value that
    /// quietly changed under a kept name would be a worse break than a removed key.
    ///
    /// The library scenario is removable, so the value under test is true.
    /// </remarks>
    [Fact]
    public void DevicePreview_KeepsTheWriteCachingKeyWithTheValueItAlwaysCarried()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.Contains("\"removable\": true", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"writeCachingDisabled\": true", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_CreatesNothing()
    {
        // The preview exists to answer "what will this device be" without starting
        // anything. Nothing it does may leave a device behind.
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.DoesNotContain("created", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 🔴 The preview shows the drive letter PLAN, which for "auto" is the word itself.
    /// </summary>
    /// <remarks>
    /// Nothing here creates a device, so nothing here can know which letter "auto" would
    /// resolve to. Printing one would be inventing the single value this field exists to
    /// carry, in the command whose whole promise is that it invents nothing.
    ///
    /// This test creates no device: every path below refuses or previews, and the
    /// scenarios are written into the test's own temporary directory.
    /// </remarks>
    [Fact]
    public void DevicePreview_ShowsTheDriveLetterAsAskedForRatherThanResolvingIt()
    {
        string path = WriteTemporaryScenario(
            "vpl-preview-letter.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: 1000", "  driveLetter: auto"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            Assert.Equal((int)ExitCode.Ok, result.ExitCode);
            Assert.Contains("\"driveLetter\": \"auto\"", result.StandardOutput, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DevicePreview_OnAScenarioSayingNothingAboutALetter_PrintsNullRatherThanNone()
    {
        // Saying nothing means no letter, and the preview still prints null - the same
        // as every other unstated property. A preview printing "none" would stop being
        // able to say what the scenario actually asked for.
        //
        // A scenario of the test's own since W18, when the library pendrive started asking
        // for a letter: an application has to be able to find it.
        string path = WriteTemporaryScenario(
            "vpl-preview-no-letter.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: 1000"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            Assert.Equal((int)ExitCode.Ok, result.ExitCode);
            Assert.Contains("\"driveLetter\": null", result.StandardOutput, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 🔴 The preview prints the core's device plan, every field and in its order, and the
    /// list of unstated properties after it.
    /// </summary>
    /// <remarks>
    /// The command half of the parity OBS-69 found missing: the screen is held against the
    /// same list in DeviceScreenTests, so a field can no longer reach one surface and not
    /// the other. Read from the built tool's output, because the promise is about what a
    /// pipeline parses - which is the shape this whole suite is built on.
    ///
    /// The names come from a device that states nothing, on purpose. Which fields a plan
    /// has does not depend on the device, and a test that needed a full device to know the
    /// field list would be saying otherwise.
    /// </remarks>
    [Fact]
    public void DevicePreview_PrintsEveryFieldOfTheDevicePlanInItsOrder()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);

        using JsonDocument report = JsonDocument.Parse(result.StandardOutput);
        string[] printed = [.. report.RootElement.EnumerateObject().Select(field => field.Name)];
        string[] planned = [.. DevicePlan.Of(new DeviceProperties()).Select(field => field.Name), "unspecified"];

        Assert.Equal(planned, printed);
    }

    /// <summary>A drive letter outside the contract is refused before anything happens.</summary>
    /// <remarks>
    /// Lower case is the likeliest of the refused spellings and the one a person will
    /// hit first, so it is the one asserted here. The full set lives in the core tests,
    /// where it can be exercised without starting a process at all.
    /// </remarks>
    [Fact]
    public void DevicePreview_OnADriveLetterOutsideTheContract_IsRefusedAndQuotesIt()
    {
        string path = WriteTemporaryScenario(
            "vpl-preview-bad-letter.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: 1000", "  driveLetter: e"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            Assert.Equal((int)ExitCode.Config, result.ExitCode);
            Assert.Contains("driveLetter", result.StandardError, StringComparison.Ordinal);
            Assert.Equal(string.Empty, result.StandardOutput);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 🔴 A mount path in a scenario is refused with the sentence that says where it belongs - ADR-64.
    /// </summary>
    /// <remarks>
    /// The distinction is the whole point of the test: answering the field with "I do not understand
    /// this value" would send its author hunting for a typo in a line they wrote correctly. Since
    /// ADR-64 the folder is a launch profile field, so the sentence sends them there. Asserted on the
    /// words rather than only on the exit code, because both refusals carry the same code.
    /// </remarks>
    [Fact]
    public void DevicePreview_OnAMountPath_SendsTheFolderToTheLaunchProfile()
    {
        string path = WriteTemporaryScenario(
            "vpl-preview-mount.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: 1000", "  mountPath: C:\\somewhere"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            Assert.Equal((int)ExitCode.Config, result.ExitCode);
            Assert.Contains("belongs in your launch profile as mountPath", result.StandardError, StringComparison.Ordinal);
            Assert.Contains("--launch-profile", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string WriteTemporaryScenario(string name, string[] lines)
    {
        string path = Path.Combine(Path.GetTempPath(), name);
        File.WriteAllLines(path, lines);
        return path;
    }

    [Fact]
    public void DevicePreview_OnAScenarioCarryingACommandField_IsRefusedLikeARun()
    {
        string path = Path.Combine(Path.GetTempPath(), "vpl-preview-guard.yaml");
        File.WriteAllLines(path, [.. ScenarioFixture.Header, "device:", "  sizeBytes: 1000", "command: calc.exe"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            // The shape guard runs on every path that reads a scenario, not only on run.
            // A preview that skipped it would read a scenario the run would refuse.
            Assert.Equal((int)ExitCode.Config, result.ExitCode);
            Assert.Equal(string.Empty, result.StandardOutput);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// A scenario path nothing can act on, so that asking whether a command EXISTS
    /// never runs one for real.
    /// </summary>
    private const string UnusableScenario = "vpl-help-guard-no-such-scenario.yaml";

    /// <summary>
    /// Every command the help advertises is a command the tool actually knows.
    /// </summary>
    /// <remarks>
    /// This is the assertion the old one only claimed to be. Its predecessor looked
    /// for the substring "device preview" in the help text and never asked the tool
    /// anything - so when a mutation removed the dispatch branch on 2026-08-20, six
    /// tests reddened and that one stayed green while help advertised a command the
    /// tool answered USAGE to.
    ///
    /// WHAT THIS DOES NOT CHECK, written here rather than discovered later, and
    /// MEASURED rather than reasoned about - the first draft of this paragraph claimed
    /// a gap that turned out not to exist, and a mutation said so.
    ///
    /// It cannot prove the other direction - that the tool advertises nothing it fails
    /// to dispatch, and skips nothing it does - because there is no way from HERE to
    /// enumerate what the tool offers, and this suite deliberately does not call into
    /// the tool's own types. That direction lives in the surface parity guard, which
    /// owns an independent registry of what the product is supposed to offer and holds
    /// the help up against it. Measured 2026-08-22: a renderer made to skip a catalogue
    /// entry reddens two assertions over there and none here.
    ///
    /// A command deleted from BOTH sides is also invisible here, and deliberately so.
    /// Same address: that registry is hand maintained with a floor under it exactly so
    /// a function cannot be quietly tidied away - measured the same day, a catalogue
    /// entry renamed out of existence reddens that guard and none of these.
    /// </remarks>
    [Fact]
    public void EveryCommandTheHelpAdvertisesIsKnownToTheTool()
    {
        foreach (string[] command in CommandsAdvertisedInHelp())
        {
            int code = CommandRunner.Run([.. command, UnusableScenario]).ExitCode;

            Assert.False(
                code == (int)ExitCode.Ok,
                $"'{string.Join(' ', command)}' reported success on a scenario path that does not "
                + "exist. This guard rests on no command being able to act on a file it cannot find. "
                + "Rework it before trusting it again.");

            Assert.False(
                code == (int)ExitCode.Usage,
                $"The help advertises '{string.Join(' ', command)}' and the tool answers USAGE to "
                + "it. Either the command was removed and the help was not, or the help was "
                + "written for a command nobody built.");
        }
    }

    /// <summary>
    /// The floor under the assertion above.
    /// </summary>
    /// <remarks>
    /// That test walks a collection, and an empty collection has nothing to fail on -
    /// so a parser that stopped understanding the help layout would pass it while
    /// checking nothing at all. This project has measured that shape four times in
    /// its own guards.
    ///
    /// The floor is structural rather than a count: the parsed set must be non empty
    /// AND must contain the one command the tool has had since the walking skeleton.
    /// A count would need editing every time a command is added, and a number edited
    /// that often stops being read.
    /// </remarks>
    [Fact]
    public void TheHelpParserFoundRealCommandsBeforeItFoundNothingWrong()
    {
        string[][] commands = CommandsAdvertisedInHelp();

        Assert.NotEmpty(commands);
        Assert.Contains(commands, command => command is ["run"]);
    }

    /// <summary>
    /// The negative control: the probe can tell a real command from an invented one.
    /// </summary>
    /// <remarks>
    /// Without this, a probe that answered "recognised" to everything would satisfy
    /// the assertion above no matter what the tool did. A positive control alone
    /// proves the question was asked, never that the answer discriminates.
    /// </remarks>
    [Fact]
    public void ACommandTheHelpDoesNotAdvertiseIsRejected()
    {
        string[][] advertised = CommandsAdvertisedInHelp();
        Assert.DoesNotContain(advertised, command => command is ["frobnicate"]);

        CommandResult result = CommandRunner.Run("frobnicate", UnusableScenario);

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    /// <summary>
    /// A wrong command is answered with the commands that are right.
    /// </summary>
    /// <remarks>
    /// The message that used to answer an unknown command named ONE command as though
    /// it were the only one, so somebody typing "vpl device" was told about "vpl run".
    /// That was true when the tool had a single command and quietly stopped being true.
    ///
    /// Checked against the commands the help advertises rather than a written list, so
    /// this cannot be the third hand maintained copy of the very thing OBS-16 was about.
    /// </remarks>
    [Fact]
    public void AnUnknownCommandIsAnsweredWithTheCommandsThatDoExist()
    {
        CommandResult result = CommandRunner.Run("frobnicate");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);

        foreach (string[] command in CommandsAdvertisedInHelp())
        {
            Assert.Contains(
                string.Join(' ', command),
                result.StandardError,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The commands named in the usage block of the real tool's help output.
    /// </summary>
    /// <remarks>
    /// Read from the built binary rather than from the catalogue type, because this
    /// suite deliberately does not call into the tool's own code: the promise being
    /// kept is what a person and a pipeline observe from outside.
    ///
    /// The block runs from the usage heading to the first blank line. On each line
    /// the invocation is separated from its description by at least two spaces, which
    /// the renderer guarantees by padding to the longest invocation. Words end at the
    /// first argument placeholder or flag, so "vpl --help" yields no command - asking
    /// for help is a flag rather than a command, and the parity registry records why.
    /// </remarks>
    /// <summary>
    /// Every line of the usage block says what its command is for.
    /// </summary>
    /// <remarks>
    /// Measured 2026-08-22, before this existed: emptying one description left the
    /// help printing an invocation with nothing after it, and all 110 tests passed.
    /// A line that names a command and says nothing about it is worse than no line,
    /// because the command looks documented.
    ///
    /// The renderer pads the invocation and puts two spaces before the description, so
    /// a line with no run of two spaces has no description at all. The block reader
    /// trims, which is why an empty description leaves no trailing gap to find.
    /// </remarks>
    [Fact]
    public void EveryLineOfTheUsageBlockSaysWhatItIsFor()
    {
        string[] lines = UsageLines();

        // Floor. An empty block has no line to fail on, so the walk below would pass
        // having looked at nothing.
        Assert.NotEmpty(lines);

        foreach (string line in lines)
        {
            Assert.False(
                string.IsNullOrWhiteSpace(DescriptionIn(line)),
                $"The usage line '{line}' carries no description.");
        }
    }

    /// <summary>
    /// No two commands are described with the same sentence.
    /// </summary>
    /// <remarks>
    /// The key is derived from the command words now, so a description cannot be paired
    /// with the wrong command any more. What derivation cannot prevent is the SENTENCE
    /// behind a correct key being wrong, and no guard can - knowing what each command
    /// ought to say would mean keeping a second copy of every description.
    ///
    /// This catches the one shape of that mistake worth catching: the same sentence
    /// under two keys, which is what copying an entry and forgetting to change its text
    /// produces.
    /// </remarks>
    [Fact]
    public void NoTwoCommandsAreDescribedTheSameWay()
    {
        string[] descriptions = [.. UsageLines().Select(DescriptionIn)];

        Assert.NotEmpty(descriptions);
        Assert.Equal(descriptions.Length, descriptions.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>What a usage line says after the invocation, empty when it says nothing.</summary>
    private static string DescriptionIn(string usageLine)
    {
        int gap = usageLine.IndexOf("  ", StringComparison.Ordinal);

        return gap < 0 ? string.Empty : usageLine[gap..].Trim();
    }

    /// <summary>The lines of the usage block, whole and trimmed.</summary>
    private static string[] UsageLines()
    {
        string help = CommandRunner.Run("--help").StandardOutput;
        var lines = new List<string>();
        bool inUsage = false;

        foreach (string line in help.Split('\n'))
        {
            string trimmed = line.Trim();

            if (!inUsage)
            {
                inUsage = trimmed.Equals("Usage:", StringComparison.Ordinal);
                continue;
            }

            if (trimmed.Length == 0)
            {
                break;
            }

            lines.Add(trimmed);
        }

        return [.. lines];
    }

    private static string[][] CommandsAdvertisedInHelp()
    {
        var commands = new List<string[]>();

        foreach (string line in UsageLines())
        {
            int gap = line.IndexOf("  ", StringComparison.Ordinal);
            string invocation = gap < 0 ? line : line[..gap];

            string[] tokens = invocation.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || !tokens[0].Equals("vpl", StringComparison.Ordinal))
            {
                continue;
            }

            string[] words = [.. tokens
                .Skip(1)
                .TakeWhile(token => token[0] is not ('<' or '[' or '-'))];

            if (words.Length > 0)
            {
                commands.Add(words);
            }
        }

        return [.. commands];
    }

    [Fact]
    public void BadInvocation_WritesNothingAtAllToTheDataChannel()
    {
        CommandResult result = CommandRunner.Run("frobnicate");

        // A script that redirected the data channel to a file must get an empty file
        // for a run that failed, never a file holding half a result.
        Assert.Equal(string.Empty, result.StandardOutput);
        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    /// <summary>
    /// The published name of an exit code, worked out here from the enum member
    /// independently of the way the tool works it out. Two derivations that agree
    /// are evidence, one shared helper called twice is not.
    /// </summary>
    private static string ContractName(ExitCode code)
    {
        string name = code.ToString();
        var builder = new StringBuilder();

        foreach (char letter in name)
        {
            if (builder.Length > 0 && char.IsUpper(letter))
            {
                builder.Append('_');
            }

            builder.Append(char.ToUpperInvariant(letter));
        }

        return builder.ToString();
    }

    [Fact]
    public void AnOptionThisCommandDoesNotKnowIsRefusedRatherThanIgnored()
    {
        // 🔴 MEASURED BEFORE IT WAS FIXED. The device commands read their argument out of
        // position zero and looked at nothing else, so this line ran a normal preview and
        // said nothing about the word it had thrown away. Exit code 2 was declared in the
        // table from the beginning and returned by nothing at all.
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario, "--allow-launch");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);

        // 🔴 AND NOTHING WAS PRODUCED. A refusal that still printed the report would be
        // the report a pipeline reads, next to a complaint on the other channel.
        Assert.True(
            result.StandardOutput.Length == 0,
            "A refused command line still wrote to the data channel: " + result.StandardOutput);
    }

    [Fact]
    public void AnOptionAnotherCommandAcceptsIsStillUnknownHere()
    {
        // Options are not global. --launch-profile belongs to run, and device create
        // silently accepting it would let somebody believe a profile had been read.
        // 🔴 Refused before dispatch, so no device is created by this test.
        CommandResult result = CommandRunner.Run(
            "device", "create", LibraryScenario, "--launch-profile", "somewhere.yaml");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    [Fact]
    public void WordsBeyondTheOneArgumentAreRefusedRatherThanDropped()
    {
        // Picking the first and ignoring the rest is how a line that says one thing gets
        // a run that does another. The extra word here is not an option either, so this
        // is the plain argument count rather than the option check catching it.
        CommandResult result = CommandRunner.Run("run", LibraryScenario, "extra-word");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    /// <summary>A path that is there and says nothing is what a pipeline sends when its variable is not set.</summary>
    /// <remarks>
    /// Found by the fuzzing tests, 2026-12-22: each of these ended with code 1 and a stack trace, and
    /// an empty --junit only once the whole run was over. The control is the test below this one.
    /// </remarks>
    [Theory]
    [InlineData("run", "")]
    [InlineData("run", " ")]
    [InlineData("device", "preview", "")]
    [InlineData("device", "create", "")]
    [InlineData("device", "hold", "")]
    [InlineData("run", LibraryScenario, "--launch-profile", "")]
    [InlineData("run", LibraryScenario, "--junit", " ")]
    public void AnEmptyPathIsAUsageErrorBeforeAnythingIsRead(params string[] words)
    {
        CommandResult result = CommandRunner.Run(words);

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
        Assert.Contains("empty", result.StandardError, StringComparison.Ordinal);
        Assert.Empty(result.StandardOutput);
    }

    [Fact]
    public void AScenarioPathIsStillAcceptedWhenItIsTheOnlyWord()
    {
        // The control that keeps the three refusals above from being satisfied by a
        // parser that refuses everything. Without it, "always return usage" passes all of
        // them and this file would say the surface works.
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("sizeBytes", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void ASizeThatCanNeverWorkEndsWithADifferentCodeFromASizeThatIsNonsense()
    {
        // 🔴 THE DISTINCTION IS THE CLAIM, so both halves are asserted together. The table
        // has said since it existed that 3 means a malformed scenario and 4 means one that
        // is well formed and cannot be carried out, and until 2026-09-03 this reader
        // answered 3 to both. Asserting only the new code would pass against a version
        // that answered 4 to everything.
        //
        // Through the built binary, because the exit code a pipeline reads is the whole
        // point and a unit level check leaves exactly that wiring untouched.
        string impossible = WriteTemporaryScenario(
            "vpl-size-impossible.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: 9223372036854775807"]);
        string nonsense = WriteTemporaryScenario(
            "vpl-size-nonsense.yaml",
            [.. ScenarioFixture.Header, "device:", "  sizeBytes: banana"]);
        try
        {
            Assert.Equal(
                (int)ExitCode.Data,
                CommandRunner.Run("device", "preview", impossible).ExitCode);

            Assert.Equal(
                (int)ExitCode.Config,
                CommandRunner.Run("device", "preview", nonsense).ExitCode);
        }
        finally
        {
            File.Delete(impossible);
            File.Delete(nonsense);
        }
    }
}

/// <summary>
/// The run command names WHY nothing on the timeline could run.
/// </summary>
/// <remarks>
/// 🔴 Until this existed the command reported "3 requested, 0 injected" and left the
/// reader to guess between three very different situations: faults this version does
/// not know, triggers it cannot watch, or a tool that is simply broken. The exit code
/// was the same in all three.
///
/// Runs the built binary as a process (ADR-15), because a unit level variant leaves
/// untouched exactly the wiring that carries these sentences to a person.
/// </remarks>
public sealed class TimelineRefusalSurfaceTests
{
    private const string LibraryScenario = "scenarios/dying-pendrive.yaml";

    /// <remarks>
    /// ⚠️ THIS RAN AGAINST THE SIGNATURE SCENARIO UNTIL 2026-09-07 AND DECAYED THE MOMENT
    /// ITS FIRST STEP BECAME CARRIABLE. The property is "a refused step is named by the
    /// line its author wrote", which has nothing to do with how many of the preset's steps
    /// are still out of reach - so the fixture is built here out of faults that can never
    /// become injectable, and the preset gets its own progress marker further down.
    /// </remarks>
    [Fact]
    public void EveryRefusedStepIsNamedWithItsNumber()
    {
        string path = WriteTemporaryScenario(
            "vpl-timeline-three-refused.yaml",
            [
                .. ScenarioFixture.Header,
                "device:",
                "  sizeBytes: 1048576",
                "timeline:",
                "  - on: { start: true }",
                "    apply: not-a-real-fault-and-never-will-be",
                "  - on: { bytesWritten: 1000 }",
                "    apply: also-not-a-real-fault-and-never-will-be",
                "  - on: { bytesWritten: 2000 }",
                "    apply: still-not-a-real-fault-and-never-will-be",
            ]);
        try
        {
            CommandResult result = CommandRunner.Run("run", path);

            Assert.Contains("step 1:", result.StandardError, StringComparison.Ordinal);
            Assert.Contains("step 2:", result.StandardError, StringComparison.Ordinal);
            Assert.Contains("step 3:", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 🔴 THE REFUSAL SUMMARY MAY NOT CLAIM MORE THAN THE STEPS DO.
    /// </summary>
    /// <remarks>
    /// Written after the sentence behind this summary was caught lying on 2026-09-07. It
    /// opened with "Nothing on the timeline can run as written", which was true while a
    /// refused step meant the whole timeline was out of reach. Delivering the bytesWritten
    /// trigger made one step of the signature preset carriable while two were not, and the
    /// sentence went on claiming nothing could run - in a run that ended with the exit code
    /// it was supposed to. **Nothing was red.** It was found by reading the prose.
    ///
    /// ⚠️ TWO ASSERTIONS BECAUSE ONE OF THEM ALONE IS WEAK. The count proves the numbers
    /// were computed. The absent absolute proves the sentence around them was not left
    /// behind. A repair that fixed the numbers and kept the word would pass the first.
    /// </remarks>
    [Fact]
    public void ThePartlyRefusedTimelineIsNotReportedAsWhollyRefused()
    {
        string path = WriteTemporaryScenario(
            "vpl-timeline-partly-refused.yaml",
            [
                .. ScenarioFixture.Header,
                "device:",
                "  sizeBytes: 1048576",
                "timeline:",
                "  - on: { start: true }",
                "    apply: write-error",
                "  - on: { bytesWritten: 1000 }",
                "    apply: not-a-real-fault-and-never-will-be",
                "  - on: { bytesWritten: 2000 }",
                "    apply: also-not-a-real-fault-and-never-will-be",
            ]);
        try
        {
            CommandResult result = CommandRunner.Run("run", path);

            Assert.Contains("2 of 3 timeline steps", result.StandardError, StringComparison.Ordinal);
            Assert.DoesNotContain("Nothing on the timeline", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Writes a scenario to a temporary file and hands back its path.</summary>
    private static string WriteTemporaryScenario(string name, string[] lines)
    {
        string path = Path.Combine(Path.GetTempPath(), name);
        File.WriteAllLines(path, lines);
        return path;
    }

    /// <summary>
    /// 🔴 A STEP BLOCKED SEVERAL WAYS REPORTS EVERY REASON, NOT THE FIRST ONE FOUND.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS TEST USED THE SIGNATURE SCENARIO UNTIL 2026-09-07 AND THE FIXTURE DECAYED
    /// UNDER IT. Its first step tripped three blockers - an unsupported fault, an
    /// unreadable parameter block and an unsupported trigger - and the assertion counted
    /// three. Delivering latency turned two of those three into supported behaviour, so
    /// the same step now trips ONE, and the test went red for a change that was correct.
    ///
    /// 🔴 THE LESSON IS ABOUT WHAT IT WAS MEASURING. The property is "all reasons at
    /// once". The number three was a fact about the preset on that day. Pinning a
    /// property to a fixture that the roadmap is committed to changing means the test
    /// weakens silently every time a feature lands - it would have kept passing at two
    /// reasons, and at one it went red instead of at zero, which is luck.
    ///
    /// So the fixture is built here and cannot decay: a fault name that will never
    /// resolve, beside a modifier and a trigger this version does not carry. The
    /// unresolvable name is the load bearing part - no future slice can make it
    /// injectable, so the count stays three.
    /// </remarks>
    [Fact]
    public void AStepBlockedThreeWaysReportsAllThreeReasons()
    {
        // 🔴 REBUILT 2026-09-07, ONE SLICE AFTER THE LAST REBUILD CLAIMED IT COULD NOT
        // DECAY - and the claim was wrong in an instructive way. The fixture kept a made
        // up fault name, which is permanent, but paired it with `bytesWritten` and a
        // modifier, both of which were already on the roadmap. A fixture is only as
        // durable as its WEAKEST blocker, not its strongest.
        //
        // All three here are permanent: the fault vocabulary is closed (D20), so is the
        // trigger vocabulary, and an unknown fault can never grow parameters.
        string path = WriteTemporaryScenario(
            "vpl-timeline-three-blockers.yaml",
            [
                .. ScenarioFixture.Header,
                "device:",
                "  sizeBytes: 1048576",
                "timeline:",
                "  - on: { not-a-real-trigger-and-never-will-be: true }",
                "    apply: not-a-real-fault-and-never-will-be",
                "    with:",
                "      notARealParameter: 5",
            ]);
        try
        {
            CommandResult result = CommandRunner.Run("run", path);

            string[] stepOne = result.StandardError
                .Split('\n')
                .Where(line => line.Contains("step 1:", StringComparison.Ordinal))
                .ToArray();

            Assert.True(
                stepOne.Length == 3,
                $"Expected three reasons for step 1 and got {stepOne.Length}:\n"
                + string.Join("\n", stepOne));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Exactly how far the signature preset gets today, step by step.
    /// </summary>
    /// <remarks>
    /// 🔴 THE PROGRESS MARKER, AND DELIBERATELY A TEST RATHER THAN A SENTENCE IN A
    /// DOCUMENT. The preset becoming runnable is the exit condition of this whole stage,
    /// and it should not be possible to reach it without something going red.
    ///
    /// ⚠️ IT HAS ALREADY FIRED TWICE, ON 2026-09-07 AND 2026-09-08, WHICH IS THE POINT OF
    /// IT EXISTING. The first version asserted that step ONE was blocked by its trigger
    /// alone. Delivering the bytesWritten trigger made that step carriable and this test
    /// went red on the same day it was meant to. The second asserted that step THREE was
    /// blocked by write-protect's missing second half. P6c-2 delivered the deferred system
    /// call of ADR-49 and it went red again. The marker now sits two notches further along.
    ///
    /// ✅ IT FIRED A THIRD TIME ON 2026-09-12 AND THAT WAS THE LAST OF ITS OLD SHAPE.
    /// `frequency: { oneIn: N }` was step 2's only remaining blocker. Delivering it left
    /// the preset with nothing refused at all, so an assertion counting refusals had
    /// nothing left to count. As its own comment demanded, it is now an assertion about
    /// the preset RUNNING WHOLE rather than about how far it gets.
    ///
    /// 🔴 WHAT THIS STILL CANNOT SAY, AND IT IS HALF THE EXIT CONDITION. Running whole is
    /// not the same as producing a verdict with evidence behind it: `vpl run` without a
    /// launch profile creates no device (ADR-33), so nothing here arms anything and the
    /// honest end of this run is FAULT_NOT_INJECTED. The other half is a live run on the
    /// measurement machine under a real application, and no test in this suite can stand
    /// in for it - which is why that half is proved by measurement and recorded in the
    /// catalogue, not here.
    ///
    /// ⚠️ THE REFUSAL ASSERTIONS STAY, IN THE OPPOSITE DIRECTION. They no longer mark
    /// progress. They are a ratchet. A refusal widened by accident - a modifier reader
    /// made stricter, a limit mis-stated - would put a step back on the list, and this is
    /// the only thing that would notice the preset quietly ceasing to run.
    /// </remarks>
    [Fact]
    public void TheSignaturePresetRunsWholeWithNoStepRefused()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        string[] Reasons(string step) => result.StandardError
            .Split('\n')
            .Where(line => line.Contains(step, StringComparison.Ordinal))
            .ToArray();

        foreach (string step in (string[])["step 1:", "step 2:", "step 3:"])
        {
            Assert.True(
                Reasons(step).Length == 0,
                $"The preset should run whole, but {step} is refused:\n"
                + string.Join("\n", Reasons(step)));
        }

        // 🔴 AND THE SUMMARY LINE HAS TO BE GONE WITH THEM. Three silent steps beside a
        // sentence still saying something cannot run would mean the count and the reasons
        // disagreed - which is the shape OBS-52 took, where prose and data contradicted
        // each other inside one run and only the prose was wrong.
        Assert.DoesNotContain("cannot run as written", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// A fault this version cannot inject is named back in the scenario's own spelling.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS TEST NAMED TWO FAULTS, THEN ONE, AND NOW NAMES A MADE UP ONE - and the
    /// history is left visible because it is the same lesson twice. It quoted
    /// write-protect until that became injectable on 2026-09-06, then latency until that
    /// became injectable on 2026-09-07. Each time the property held and the FIXTURE
    /// expired: the signature scenario is the list of things this version cannot do yet,
    /// so every slice shortens it, and a test anchored to it is a test with a countdown.
    ///
    /// The property never changed: what a person reads back has to be the string they
    /// typed, so that a real typo is findable and a correct name is not doubted. It is
    /// now measured against a name no slice can ever make injectable.
    /// </remarks>
    [Fact]
    public void TheFaultNameIsQuotedAsTheScenarioSpelledIt()
    {
        string path = WriteTemporaryScenario(
            "vpl-timeline-misspelled-fault.yaml",
            [
                .. ScenarioFixture.Header,
                "device:",
                "  sizeBytes: 1048576",
                "timeline:",
                "  - on: { start: true }",

                // A plausible typo rather than nonsense: somebody who wrote this is
                // looking for the line they typed, and finding "write-eror" quoted back
                // is what tells them where to look.
                "    apply: write-eror",
            ]);
        try
        {
            CommandResult result = CommandRunner.Run("run", path);

            Assert.Contains("'write-eror'", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheFaultThisVersionKnowsIsNotReportedAsUnknown()
    {
        // write-error and write-protect ARE injectable. Their steps are refused for the
        // modifier and the trigger, and saying otherwise would send somebody hunting a
        // typo in a name that is perfectly correct.
        //
        // 🔴 BOTH ARE LISTED RATHER THAN ONE, and the second was added on the day
        // write-protect became injectable. A fault crossing from "cannot inject" to "can"
        // has to be added HERE in the same edit it is removed from the assertion above,
        // otherwise nothing notices when a later change quietly pushes it back.
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.DoesNotContain("inject 'write-error'", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("inject 'write-protect'", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReasonsGoToTheDiagnosticChannelAndNotTheDataChannel()
    {
        // Prose on the data channel would land in whatever is parsing the report.
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.DoesNotContain("step 1:", result.StandardOutput, StringComparison.Ordinal);
    }
}
