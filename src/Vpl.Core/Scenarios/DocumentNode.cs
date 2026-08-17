namespace Vpl.Core.Scenarios;

/// <summary>
/// A parsed scenario document, before anything interprets it.
/// </summary>
/// <remarks>
/// Deliberately knows nothing about the scenario format or about any parser
/// library. The shape guard has to inspect a document before the loader gives it
/// meaning, and a model tied to either side would move that inspection after the
/// point where it still helps.
/// </remarks>
public abstract record DocumentNode;

/// <summary>A mapping of field names to values.</summary>
/// <remarks>
/// Fields are an ORDERED LIST and not a dictionary, and that is a safety property
/// rather than a style choice. A dictionary silently drops a duplicate key, so a
/// document carrying a field twice would arrive with one of them already gone -
/// and the guard would inspect a document that is not the one on disk.
/// </remarks>
public sealed record DocumentMap(IReadOnlyList<DocumentField> Fields) : DocumentNode
{
    public static DocumentMap Of(params DocumentField[] fields) => new(fields);
}

/// <summary>A list of values.</summary>
public sealed record DocumentSequence(IReadOnlyList<DocumentNode> Items) : DocumentNode
{
    public static DocumentSequence Of(params DocumentNode[] items) => new(items);
}

/// <summary>A single value.</summary>
public sealed record DocumentScalar(string? Value) : DocumentNode;

/// <summary>One name and value pair inside a mapping.</summary>
public sealed record DocumentField(string Name, DocumentNode Value)
{
    public static DocumentField Of(string name, string? value) => new(name, new DocumentScalar(value));
}
