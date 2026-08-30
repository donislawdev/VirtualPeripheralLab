namespace Vpl.Core.Scenarios;

/// <summary>
/// Counts how many faults a scenario asks for, without interpreting any of them.
/// </summary>
/// <remarks>
/// The walking skeleton needs this number and nothing more. Saying "none of the
/// three requested faults was injected" requires knowing there were three, and
/// that is a different question from knowing what they are.
///
/// Deliberately not a scenario model. A model would have to decide what a fault
/// means, which belongs to the slice that can actually inject one. Counting is the
/// smallest honest thing that makes the run able to report its own emptiness.
///
/// 🔴 THIS AND Timeline MEASURE DIFFERENT THINGS, and collapsing them would lose a
/// measurement rather than remove a duplicate. This counts every "apply" ANYWHERE in
/// the document, including one sitting outside the timeline where the format has no
/// such field. Timeline reads only the timeline and judges each step against what the
/// executor can carry out.
///
/// The gap between the two numbers is itself information: more requests than steps
/// means the file asks for a fault somewhere the format does not put one, and a
/// reader that only walked the timeline would report that file as asking for nothing.
/// The project already keeps a pair like this on purpose - one guard reads usage, the
/// other reads declarations.
/// </remarks>
public static class RequestedFaults
{
    /// <summary>The field a scenario uses to ask for a fault.</summary>
    private const string ApplyField = "apply";

    public static int Count(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Walk(document);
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
                    if (string.Equals(field.Name, ApplyField, StringComparison.Ordinal))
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
