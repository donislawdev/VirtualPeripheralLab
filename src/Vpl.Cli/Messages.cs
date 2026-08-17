namespace Vpl.Cli;

/// <summary>
/// The single place where a translation key becomes text a person reads.
/// </summary>
/// <remarks>
/// User facing text is never a literal anywhere else. The core emits keys and
/// data, and only this class turns them into sentences, so there is exactly one
/// place to look when the wording is wrong and exactly one place to translate.
///
/// The command line is English only, so this file is currently the whole catalogue
/// rather than the English half of one. The full mechanism - translation files with
/// an identical set of keys, and a guard against literals - arrives with the first
/// interface screen, which is where a second language first exists.
/// </remarks>
internal static class Messages
{
    public const string ScenarioProvedNothing = "run.provedNothing";
    public const string ScenarioAccepted = "run.scenarioAccepted";
    public const string UsageMissingScenario = "usage.missingScenario";
    public const string ScenarioFileNotFound = "error.scenario.fileNotFound";
    public const string ScenarioNotParseable = "error.scenario.notParseable";
    public const string CommandFieldNotAllowed = "error.scenario.commandFieldNotAllowed";
    public const string UnresolvedIdentity = "error.target.unresolvedIdentity";
    public const string NotCreatedByThisRun = "error.target.notCreatedByThisRun";

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        [ScenarioProvedNothing] =
            "This run proved nothing. No fault was injected, so no rule could be judged.",
        [ScenarioAccepted] =
            "Scenario accepted.",
        [UsageMissingScenario] =
            "Usage: vpl run <scenario-file>",
        [ScenarioFileNotFound] =
            "Scenario file not found: {0}",
        [ScenarioNotParseable] =
            "Scenario file is not valid YAML: {0}",
        [CommandFieldNotAllowed] =
            "Field '{0}' is not allowed in a scenario. A scenario describes what to break, "
            + "never how to start a program. Remove the field.",
        [UnresolvedIdentity] =
            "The target could not be resolved, so it cannot be proven to belong to this run.",
        [NotCreatedByThisRun] =
            "The target is not a virtual device created by this run. Point at a device the tool created.",
    };

    /// <summary>
    /// Renders a key. An unknown key is reported as itself rather than silently
    /// swallowed, because a missing translation must be visible rather than blank.
    /// </summary>
    public static string Render(string key, params object[] arguments) =>
        English.TryGetValue(key, out string? text)
            ? (arguments.Length == 0 ? text : string.Format(null, text, arguments))
            : $"[{key}]";
}
