namespace Vpl.Core.Scenarios;

/// <summary>
/// A parsed scenario document, before anything interprets it.
/// </summary>
/// <remarks>
/// Deliberately knows nothing about the scenario format or about any parser
/// library. The shape guard has to inspect a document before the loader gives it
/// meaning, and a model tied to either side would move that inspection after the
/// point where it still helps.
///
/// The three kinds below are all there are. The constructor keeps it so: a fourth kind
/// declared somewhere else would be a value no reader of the format has a branch for.
/// </remarks>
public abstract record DocumentNode
{
    private protected DocumentNode()
    {
    }
}

/// <summary>A mapping of field names to values.</summary>
/// <remarks>
/// Fields are an ORDERED LIST and not a dictionary. Order is load bearing in three
/// separate places, and any one of them would be enough on its own:
///
///   - the shape guard reports the FIRST forbidden field in document order, so that
///     a person fixing a file is sent to the same place a compiler would send them,
///   - reading the device block takes the FIRST field of a given name,
///   - key order is part of the canonical form of a scenario, and the write path
///     replaces character ranges inside the original text rather than serializing
///     this model, because no measured library preserves comments on a round trip.
///
/// UNTIL 2026-08-23 THIS BLOCK GAVE A DIFFERENT REASON AND IT WAS THE WRONG ONE.
/// It said a dictionary would silently drop a duplicate key, leaving the guard to
/// inspect a document that is not the one on disk. Measured: the parser refuses a
/// document carrying a duplicate key outright, at every nesting level, so such a
/// document never reaches this model at all. The safety is real and it is delivered
/// upstream, by a refusal, not by the shape of this type - and a test in the storage
/// adapter's suite now pins that refusal so a replacement parser has to keep it.
///
/// One case where two fields CAN share a name is still open and is written down in
/// the project's observation register: a key that is not a scalar is given an empty
/// name by the reader, so two structurally different complex keys become two fields
/// called the same thing. The ordered list means that defect degrades into two
/// visible fields rather than one silently dropped, which is luck rather than
/// design, and it is not a reason to keep the list ordered.
/// </remarks>
public sealed record DocumentMap(IReadOnlyList<DocumentField> Fields) : DocumentNode
{
    public static DocumentMap Of(params DocumentField[] fields) => new(fields);

    /// <summary>The value of the first field with this name, or null when there is none.</summary>
    public DocumentNode? Find(string name) =>
        Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.Ordinal))?.Value;

    /// <summary>The text of the first field with this name, or null when it is absent or holds a list or a block.</summary>
    public string? Scalar(string name) => (Find(name) as DocumentScalar)?.Value;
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
