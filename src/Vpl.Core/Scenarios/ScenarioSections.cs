namespace Vpl.Core.Scenarios;

/// <summary>
/// Says which top level sections of a scenario are written as a node kind this version
/// does not read.
/// </summary>
/// <remarks>
/// 🔴 ADR-60, THE FILE HALF OF IT. A section written as the wrong node kind used to be
/// read as absent, and absence means something in this format: no assertions raises
/// nothing, no timeline asks for no fault. So `assertions: data-integrity` ran green with
/// no assertion at all and `timeline: {}` ran with no fault, and neither said a word.
///
/// SECTIONS ONLY, NEVER THE FIELDS INSIDE THEM. Which fields a section has is known to the
/// reader of that section and to nobody else, and a second list of them here would part
/// company with the first at the first new field. Each reader checks its own fields.
///
/// ⚠️ CALLED BY THE SCENARIO LOADER, after the schema version and before meta, so that
/// every surface asks it and a file from a newer contract is never judged by these rules.
/// A reader handed a document some other way still reads a section of the wrong kind as
/// absent - that is what a reader does with something it cannot read, and the loader is
/// where the refusal belongs.
///
/// An EMPTY section - the key with nothing after it - is refused as well. It arrives as an
/// empty single value rather than as an empty list, and whoever wrote the key meant to put
/// something under it, which is why an empty `modifiers:` is refused too (ADR-45). An
/// empty list written as [] is a list, and stays allowed.
/// </remarks>
public static class ScenarioSections
{
    /// <summary>The section that raises verdict rules to assertions.</summary>
    /// <remarks>
    /// Named here rather than beside its reader, because that reader lives one namespace
    /// up and this is the place both of them can see without the scenario namespace
    /// learning about verdicts. Public, like MetaSection.Field: a surface quotes it when it
    /// spells out a refused value.
    /// </remarks>
    public const string AssertionsField = "assertions";

    /// <summary>Every section of the wrong node kind, in document order.</summary>
    /// <remarks>
    /// Every one at once rather than the first - format section 12. A file with two such
    /// sections would otherwise take two runs to learn what one run already knew.
    /// </remarks>
    public static IReadOnlyList<string> RefusalsFor(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // A root that is not a block carries no sections at all, and the version check
        // that runs first already refuses such a document. Nothing to add to it here.
        if (document is not DocumentMap root)
        {
            return [];
        }

        var refusals = new List<string>();

        foreach (DocumentField field in root.Fields)
        {
            string? refusal = field.Name switch
            {
                MetaSection.Field when field.Value is not DocumentMap =>
                    SectionRefusalKeys.MetaIsNotABlock,
                DeviceSection.Field when field.Value is not DocumentMap =>
                    SectionRefusalKeys.DeviceIsNotABlock,
                Timeline.TimelineField when field.Value is not DocumentSequence =>
                    SectionRefusalKeys.TimelineIsNotAList,
                AssertionsField when field.Value is not DocumentSequence =>
                    SectionRefusalKeys.AssertionsIsNotAList,
                _ => null,
            };

            if (refusal is not null)
            {
                refusals.Add(refusal);
            }
        }

        return refusals;
    }
}

/// <summary>Why a top level section was refused. Keys, never sentences.</summary>
public static class SectionRefusalKeys
{
    /// <summary>`meta` is there and is not a block of fields.</summary>
    public const string MetaIsNotABlock = "error.scenario.metaIsNotABlock";

    /// <summary>`device` is there and is not a block of fields.</summary>
    public const string DeviceIsNotABlock = "error.scenario.deviceIsNotABlock";

    /// <summary>`timeline` is there and is not a list of steps.</summary>
    public const string TimelineIsNotAList = "error.scenario.timelineIsNotAList";

    /// <summary>`assertions` is there and is not a list of rule names.</summary>
    public const string AssertionsIsNotAList = "error.scenario.assertionsIsNotAList";
}
