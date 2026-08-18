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
/// pipeline can consume one without the other. Help is the one deliberate exception
/// and not a hole in the rule: it is the requested result of a successful run, so it
/// is data on standard output rather than a note about a run that went wrong.
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        // Checked before anything else. Asking for help is a success, so it must not
        // fall through into the branch that reports a badly written invocation.
        if (IsHelpRequest(args))
        {
            Help.WriteTo(Console.Out);
            return (int)ExitCode.Ok;
        }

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
    /// The three ways a person asks for help: either flag, or the tool with nothing
    /// after it. All three are the documented set, and none of them is an error.
    /// </summary>
    private static bool IsHelpRequest(string[] args) =>
        args.Length == 0
        || string.Equals(args[0], "-h", StringComparison.Ordinal)
        || string.Equals(args[0], "--help", StringComparison.Ordinal);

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
