using System.Runtime.InteropServices;
using Vpl.Cli.Terminal;
using Vpl.Core;
using Vpl.Core.Runs;

namespace Vpl.Cli;

/// <summary>
/// The entry point: reads the command line, answers signals and failures, and hands the
/// command to the class that runs it.
/// </summary>
/// <remarks>
/// 🔴 ONLY THE ENTRY POINT SINCE A4a (architecture 1d). Until 2026-11-16 this file was 3327
/// lines - two use cases, a narrator, a consent screen, a scenario reader and three report
/// writers beside the entry point. Each of those has its own place now: the use cases in
/// Vpl.Application, the reports in Vpl.Adapters.Storage, the terminal's narrator and prompt in
/// Terminal/, the commands in Commands/.
///
/// Channels are separated and that separation is contract. Machine readable data
/// goes to standard output, everything a person reads goes to standard error, so a
/// pipeline can consume one without the other. Help is the one deliberate exception
/// and not a hole in the rule: it is the requested result of a successful run, so it
/// is data on standard output rather than a note about a run that went wrong.
/// </remarks>
internal static class Program
{
    /// <summary>The one request to end this run from outside - ADR-57.</summary>
    /// <remarks>
    /// Shared by the signal handlers, which write it on a thread of the system's choosing,
    /// and by the use cases, which move it through the phases of their device. The decision
    /// about what each phase does lives in the type, not here.
    /// </remarks>
    internal static readonly RunInterruption Interruption = new();

    /// <summary>The signal registrations, kept for the life of the process.</summary>
    /// <remarks>
    /// Held in a field because a registration that is collected is withdrawn - its
    /// finalizer unregisters it - and the process would go back to dying on Ctrl+C at
    /// whatever moment the collector chose.
    /// </remarks>
    private static readonly List<PosixSignalRegistration> SignalRegistrations = [];

    private static int Main(string[] args)
    {
        // 🔴 WIRED BEFORE ANYTHING ELSE - W11. Until 2026-10-26 nothing here caught an
        // exception or answered a signal, and a probe measured the cost: Ctrl+C ended the
        // process with 0xC000013A and no cleanup, an exception on a thread other than this
        // one ran no `finally` anywhere, and an exception on this one ran only Dispose,
        // which stops our server and leaves the session alive. Every one of those left a
        // phantom disk once a device existed.
        ListenForInterruptions();
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
            EndAfterAFailureElsewhere(failure.ExceptionObject as Exception);

        try
        {
            ConsoleLetters.ShowEveryLetter();
            return RunCommand(args);
        }
#pragma warning disable CA1031 // everything: the last boundary of the program, where the unexpected becomes exit code 1
        catch (Exception failure)
#pragma warning restore CA1031
        {
            // 🔴 REACHED ONLY AFTER EVERY `finally` BELOW HAS RUN, which is the point. A
            // command holding a device releases it on the way out, so by the time this
            // speaks the device is gone or named as left behind. The catch is everything
            // because anything that reaches it was not expected - 1 RUNTIME, which D22
            // declared and nothing returned until now.
            return ReportUnexpectedFailure(failure);
        }
    }

    /// <summary>Reads the command line and runs the command it names.</summary>
    private static int RunCommand(string[] args)
    {
        // Checked before anything else. Asking for help is a success, so it must not
        // fall through into the branch that reports a badly written invocation.
        if (IsHelpRequest(args))
        {
            Help.WriteTo(Console.Out);
            return (int)ExitCode.Ok;
        }

        // Dispatch reads the catalogue rather than a chain of branches, and that is
        // the whole point rather than a tidy up. Help renders the same array, so the
        // two cannot advertise different sets of commands - which they did, measured.
        CommandEntry? command = CommandCatalogue.Match(args);

        if (command is null)
        {
            // The list comes from the catalogue rather than the message. Until
            // 2026-08-22 this answered every unknown command with the usage line of
            // ONE command, so "vpl device" was told about "vpl run".
            Console.Error.WriteLine(
                Messages.Render(Messages.UsageUnknownCommand, CommandCatalogue.KnownCommands()));
            return (int)ExitCode.Usage;
        }

        string[] remaining = args[command.Words.Length..];

        // 🔴 PARSED HERE FOR EVERY COMMAND, not inside the one command that has options.
        // Until 2026-09-03 the two device commands read their argument out of position
        // zero and never looked at the rest of the line, so an option meant for run was
        // accepted and dropped without a word. Doing this once, before dispatch, is what
        // makes "this command knows no options" a real answer rather than an absence.
        CommandOptions options = CommandOptions.From(
            remaining, command.AcceptedOptions, command.MaximumArguments);

        if (options.MalformedOptionMessageKey is { } malformed)
        {
            Console.Error.WriteLine(options.MalformedOptionArgument is { } detail
                ? Messages.Render(malformed, detail)
                : Messages.Render(malformed));
            return (int)CommandOptions.MalformedCode;
        }

        // A name that is there and says nothing is what a pipeline sends when its variable is not set.
        if (options.Arguments.Length < command.MinimumArguments || options.Arguments.Any(string.IsNullOrWhiteSpace))
        {
            // The command was recognised and its argument is missing, which is a
            // different mistake from typing a command that does not exist. Saying so
            // with that command's own usage line beats naming an unrelated one.
            Console.Error.WriteLine(
                Messages.Render(Messages.UsageMissingArgument, CommandCatalogue.Invocation(command)));
            return (int)ExitCode.Usage;
        }

        return command.Run(options);
    }

