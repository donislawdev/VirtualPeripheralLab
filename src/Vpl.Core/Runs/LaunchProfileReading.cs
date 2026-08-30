using Vpl.Core.Scenarios;

namespace Vpl.Core.Runs;

/// <summary>
/// Turns a read document into a launch profile.
/// </summary>
/// <remarks>
/// 🔴 IN THE CORE, TAKING A DOCUMENT RATHER THAN A PATH, and that shape is the whole
/// safety argument. Reading bytes off a disk belongs to an adapter. Deciding what the
/// fields mean is a domain question, and keeping it here means the decision can be
/// exercised without a file - including the shapes nobody would create by hand.
///
/// ⚠️ IT DOES NOT KNOW WHERE THE DOCUMENT CAME FROM, and must not learn. A profile and
/// a scenario are both YAML documents; what separates them is which artifact the user
/// pointed at, and that is settled before anything reaches here (ADR-31). A reader that
/// tried to tell them apart by content would be guessing at intent from data.
///
/// UNKNOWN FIELDS ARE IGNORED, the same way a scenario ignores them. A consumer that
/// refuses the first field it has not seen breaks every future extension of the format,
/// and this file has the same forward compatibility obligation as the other one.
/// </remarks>
public static class LaunchProfileReading
{
    /// <summary>Reads a profile out of a document, taking only the fields it knows.</summary>
    public static LaunchProfile From(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap map)
        {
            // A profile that is not a mapping carries nothing usable. Returned empty
            // rather than refused here, so that the caller reports "this profile can
            // start nothing" with the same sentence it uses for an empty one.
            return new LaunchProfile();
        }

        string? executable = null;
        string? workingDirectory = null;
        IReadOnlyList<string> arguments = [];

        foreach (DocumentField field in map.Fields)
        {
            switch (field.Name)
            {
                case ProfileFields.Executable:
                    executable ??= (field.Value as DocumentScalar)?.Value;
                    break;
                case ProfileFields.WorkingDirectory:
                    workingDirectory ??= (field.Value as DocumentScalar)?.Value;
                    break;
                case ProfileFields.Arguments:
                    arguments = ArgumentsFrom(field.Value);
                    break;
            }
        }

        return new LaunchProfile
        {
            Executable = executable,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
        };
    }

    /// <summary>Arguments as a sequence, in the order they were written.</summary>
    /// <remarks>
    /// 🔴 A SEQUENCE, NEVER ONE STRING TO BE SPLIT. Splitting a line on spaces is where
    /// quoting bugs become argument injection: a value containing a space would silently
    /// become two arguments, and one containing a quote would become something nobody
    /// wrote. The format asks for a list so that the boundaries are the author's rather
    /// than a parser's guess.
    ///
    /// A single scalar is therefore taken as ONE argument, not split. That reads as
    /// surprising for about a second and is the safe reading: whoever wrote a bare
    /// string meant one thing, and the display shows them exactly what will happen.
    /// </remarks>
    private static IReadOnlyList<string> ArgumentsFrom(DocumentNode node)
    {
        if (node is DocumentScalar { Value: { } single })
        {
            return [single];
        }

        if (node is not DocumentSequence sequence)
        {
            return [];
        }

        var read = new List<string>(sequence.Items.Count);

        foreach (DocumentNode item in sequence.Items)
        {
            // A nested structure is not an argument. Skipped rather than flattened,
            // because flattening would invent an argument the author never wrote.
            if (item is DocumentScalar { Value: { } value })
            {
                read.Add(value);
            }
        }

        return read;
    }
}
