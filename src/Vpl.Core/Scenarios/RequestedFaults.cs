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

        if (document is not DocumentMap map)
        {
            return Walk(document);
        }

        int found = 0;
        bool timelineSkipped = false;

        foreach (DocumentField field in map.Fields)
        {
            if (!timelineSkipped
                && string.Equals(field.Name, Timeline.TimelineField, StringComparison.Ordinal)
                && field.Value is DocumentSequence)
            {
                timelineSkipped = true;
                continue;
            }

            if (string.Equals(field.Name, Timeline.ApplyField, StringComparison.Ordinal))
            {
                found++;
            }

            found += Walk(field.Value);
        }

        return found;
    }

    private static int Walk(DocumentNode node)
    {
        switch (node)
        {
            case DocumentMap map:
            {
                int found = 0;
                foreach (DocumentField field in map.Fields)
                {
                    if (string.Equals(field.Name, Timeline.ApplyField, StringComparison.Ordinal))
                    {
                        found++;
                    }

                    found += Walk(field.Value);
                }

                return found;
            }

            case DocumentSequence sequence:
            {
                int found = 0;
                foreach (DocumentNode item in sequence.Items)
                {
                    found += Walk(item);
                }

                return found;
            }

            default:
                return 0;
        }
    }
}
