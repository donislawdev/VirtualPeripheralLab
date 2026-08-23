using Vpl.Core.Scenarios;
using YamlDotNet.RepresentationModel;

namespace Vpl.Adapters.Storage;

/// <summary>
/// Turns scenario text into the neutral document the core inspects.
/// </summary>
/// <remarks>
/// Reading only. Writing a scenario is a different mechanism on purpose: it
/// replaces character ranges inside the original text instead of serializing a
/// model, because no measured library preserves comments and blank lines on a
/// round trip. A serializer let into the write path produces a diff covering the
/// whole file on the first save from the interface, and scenarios live in other
/// people's repositories.
///
/// The document model is the parser's only export. Nothing above this class knows
/// which library parsed the text, which is what keeps the choice replaceable.
/// </remarks>
public static class YamlScenarioReader
{
    /// <summary>Parses scenario text. Returns null when the text cannot be read.</summary>
    public static DocumentNode? TryRead(string text) => TryRead(text, out _);

    /// <summary>Parses scenario text and says where it stopped when it could not.</summary>
    /// <param name="text">The scenario text.</param>
    /// <param name="problem">Null when a document came back, otherwise where and why.</param>
    public static DocumentNode? TryRead(string text, out ScenarioReadProblem? problem)
    {
        ArgumentNullException.ThrowIfNull(text);

        problem = null;
        var stream = new YamlStream();
        try
        {
            using var reader = new StringReader(text);
            stream.Load(reader);
        }
        catch (YamlDotNet.Core.YamlException failure)
        {
            // Malformed input is an answer, not a crash. The caller turns it into an
            // exit code, because a code chosen here would be a code chosen far from
            // where the caller knows what it was doing. What it does carry back is the
            // POSITION, which the parser has known all along and this reader used to
            // throw away - the format contract promised a message naming the line from
            // the day it was written.
            problem = new ScenarioReadProblem
            {
                Kind = ScenarioReadProblemKind.Malformed,
                Line = failure.Start.Line,
                Column = failure.Start.Column,
            };

            return null;
        }

        if (stream.Documents.Count == 0)
        {
            return new DocumentMap([]);
        }

        try
        {
            return Convert(stream.Documents[0].RootNode);
        }
        catch (UnsupportedKeyException unsupported)
        {
            problem = new ScenarioReadProblem
            {
                Kind = ScenarioReadProblemKind.UnsupportedKey,
                Line = unsupported.Line,
                Column = unsupported.Column,
            };
        }

        // Outside the catch rather than inside it, so that the two ways this method
        // gives up do not read as the same line of code twice.
        return null;
    }

    /// <summary>A key this reader cannot represent, thrown out of the recursive walk.</summary>
    /// <remarks>
    /// Private and never seen outside this file. An exception rather than a result
    /// type because Convert recurses and threading a failure back through every frame
    /// would be a larger change than the thing being fixed - and the walk is bounded
    /// by the intake depth limit, so the throw cannot happen deep.
    /// </remarks>
    private sealed class UnsupportedKeyException(long line, long column) : Exception("A scenario key must be a scalar.")
    {
        public long Line { get; } = line;

        public long Column { get; } = column;
    }

    private static DocumentNode Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode mapping:
            {
                // Built as an ordered list rather than a dictionary, because order is
                // load bearing downstream - the reasons are on DocumentMap itself, and
                // duplicate keys are NOT among them. A document carrying one is refused
                // by the parser before this method runs, measured at every nesting level
                // and held by a test in this project's suite.
                //
                // A key that is not a scalar is REFUSED rather than renamed. Until
                // 2026-08-23 it was given the empty name, so two structurally different
                // complex keys arrived as two fields called the same thing - a document
                // unfaithful to the file, produced silently, by the one class whose job
                // is not to produce one. The scenario format has no complex keys, so
                // refusing costs nothing anybody writes on purpose.
                var fields = new List<DocumentField>(mapping.Children.Count);
                foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping.Children)
                {
                    if (pair.Key is not YamlScalarNode key)
                    {
                        throw new UnsupportedKeyException(pair.Key.Start.Line, pair.Key.Start.Column);
                    }

                    fields.Add(new DocumentField(key.Value ?? string.Empty, Convert(pair.Value)));
                }

                return new DocumentMap(fields);
            }

            case YamlSequenceNode sequence:
            {
                var items = new List<DocumentNode>(sequence.Children.Count);
                foreach (YamlNode child in sequence.Children)
                {
                    items.Add(Convert(child));
                }

                return new DocumentSequence(items);
            }

            case YamlScalarNode scalar:
                return new DocumentScalar(scalar.Value);

            default:
                return new DocumentScalar(null);
        }
    }
}
