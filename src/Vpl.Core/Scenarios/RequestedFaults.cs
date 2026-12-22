namespace Vpl.Core.Scenarios;

/// <summary>
/// Counts how many faults a scenario asks for, without interpreting any of them.
/// </summary>
/// <remarks>
/// 🔴 EVERY TIMELINE STEP ONCE, PLUS EVERY "apply" OUTSIDE THE TIMELINE - ADR-59. Until W14 this
/// counted every "apply" anywhere in the document, so a step written without one asked for
/// nothing and a stray "apply" asked for a fault, while the comment here said the difference
/// between the two counts was information - and nothing ever read it. Now the timeline's own
/// reading decides what a step is, and only what that reading never looks at is walked here.
///
/// A step the reader refused is still a request: the file asked for it, the run cannot do it,
/// and code 12 is the honest answer. An "apply" outside the timeline is a field the format does
/// not have, so section 3b lets the reader ignore it - but a run that would then claim it
/// injected everything asked of it would be keeping quiet about it, so it stays a request that
/// cannot be met, and the run names it.
/// </remarks>
public static class RequestedFaults
{
    /// <summary>How many faults the scenario asks for: its timeline steps and every stray "apply".</summary>
    /// <param name="document">The scenario as read.</param>
    /// <param name="timeline">The steps <see cref="Timeline.Read"/> found in that document.</param>
    public static int Count(DocumentNode document, IReadOnlyList<TimelineStep> timeline)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        return timeline.Count + OutsideTimeline(document);
    }

    /// <summary>How many "apply" fields sit where the timeline reader never looks.</summary>
    /// <remarks>
    /// Skips exactly the field <see cref="Timeline.Read"/> reads - the first top level
    /// "timeline" whose value is a list - and nothing else. A timeline written as a map is not
    /// read as one, so an "apply" inside it is counted here rather than lost between the two.
    /// Since ADR-60 such a timeline never arrives from a file - the loader refuses it - and the
    /// count stays honest for a document handed over any other way.
    /// </remarks>
    public static int OutsideTimeline(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        DocumentNode? steps = (document as DocumentMap)?.Find(Timeline.TimelineField) as DocumentSequence;

        return Walk(document, steps);
    }

    /// <summary>The "apply" fields in a node and under it, leaving out the list the timeline reader read.</summary>
    private static int Walk(DocumentNode node, DocumentNode? steps) => node switch
    {
        _ when ReferenceEquals(node, steps) => 0,
        DocumentMap map => map.Fields.Sum(field => (IsApply(field) ? 1 : 0) + Walk(field.Value, steps)),
        DocumentSequence sequence => sequence.Items.Sum(item => Walk(item, steps)),
        _ => 0,
    };

    private static bool IsApply(DocumentField field) =>
        string.Equals(field.Name, Timeline.ApplyField, StringComparison.Ordinal);
}
