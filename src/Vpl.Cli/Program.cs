using Vpl.Adapters.Storage;
using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Cli;

/// <summary>
/// The walking skeleton: a complete path from a scenario file to an exit code.
/// </summary>
/// <remarks>
/// Not a layer but a whole path. Every element that is not built yet returns an
/// official "I do not know" using the same vocabulary the finished product will use
/// for real uncertainty, rather than a placeholder that quietly looks like success.
///
/// Because of that the system never passes through a period in which it appears
/// ready while pretending to have checked something.
///
/// Channels are separated and that separation is contract. Machine readable data
/// goes to standard output, everything a person reads goes to standard error, so a
/// pipeline can consume one without the other.
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 2 || !string.Equals(args[0], "run", StringComparison.Ordinal))
        {
            Console.Error.WriteLine(Messages.Render(Messages.UsageMissingScenario));
            return (int)ExitCode.Usage;
        }

        string path = args[1];

        if (!File.Exists(path))
        {
            Console.Error.WriteLine(Messages.Render(Messages.ScenarioFileNotFound, path));
            return (int)ExitCode.Config;
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return (int)ExitCode.Io;
        }
        catch (UnauthorizedAccessException)
        {
            return (int)ExitCode.Io;
        }

        DocumentNode? document = YamlScenarioReader.TryRead(text);
        if (document is null)
        {
            Console.Error.WriteLine(Messages.Render(Messages.ScenarioNotParseable, path));
            return (int)ExitCode.Config;
        }

        // The shape guard runs before anything gives the document meaning. A scenario
        // may describe what to break and never how to start a program.
        ScenarioShapeDecision shape = ScenarioShapeGuard.Inspect(document);
        if (!shape.IsAccepted)
        {
            Console.Error.WriteLine(
                Messages.Render(Messages.CommandFieldNotAllowed, shape.OffendingField ?? string.Empty));
            return (int)shape.ExitCode;
        }

        Console.Error.WriteLine(Messages.Render(Messages.ScenarioAccepted));

        // Nothing that injects a fault exists yet, and nothing that judges a rule
        // exists yet. Both say so in the product's own words rather than by returning
        // an empty result that reads like success.
        var outcome = new RunOutcome
        {
            FaultsRequested = RequestedFaults.Count(document),
            FaultsInjected = 0,
            AssertionsFailed = 0,
            RulesBlocked = VerdictRuleCount,
            RulesPassed = 0,
        };

        ExitCode code = ExitCodePrecedence.Resolve(outcome);

        // The single sentence names every category of incomplete success, not only the
        // one the exit code carries. A sentence listing just the loudest category is
        // true and still leaves a false impression of how much was examined.
        Console.Error.WriteLine(Messages.Render(Messages.ScenarioProvedNothing));

        WriteMachineReport(outcome, code);

        return (int)code;
    }

    /// <summary>
    /// Rules in the verdict catalogue. Every one of them is unjudgeable while nothing
    /// collects evidence, and reporting them as blocked is what stops an empty run
    /// from looking like a clean one.
    /// </summary>
    private const int VerdictRuleCount = 9;

    private static void WriteMachineReport(RunOutcome outcome, ExitCode code)
    {
        // Hand written rather than serialized. The report format is a public contract
        // with its own schema version, and it does not exist yet - inventing one here
        // as a side effect of the skeleton would freeze a shape nobody designed.
        Console.Out.WriteLine("{");
        Console.Out.WriteLine($"  \"exitCode\": {(int)code},");
        Console.Out.WriteLine($"  \"faultsRequested\": {outcome.FaultsRequested},");
        Console.Out.WriteLine($"  \"faultsInjected\": {outcome.FaultsInjected},");
        Console.Out.WriteLine($"  \"rulesPassed\": {outcome.RulesPassed},");
        Console.Out.WriteLine($"  \"assertionsFailed\": {outcome.AssertionsFailed},");
        Console.Out.WriteLine($"  \"rulesBlocked\": {outcome.RulesBlocked},");
        Console.Out.WriteLine($"  \"anythingUnexamined\": {outcome.AnythingUnexamined.ToString().ToLowerInvariant()}");
        Console.Out.WriteLine("}");
    }
}
