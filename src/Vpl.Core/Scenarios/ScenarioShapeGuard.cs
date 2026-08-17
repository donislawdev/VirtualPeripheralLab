namespace Vpl.Core.Scenarios;

/// <summary>
/// Refuses a scenario whose SHAPE carries a way to start a process.
/// </summary>
/// <remarks>
/// This guard has to exist together with the format rather than after it. Without
/// it the decision that a scenario cannot start anything is only a sentence in a
/// document, and the library of scenarios is meant to grow from files written by
/// people nobody knows.
///
/// The walk is recursive. A check that only looked at the top level would be
/// bypassed by nesting the field one line deeper, which is not a clever attack but
/// the ordinary shape of the format.
///
/// SCENARIOS ONLY. A repro file legitimately carries a way to start the
/// application, because its whole promise is that a developer replays the failure
/// with one command. Applying this guard to a repro file would refuse a valid
/// document, and reusing the repro rules for a scenario would let a command
/// through. The two formats look similar, which is precisely why the decision
/// behind them warns that this is the point that erodes most easily: they have two
/// different trust models, and a repro file never enters the scenario library.
/// </remarks>
public static class ScenarioShapeGuard
{
    /// <summary>Inspects a parsed document before anything gives it meaning.</summary>
    public static ScenarioShapeDecision Inspect(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        string? offendingField = FindForbiddenField(document);

        return offendingField is null
            ? ScenarioShapeDecision.Accept()
            : ScenarioShapeDecision.Refuse(offendingField);
    }

    private static string? FindForbiddenField(DocumentNode node)
    {
        switch (node)
        {
            case DocumentMap map:
                foreach (DocumentField field in map.Fields)
                {
                    if (ForbiddenFields.Contains(field.Name))
                    {
                        return field.Name;
                    }

                    string? nested = FindForbiddenField(field.Value);
                    if (nested is not null)
                    {
                        return nested;
                    }
                }

                return null;

            case DocumentSequence sequence:
                foreach (DocumentNode item in sequence.Items)
                {
                    string? nested = FindForbiddenField(item);
                    if (nested is not null)
                    {
                        return nested;
                    }
                }

                return null;

            default:
                // A scalar carries a value, not a field name. The format has no field
                // that takes a command as its value, so there is nothing here to
                // inspect. If such a field is ever added, this branch is where the
                // omission will bite.
                return null;
        }
    }
}

/// <summary>The answer to "may this document be loaded at all".</summary>
public sealed record ScenarioShapeDecision
{
    private ScenarioShapeDecision(bool isAccepted, string? messageKey, string? offendingField, ExitCode exitCode)
    {
        IsAccepted = isAccepted;
        MessageKey = messageKey;
        OffendingField = offendingField;
        ExitCode = exitCode;
    }

    public bool IsAccepted { get; }

    /// <summary>Translation key, never the sentence itself.</summary>
    public string? MessageKey { get; }

    /// <summary>
    /// The field that caused the refusal, carried as DATA next to the key rather
    /// than baked into a sentence. A message has to say what is wrong and what to
    /// do about it, and it cannot do that without naming the field - but the text
    /// itself belongs to the translation, not to the core.
    /// </summary>
    public string? OffendingField { get; }

    public ExitCode ExitCode { get; }

    public static ScenarioShapeDecision Accept() =>
        new(isAccepted: true, messageKey: null, offendingField: null, ExitCode.Ok);

    public static ScenarioShapeDecision Refuse(string offendingField) =>
        new(isAccepted: false,
            ScenarioShapeRefusalKeys.CommandFieldNotAllowed,
            offendingField,
            // The repair is "fix the file", which is what this code means. No new
            // code is invented here: the table is frozen and adding one after
            // release breaks somebody else's pipeline.
            ExitCode.Config);
}

/// <summary>Translation keys used when a scenario shape is refused.</summary>
public static class ScenarioShapeRefusalKeys
{
    public const string CommandFieldNotAllowed = "error.scenario.commandFieldNotAllowed";
}
