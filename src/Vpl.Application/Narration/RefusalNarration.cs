using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Application.Narration;

/// <summary>
/// The sentences a refused part of a scenario earns, said through any narrator.
/// </summary>
/// <remarks>
/// One copy for every caller - the run, the create command and the preview - which is the
/// shape this project has already been bitten by in reverse: the same four lines stood in
/// three places, and a message improved in one was left stale in the other two.
/// </remarks>
public static class RefusalNarration
{
    /// <summary>Says why a device block was refused, in the words that refusal earns.</summary>
    /// <remarks>
    /// A refusal can mean two different things and the key decides which sentence tells
    /// the truth. "I do not understand this value" sends a person to what they wrote.
    /// "This field is in the contract and this version does not deliver it" tells them
    /// their file is fine and the tool is behind - and answering the second with the
    /// first sends them hunting for a typo in a correct line.
    ///
    /// 🔴 BOTH VALUES COME OUT OF SOMEBODY ELSE'S FILE AND BOTH GO TO A TERMINAL.
    /// VerbatimDisplay exists for exactly this and was used for exactly one thing -
    /// the launch command - while scenarios, which arrive from strangers by design,
    /// went through raw. Its own documentation names the risk: a control sequence
    /// passed through from somebody else's file can render a refusal as an approval.
    ///
    /// The safe-to-print form is used rather than the revealed one, because this is a
    /// sentence a person reads, not evidence being compared. When the value carries
    /// something that could rewrite the line, the reader is told so out loud instead
    /// of being left to notice.
    /// </remarks>
    public static void DeviceRefusal(INarrator narrator, DeviceReadResult read)
    {
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(read);

        VerbatimDisplay.ThreeForms field = VerbatimDisplay.Of(read.OffendingField);
        VerbatimDisplay.ThreeForms value = VerbatimDisplay.Of(read.OffendingValue);

        narrator.Say(NarratorLine.Of(
            read.RefusalMessageKey ?? ApplicationMessageKeys.DeviceFieldNotUnderstood,
            field.Source,
            value.Source));

        if (VerbatimDisplay.LooksHostile(read.OffendingField)
            || VerbatimDisplay.LooksHostile(read.OffendingValue))
        {
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.ScenarioValueLooksHostile, field.Revealed, value.Revealed));
        }
    }

    /// <summary>Names, step by step, why nothing on the timeline could run.</summary>
    /// <remarks>
    /// Diagnostic channel, never the data channel. The machine report carries counts
    /// a pipeline can act on. This is the sentence a person needs, and mixing them
    /// would put prose where a parser is reading (rule 09 section 7).
    ///
    /// Every reason for every step, rather than the first problem found. A person
    /// fixing one blocker per run learns the next one only after rerunning, and the
    /// signature scenario carries a step that trips three at once.
    /// </remarks>
    public static void TimelineRefusals(INarrator narrator, IReadOnlyList<TimelineStep> timeline)
    {
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(timeline);

        if (timeline.Count == 0)
        {
            return;
        }

        int refused = timeline.Count(step => !step.IsCarriable);
        if (refused == 0)
        {
            return;
        }

        narrator.Say(NarratorLine.Of(
            ApplicationMessageKeys.TimelineStepsRefused, refused, timeline.Count));

        for (int i = 0; i < timeline.Count; i++)
        {
            TimelineStep step = timeline[i];

            // 🔴 THE NAME AS THE SCENARIO SPELLED IT, IN ITS SAFE FORM - S03. Until W15 it went
            // to the terminal raw, and a refused step is exactly where a name nobody checked
            // ends up: one carrying an escape sequence could rewrite the line refusing it.
            VerbatimDisplay.ThreeForms fault = VerbatimDisplay.Of(step.FaultName ?? "-");

            foreach (string reason in step.RefusalKeys)
            {
                // The step's own number, counted from one, because that is how a person
                // reads a list in a file. The fault name is quoted as the SCENARIO
                // spelled it - quoting anything else would send them hunting for a line
                // they never wrote.
                //
                // The two bounds ride along for the one message that names them. Passing
                // them to every refusal is cheaper than a second copy of FaultLimits in a
                // sentence, and string formatting ignores an argument nobody uses.
                narrator.Say(NarratorLine.Of(
                    reason,
                    i + 1,
                    fault.Source,
                    FaultLimits.SmallestLatencyDelayMs,
                    FaultLimits.LargestMeasuredLatencyDelayMs));
            }

            // Once per step rather than once per reason - the name is the same on each line.
            if (step.RefusalKeys.Count > 0 && VerbatimDisplay.LooksHostile(step.FaultName))
            {
                narrator.Say(NarratorLine.Of(
                    ApplicationMessageKeys.ScenarioValueLooksHostile, Timeline.ApplyField, fault.Revealed));
            }
        }
    }

    /// <summary>
    /// Names every rule the scenario tried to raise that this catalogue does not have, and
    /// every entry that is no rule name at all.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE NEAREST VALID NAME, NOT THE LIST OF NINE. A typo is the commonest cause,
    /// and handing somebody the whole vocabulary makes them do the comparing. Where no
    /// name is close enough the tool says so rather than offering a guess - a wrong hint
    /// sends a person looking for a slip they never made.
    ///
    /// 🔴 THE TYPED NAME GOES THROUGH VerbatimDisplay - S03. It is text from somebody else's
    /// file on its way to a terminal, and until W15 it went raw: a name carrying an escape
    /// sequence could recolour or rewrite the refusal it was quoted in. The safe form is
    /// what is quoted, and a name that carried something hostile is spelled out on a line
    /// of its own, the way DeviceRefusal does it. The nearest name comes from the
    /// catalogue and needs neither.
    /// </remarks>
    public static void RefusedAssertions(INarrator narrator, AssertionsReading assertions)
    {
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(assertions);

        foreach (int position in assertions.EntriesThatAreNotNames)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.AssertionEntryIsNotARuleName, position));
        }

        foreach (UnknownRuleName unknown in assertions.Unknown)
        {
            VerbatimDisplay.ThreeForms typed = VerbatimDisplay.Of(unknown.Typed);

            narrator.Say(unknown.Nearest is { } nearest
                ? NarratorLine.Of(ApplicationMessageKeys.UnknownRuleWithSuggestion, typed.Source, nearest)
                : NarratorLine.Of(ApplicationMessageKeys.UnknownRule, typed.Source));

            if (VerbatimDisplay.LooksHostile(unknown.Typed))
            {
                narrator.Say(NarratorLine.Of(
                    ApplicationMessageKeys.ScenarioValueLooksHostile, ScenarioSections.AssertionsField, typed.Revealed));
            }
        }
    }
}
