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
        string? mountPath = null;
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
                case ProfileFields.MountPath:
                    mountPath ??= (field.Value as DocumentScalar)?.Value;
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
            MountPath = mountPath,
        };
    }

    /// <summary>
    /// The first field this reader reads that is written as a node kind it does not read,
    /// or null when there is none.
    /// </summary>
    /// <remarks>
    /// 🔴 ADR-60, AND ON THIS FILE THE SILENCE STARTED A PROGRAM. From reads a field of the
    /// wrong kind as absent, which is the right thing for a reader to do with something it
    /// cannot read and the wrong thing for a run to act on: `workingDirectory: [C:\x]`
    /// started the program in the default directory, `arguments: {a: b}` started it with
    /// none, and an argument written as a list dropped out of the command line - each time
    /// with the command shown for consent being one the profile did not describe.
    ///
    /// ⚠️ A SEPARATE QUESTION RATHER THAN A FLAG ON THE PROFILE, because a profile is what
    /// gets started and this is why one must not be. The caller asks it first and starts
    /// nothing when it answers.
    ///
    /// Asked in document order, so the person is sent to the first such line. A single
    /// value for `arguments` is NOT on the list - it is one argument, by design, below.
    /// </remarks>
    public static string? FieldOfTheWrongNodeKind(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap map)
        {
            return null;
        }

        foreach (DocumentField field in map.Fields)
        {
            bool wrongKind = field.Name switch
            {
                ProfileFields.Executable or ProfileFields.WorkingDirectory or ProfileFields.MountPath =>
                    field.Value is not DocumentScalar,
                ProfileFields.Arguments => field.Value switch
                {
                    DocumentScalar => false,
                    DocumentSequence sequence => sequence.Items.Any(item => item is not DocumentScalar),
                    _ => true,
                },
                _ => false,
            };

            if (wrongKind)
            {
                return field.Name;
            }
        }

        return null;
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
