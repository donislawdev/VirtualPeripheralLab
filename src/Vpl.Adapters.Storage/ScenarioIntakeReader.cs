using Vpl.Core.Scenarios;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Vpl.Adapters.Storage;

/// <summary>
/// Measures a scenario file on the parser's event stream, without building anything.
/// </summary>
/// <remarks>
/// The half of scenarioIntake that has to know which library parses. It reports
/// facts and never a verdict - the limits are part of a public contract and the
/// core owns them.
///
/// WHY EVENTS AND NOT A DOCUMENT, measured 2026-08-23 rather than assumed. The
/// representation model expands an alias into a subtree, so a file of 224 characters
/// built 116 505 nodes. The event stream does not: the same file is 62 events, and
/// an alias is one of them. Walking events is also iterative, so a file nested
/// 100 000 deep is counted rather than overflowing a stack.
///
/// THE WALK STOPS AT THE FIRST DEPTH IT MUST NOT EXCEED and that is the point of it,
/// not a shortcut. Measured on the same file nested 100 000 deep: 21 772 ms walked to
/// the end, 12 ms stopped at 33. The cost is constant rather than proportional,
/// because the parser does not pay for depth before it is asked for the events.
/// </remarks>
public static class ScenarioIntakeReader
{
    /// <summary>Walks the events of a scenario text and reports what it saw.</summary>
    /// <param name="text">The scenario text. Already inside the size limit.</param>
    /// <param name="sizeBytes">The size of the file this text came from.</param>
    /// <remarks>
    /// The size is passed in rather than taken from the text, and the difference is
    /// not pedantry: the limit is on the FILE, checked before it is read into memory,
    /// because reading a hostile file to measure it is the thing being avoided. A
    /// length taken from the string would be measuring a decision already made.
    /// </remarks>
    public static ScenarioIntakeFacts Measure(string text, long sizeBytes)
    {
        ArgumentNullException.ThrowIfNull(text);

        var parser = new Parser(new StringReader(text));
        int depth = 0, maxDepth = 0, anchors = 0, aliases = 0, typeTags = 0;
        bool cutShort = false;

        try
        {
            while (parser.MoveNext())
            {
                switch (parser.Current)
                {
                    case MappingStart or SequenceStart:
                        depth++;
                        maxDepth = Math.Max(maxDepth, depth);
                        break;

                    case MappingEnd or SequenceEnd:
                        depth--;
                        break;
                }

                switch (parser.Current)
                {
                    case AnchorAlias:
                        aliases++;
                        break;

                    // Every node event carries both, and an ordinary scalar carries
                    // neither - an implicit tag comes through empty, so this does not
                    // fire on plain YAML. Measured against a real scenario: zero
                    // anchors, zero tags.
                    case NodeEvent node:
                        if (!node.Anchor.IsEmpty)
                        {
                            anchors++;
                        }

                        if (!node.Tag.IsEmpty)
                        {
                            typeTags++;
                        }

                        break;
                }

                if (depth > ScenarioIntake.MaxDepth)
                {
                    cutShort = true;
                    break;
                }
            }
        }
        catch (YamlException)
        {
            // Not an answer here. The text is unparseable, the reader says so a moment
            // later with a line and a column, and this walk has no better sentence to
            // offer. What it must not do is report totals it never finished counting.
            cutShort = true;
        }

        return new ScenarioIntakeFacts
        {
            SizeBytes = sizeBytes,
            MaxDepth = maxDepth,
            Anchors = anchors,
            Aliases = aliases,
            TypeTags = typeTags,
            WalkWasCutShort = cutShort,
        };
    }
}
