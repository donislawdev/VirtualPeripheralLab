using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Nothing in the product is left over from a change that moved on without it.
///
/// Nobody reads this code line by line - the owner steers by behaviour, and the assistant that
/// writes it forgets between sessions. A helper written in one session and superseded in the next
/// keeps compiling, keeps passing, and keeps being read as something that matters. Added 2026-12-21
/// on the owner's decision, taken from Better Windows Services. On the day it was added here it
/// found seventeen such things, and several had a comment describing a use the product no longer
/// makes - the prose outlived the code it was about, as it had in the project this comes from.
///
/// <b>Private members are read here too, and nothing else holds them.</b> The project this comes
/// from refuses a dead private member in the build, through IDE0051 and IDE0052. This one has no
/// analyser configuration, so this scan is the only thing that sees one. <see cref="DeadCode"/> is
/// the scan, and says what it cannot see.
///
/// <b>A test is not a consumer.</b> A definition only its tests name is dead code with a test suite
/// attached - it passes, it reads as maintained, and nothing in the program would notice it gone.
/// When it exists FOR the tests, that is a reason, and the reason goes on the list below.
/// </summary>
public sealed class DeadCodeGuards
{
    /// <summary>
    /// The floor under the definitions read, well below the 2575 counted on 2026-12-21 on purpose. It
    /// catches a scan that read nothing, not a tree that shrank.
    /// </summary>
    private const int FewestDefinitionsRead = 1000;

    private const string Pending =
        "Named only by tests, and its comment does not say it exists for them. Found 2026-12-21 when this scan " +
        "was added and listed in OBS-127 for the owner to decide: delete it, or keep it as a seam the tests need " +
        "and say so in its comment.";

    private const string PendingStale =
        "Named only by tests, and its comment describes a use the product no longer makes - the prose outlived " +
        "the caller. Found 2026-12-21 when this scan was added and listed in OBS-127 for the owner to decide.";

    /// <summary>
    /// Reached from nowhere on purpose, each with the reason it stays. It may only get shorter, and the
    /// test below it refuses an entry the day that entry gains a caller or disappears.
    /// </summary>
    private static readonly Dictionary<string, string> KeptWithoutACaller = new(StringComparer.Ordinal)
    {
        ["Vpl.Core.Runs.LastResort.IsHoldingSomething"] =
            "Exists for the tests, and its comment says so in as many words: for guards, not for callers.",
        ["Vpl.Adapters.Iscsi.DeviceAdmission.IsOccupied"] = PendingStale,
        ["Vpl.Adapters.Iscsi.FaultSwitchboard.ArmDirectly"] = Pending,
        ["Vpl.Adapters.Iscsi.FaultSwitchboard.IsExhausted"] = Pending,
        ["Vpl.Adapters.Iscsi.FaultSwitchboard.NextThreshold"] = Pending,
        ["Vpl.Adapters.Iscsi.FileSystemNames.Raw"] = Pending,
        ["Vpl.Adapters.Iscsi.VplScsiTarget.Arm"] = Pending,
        ["Vpl.Adapters.Iscsi.VplScsiTarget.ScheduleIsExhausted"] = Pending,
        ["Vpl.Adapters.Observation.KernelFileJoin.Waiting"] = Pending,
        ["Vpl.Cli.CommandCatalogue.UsageOf"] =
            "Reached by nothing at all, not even a test, and its comment describes callers in messages that do not " +
            "call it. Found 2026-12-21 when this scan was added and listed in OBS-127 for the owner to decide.",
        ["Vpl.Core.Devices.FaultBehaviour.MediumProtectedErrorCode"] = PendingStale,
        ["Vpl.Core.Devices.FaultSchedule.StartsArmed"] = PendingStale,
        ["Vpl.Core.Runs.FaultProof.RestsOnReading"] = PendingStale,
        ["Vpl.Core.Runs.LaunchConsent.StoppingCode"] = Pending,
        ["Vpl.Core.Scenarios.ForbiddenFields.KnownNames"] = Pending,
        ["Vpl.Gui.DeviceScreenOutcome.HasPlan"] = Pending,
        ["Vpl.Gui.PathSettling.Settled"] = Pending,
    };

    private static readonly Lazy<DeadCodeScan> Product = new(() => DeadCodeScan.Of(
        Sources.Shipped().Select(path => (CodeShape.NameOf(path), CodeShape.TreeOf(path).GetRoot())),
        Sources.Testing().Select(path => CodeShape.TreeOf(path).GetRoot()),
        Sources.ShippedMarkup().Select(File.ReadAllText)));

    [Fact]
    public void NothingInTheProductIsReachedOnlyByItsTestsOrByNothing()
    {
        var scan = Product.Value;

        // The canary every scan here carries: one that read nothing finds nothing, in the same green.
        Assert.True(
            scan.FilesRead >= ShapeCeilings.FewestFilesRead && scan.Definitions.Count >= FewestDefinitionsRead,
            $"The dead-code scan read {scan.FilesRead} files and {scan.Definitions.Count} definitions - it is reading the wrong place.");

        var found = scan.Unreached()
            .Where(definition => !KeptWithoutACaller.ContainsKey(definition.Key))
            .Select(definition => $"  {definition.Where}{(scan.NamedByTests(definition) ? " - named only by tests" : string.Empty)}")
            .ToArray();

        Assert.True(
            found.Length == 0,
            "Nothing alive reaches these. Delete one - or, if it exists for the tests, put it on KeptWithoutACaller " +
            "with the reason and say so in its comment. Careful with a member only a report or a scenario file " +
            "reads by name: the report keys and the scenario format are public contracts, so deleting one changes " +
            "what the product writes or accepts." +
            Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void TheListOfCodeKeptWithoutACallerNamesOnlyCodeThatStillHasNone()
    {
        // The other direction, and the one that lets a list rot into a wish: an entry that gained a
        // caller, or whose code is gone, reads as a reason still being given.
        var unreached = Product.Value.Unreached().Select(definition => definition.Key).ToHashSet(StringComparer.Ordinal);
        var stale = KeptWithoutACaller.Keys.Where(key => !unreached.Contains(key)).ToArray();

        Assert.True(
            stale.Length == 0,
            "These are on the list of code kept without a caller, and either have a caller now or are gone. " +
            "Take them off, so the list keeps meaning what it says:" +
            Environment.NewLine + string.Join(Environment.NewLine, stale));
    }
}
