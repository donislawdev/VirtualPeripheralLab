using System.Reflection;
using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Application.Narration;
using Vpl.Application.Sessions;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Sessions;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Every sentence a run can say on the run screen exists in every language the interface carries.
/// </summary>
/// <remarks>
/// 🔴 THE RUN SPEAKS IN KEYS AND THE SCREEN OWNS THE WORDS (architecture 1d), so a key with no
/// sentence here reaches a person as the key in brackets - in the middle of a run, which is the
/// worst moment to learn the tool forgot to say something. The command line has the same guard
/// over its own catalogue (MessageCatalogueTests), and this is the screen's half.
///
/// THE HOLDERS ARE NAMED, NOT SEARCHED FOR. A run reaches the keys of exactly these types: its own,
/// the core's run and refusal keys it narrates, the launcher's, the executor's, and the reasons a
/// rule could not be judged. A new holder a run starts saying keys from has to be added here on
/// purpose, the way MessageCatalogueTests asks for it on the command line.
///
/// ⚠️ WHAT IT LEAVES OUT IS NAMED TOO, with the reason - keys only `vpl device create` says on the
/// command line, which has no screen, and the entry point's own failure sentence, which the
/// interface words in UiStrings.UnhandledFailure instead.
/// </remarks>
public sealed class RunNarrationTests
{
    private static readonly Type[] KeyHolders =
    [
        typeof(ApplicationMessageKeys),
        typeof(RunMessageKeys),
        typeof(DeviceRefusalKeys),
        typeof(TimelineRefusalKeys),
        typeof(TargetRefusalKeys),
        typeof(LaunchMessageKeys),
        typeof(AdapterMessageKeys),
        typeof(VerdictReasons),
        typeof(SessionMessageKeys),
        typeof(SessionRefusalKeys),
    ];

    /// <summary>Keys of those holders a run on this screen never says.</summary>
    private static readonly string[] NeverSaidOnTheRunScreen =
    [
        // Said only by DeviceProofRun - `vpl device create`, which proves a fault with the
        // tool's own writes and has no screen.
        ApplicationMessageKeys.FaultWaitsForAThresholdThisCommandCannotReach,
        ApplicationMessageKeys.FaultStrikesTooRarelyForThisCommand,
        ApplicationMessageKeys.FaultCannotBeProvenHere,
        ApplicationMessageKeys.FaultNeedsAProvenWritableRange,
        ApplicationMessageKeys.FaultHasNoWholeSectorToAlter,
        ApplicationMessageKeys.FaultControlReadDisagrees,
        ApplicationMessageKeys.LayoutClearFailed,
        ApplicationMessageKeys.DeviceCreatedAndReleased,

        // The command line's entry point, for a failure nothing else caught. The interface's
        // own entry point says UnhandledFailure instead.
        RunMessageKeys.UnexpectedFailure,
    ];

    /// <summary>A floor well under the real count - a canary against a search that found nothing.</summary>
    private const int FewestKeysWorthTrusting = 100;

    private static IEnumerable<(string Owner, string Key)> DeclaredKeys(IEnumerable<Type> holders) =>
        holders.SelectMany(holder => holder
            .GetFields(BindingFlags.Static | BindingFlags.Public)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => (holder.Name, (string)field.GetRawConstantValue()!))
            .Where(entry => entry.Item2.Contains('.', StringComparison.Ordinal)));

    /// <summary>Every key of these holders a language has no sentence for, as "language owner key".</summary>
    private static string[] Missing(IEnumerable<(string Owner, string Key)> keys) =>
    [
        .. from language in UiStrings.Languages
           from entry in keys
           where !NeverSaidOnTheRunScreen.Contains(entry.Key, StringComparer.Ordinal)
           where !language.Value.ContainsKey(entry.Key)
           orderby language.Key, entry.Key
           select $"{language.Key} {entry.Owner} {entry.Key}",
    ];

    [Fact]
    public void EveryKeyARunCanSayHasASentenceInEveryLanguage()
    {
        string[] missing = Missing(DeclaredKeys(KeyHolders));

        Assert.True(
            missing.Length == 0,
            "A run can say these keys and the run screen has no sentence for them, so a person "
            + "would read the key in brackets:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
    }

    /// <summary>
    /// 🔴 THE CANARY. The check above must be able to fail: a key no catalogue has is reported, in
    /// every language.
    /// </summary>
    [Fact]
    public void TheCheckReportsAKeyNoLanguageHas()
    {
        string[] missing = Missing([("Canary", "gui.test.noSuchSentence")]);

        Assert.Equal(UiStrings.Languages.Count, missing.Length);
    }

    [Fact]
    public void TheSearchFoundKeysInEveryHolder()
    {
        var found = DeclaredKeys(KeyHolders).ToList();

        Assert.True(found.Count >= FewestKeysWorthTrusting, $"Only {found.Count} keys were found.");

        foreach (Type holder in KeyHolders)
        {
            Assert.True(
                found.Any(entry => entry.Owner == holder.Name),
                $"{holder.Name} gave no keys, so the check above says nothing about it.");
        }
    }

    /// <summary>An exclusion that names no key any more is a hole nobody would notice.</summary>
    [Fact]
    public void EveryExclusionIsStillAKeyOfTheseHolders()
    {
        var declared = DeclaredKeys(KeyHolders).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        Assert.All(NeverSaidOnTheRunScreen, key => Assert.Contains(key, declared));
    }

    // ----- the narrator that says them --------------------------------------------

    [Fact]
    public void TheNarratorRendersALineInsideALineAndWordsThatAreNotOurs()
    {
        var said = new List<string>();
        var narrator = new ScreenNarrator("en", said.Add);

        narrator.Say(NarratorLine.Of(
            ApplicationMessageKeys.RuleCouldNotBeJudged, "handle-leak", NarratorLine.Of(VerdictReasons.ThresholdNotMeasured)));
        narrator.TrySay(NarratorLine.Verbatim("System.IO.IOException: the disk is full"));

        Assert.Equal(
            new[]
            {
                "Rule 'handle-leak' could not be judged: " + UiStrings.Render(VerdictReasons.ThresholdNotMeasured, "en"),
                "System.IO.IOException: the disk is full",
            },
            said);
    }

    [Fact]
    public void TheNarratorSpeaksTheScreensLanguage()
    {
        var said = new List<string>();
        new ScreenNarrator("pl", said.Add).Say(NarratorLine.Of(ApplicationMessageKeys.ScenarioAccepted));

        Assert.Equal(new[] { "Scenariusz przyjęty." }, said);
    }
}
