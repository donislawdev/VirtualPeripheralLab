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
    /// <summary>Parses scenario text. Returns null when the text is not valid YAML.</summary>
    public static DocumentNode? TryRead(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var stream = new YamlStream();
        try
        {
            using var reader = new StringReader(text);
            stream.Load(reader);
        }
        catch (YamlDotNet.Core.YamlException)
        {
            // Malformed input is an answer, not a crash. The caller turns it into an
            // exit code, because a code chosen here would be a code chosen far from
            // where the caller knows what it was doing.
            return null;
        }

        if (stream.Documents.Count == 0)
        {
            return new DocumentMap([]);
        }

        return Convert(stream.Documents[0].RootNode);
    }

    private static DocumentNode Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode mapping:
            {
                // Built as an ordered list rather than a dictionary. A dictionary would
                // drop a duplicate key, and the guard downstream would then inspect a
                // document that is not the one on disk.
                var fields = new List<DocumentField>(mapping.Children.Count);
                foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping.Children)
                {
                    string name = pair.Key is YamlScalarNode key ? key.Value ?? string.Empty : string.Empty;
                    fields.Add(new DocumentField(name, Convert(pair.Value)));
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