    /// <summary>Answers Ctrl+C, Ctrl+Break, the console closing and the system shutting down.</summary>
    /// <remarks>
    /// Four signals, two sources: a person (130) and the system (143), as ADR-57 maps them.
    /// Logging off has no signal in .NET 10 and stays out of reach.
    /// </remarks>
    private static void ListenForInterruptions()
    {
        Listen(PosixSignal.SIGINT, InterruptionSource.Person);
        Listen(PosixSignal.SIGQUIT, InterruptionSource.Person);
        Listen(PosixSignal.SIGHUP, InterruptionSource.System);
        Listen(PosixSignal.SIGTERM, InterruptionSource.System);

        static void Listen(PosixSignal signal, InterruptionSource source) =>
            SignalRegistrations.Add(PosixSignalRegistration.Create(signal, context => OnInterruption(context, source)));
    }

    /// <summary>Carries out what the interruption decided for the phase the run is in.</summary>
    /// <remarks>
    /// 🔴 ENDING THE PROCESS HERE IS RIGHT ONLY BEFORE A DEVICE EXISTS. The run may be
    /// waiting at the consent question, and Console.ReadLine does not come back when a
    /// signal is cancelled (measured), so nothing would ever notice the request. With
    /// nothing created there is nothing to undo, and the sentence says no report was written.
    ///
    /// 🔴 FOR THE CONSOLE CLOSING, THIS BLOCKS FOR GOOD. Returning ends the process at once
    /// whatever the handler said - measured 13 to 14 ms - so the only way to let the run
    /// release its device is to keep this thread here while it does. The run's own return
    /// from Main ends the process with its code (measured), and the system ends it after
    /// 5 s otherwise (measured 5021 to 5037 ms). Those 5 s are the system's, not ours.
    /// </remarks>
    private static void OnInterruption(PosixSignalContext context, InterruptionSource source)
    {
        // The sentence is said inside the request, before the application is ended (OBS-111).
        InterruptionResponse response = Interruption.Request(
            source, decided => TryWriteLine(Messages.Render(RunInterruption.MessageKeyFor(decided))));

        if (response == InterruptionResponse.EndNow)
        {
            Environment.Exit((int)Interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted));
        }

        context.Cancel = true;

        if (source == InterruptionSource.System)
        {
            Thread.Sleep(Timeout.Infinite);
        }
    }

    /// <summary>Says that something nothing expected has failed, and ends with 1.</summary>
    /// <remarks>
    /// The sentence first, then the exception whole - type, message and stack - because the
    /// repair D22 names for this code is "report it to us", and a report without the stack
    /// is a report nobody can act on. There is no machine report: the run did not get far
    /// enough to describe itself honestly, and the sentence says so.
    /// </remarks>
    private static int ReportUnexpectedFailure(Exception failure)
    {
        TryWriteLine(Messages.Render(RunMessageKeys.UnexpectedFailure));
        TryWriteLine(failure.ToString());
        return (int)ExitCode.Runtime;
    }

    /// <summary>Releases what is held after a failure on a thread nobody owns, then ends with 1.</summary>
    /// <remarks>
    /// 🔴 THE RELEASE COMES FIRST AND THE SENTENCE SECOND, as in the interface. The process
    /// ends the moment this returns, and the sentence is worth nothing beside a disk left
    /// attached. LastResort reaches the run's single release, so a failure in the middle
    /// of an ordinary release waits for it rather than starting a second one.
    ///
    /// Ending with 1 rather than letting the runtime end the process is measured to work
    /// from here, and it is what D22 promises - the runtime's own code is 0xE0434352.
    /// </remarks>
    private static void EndAfterAFailureElsewhere(Exception? failure)
    {
        IReadOnlyList<string> released = LastResort.Release();

        TryWriteLine(Messages.Render(RunMessageKeys.UnexpectedFailure));
        TryWriteLine(failure?.ToString() ?? string.Empty);

        foreach (string sentence in released)
        {
            TryWriteLine(sentence);
        }

        Environment.Exit((int)ExitCode.Runtime);
    }

    /// <summary>Writes a line to the diagnostic channel unless that channel is what failed.</summary>
    /// <remarks>
    /// For the paths that speak while something is already going wrong. A full disk under
    /// a redirected channel throws (read in the .NET source), and so may a console that is
    /// closing - and an exception here would replace the report it was trying to make.
    /// The use cases have the same thing as the narrator's TrySay.
    /// </remarks>
    private static void TryWriteLine(string text)
    {
        try
        {
            Console.Error.WriteLine(text);
        }
        catch (IOException)
        {
            // Nowhere left to say it.
        }
    }

    /// <summary>
    /// The three ways a person asks for help: either flag, or the tool with nothing
    /// after it. All three are the documented set, and none of them is an error.
    /// </summary>
    private static bool IsHelpRequest(string[] args) =>
        args.Length == 0
        || string.Equals(args[0], "-h", StringComparison.Ordinal)
        || string.Equals(args[0], "--help", StringComparison.Ordinal);
}
