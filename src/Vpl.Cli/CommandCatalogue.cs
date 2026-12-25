namespace Vpl.Cli;

/// <summary>
/// One command the tool accepts, described once for everything that needs to know.
/// </summary>
/// <remarks>
/// The words are contract. They travel into other people's scripts and pipelines,
/// so they are English and they are data rather than prose - the same reasoning that
/// keeps fault names English inside a translated interface.
///
/// The description is a key, never the sentence, because everything a person reads
/// goes through the message catalogue.
/// </remarks>
/// <param name="Words">The words that invoke it, in order.</param>
/// <param name="ArgumentsHint">
/// What follows the words, shown in help. Contract-shaped rather than translated,
/// for the same reason as the words themselves.
/// </param>
/// <param name="Run">
/// What to do, given the arguments left after the command words are consumed.
/// </param>
internal sealed record CommandEntry(
    string[] Words,
    string ArgumentsHint,
    string[] AcceptedOptions,
    int MaximumArguments,
    Func<CommandOptions, int> Run)
{
    /// <summary>How few arguments the command can do with. All but one need the file they work on.</summary>
    public int MinimumArguments { get; init; } = 1;

    /// <summary>
    /// Translation key for the one line help shows, DERIVED from the words above.
    /// </summary>
    /// <remarks>
    /// Not a constructor parameter, and that is the point rather than a style choice.
    /// Written by hand it could be paired with the wrong command, and on 2026-08-22 it
    /// was - swapping two of them made the help describe each command as the other
    /// while all 110 tests stayed green. A key that cannot be supplied cannot be
    /// mispaired. Reasoning in full: Messages.CommandDescription.
    /// </remarks>
    public string DescriptionKey => Messages.CommandDescription(Words);
}

/// <summary>
/// Every command the tool knows. The single source both dispatch and help read.
/// </summary>
/// <remarks>
/// WHY THIS EXISTS, measured rather than assumed. Until 2026-08-22 the commands
/// lived in two hand written places: a chain of branches in Program and three fixed
/// strings in Help. Nothing linked them. A mutation removing the device preview
/// branch on 2026-08-20 left the tool answering USAGE while help still advertised
/// the command, and the test named "help lists the device preview command" stayed
/// GREEN - it only looked for a substring in the help text and never asked the tool
/// whether it knew the command. Six other tests reddened. That one did not.
///
/// The same file already applied the opposite discipline two lines away: the table
/// of exit codes is derived from the enum, with a comment saying why a second hand
/// written copy of a contract drifts within weeks. Commands are the same class of
/// contract and did not have that discipline. Now they do.
///
/// WHAT THIS BUYS AND WHAT IT DOES NOT. Dispatch and help cannot disagree about
/// which commands exist, because there is only one list to disagree with. It does
/// NOT stop somebody deleting a command outright - both sides would agree it is
/// gone. That case belongs to the surface parity registry, which is maintained by
/// hand on purpose and has a floor under it precisely so a function cannot be tidied
/// away.
///
/// ASKING FOR HELP IS NOT IN HERE, and leaving it out is a decision rather than an
/// oversight. The parity registry records that asking for help is not a product
/// function: it is how a person asks about the tool. Folding it in here to make the
/// list look complete would quietly overturn that.
/// </remarks>
internal static class CommandCatalogue
{
    public static readonly CommandEntry[] All =
    [
        new(
            Words: ["run"],
            ArgumentsHint: "<scenario-file> [--launch-profile <path>] [--allow-launch] [--junit <path>|-]",
            AcceptedOptions: [CommandOptions.LaunchProfileFlag, CommandOptions.AllowLaunchFlag, CommandOptions.JUnitFlag],
            MaximumArguments: 1,
            Run: Commands.ScenarioRunCommand.Run),

        // 🔴 NO OPTIONS, AND THAT IS STATED RATHER THAN IMPLIED. Until 2026-09-03 these
        // two read their argument straight out of the array and never looked at anything
        // else, so an option meant for run was silently accepted here and ignored. An
        // empty list is what makes the refusal possible.
        new(
            Words: ["device", "preview"],
            ArgumentsHint: "<scenario-file>",
            AcceptedOptions: [],
            MaximumArguments: 1,
            Run: Commands.DevicePreviewCommand.Run),

        new(
            Words: ["device", "create"],
            ArgumentsHint: "<scenario-file>",
            AcceptedOptions: [],
            MaximumArguments: 1,
            Run: Commands.DeviceCreateCommand.Run),
        new(
            Words: ["device", "hold"],
            ArgumentsHint: "[<scenario-file>]",
            AcceptedOptions: [],
            MaximumArguments: 1,
            Run: Commands.DeviceHoldCommand.Run)
        {
            MinimumArguments = 0,
        },
    ];

    /// <summary>
    /// The catalogue ordered so that a longer command is always tried first.
    /// </summary>
    /// <remarks>
    /// Sorted once here rather than at every call, and sorted rather than relying on
    /// the order entries happen to be written in. Without this, a one word "device"
    /// command added later would swallow "device preview" depending only on which of
    /// them somebody typed higher up the list.
    /// </remarks>
    private static readonly CommandEntry[] LongestFirst =
        [.. All.OrderByDescending(entry => entry.Words.Length)];

    /// <summary>The command these arguments name, or null when none of them do.</summary>
    public static CommandEntry? Match(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        return LongestFirst.FirstOrDefault(entry => Starts(arguments, entry.Words));
    }

    /// <summary>
    /// The command names, ready to be put in front of somebody who typed a wrong one.
    /// </summary>
    /// <remarks>
    /// Derived here rather than written into the message, for the reason this whole
    /// type exists. The message that used to answer an unknown command named a single
    /// command as though it were the only one - so somebody typing "vpl device" was
    /// told about "vpl run". The wording is still a translation key. Only the list of
    /// names is filled in from the one place that knows them.
    /// </remarks>
    public static string KnownCommands() =>
        string.Join(", ", All.Select(entry => string.Join(' ', entry.Words)));

    /// <summary>How the command is written when a person is told to type it.</summary>
    public static string Invocation(CommandEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return $"vpl {string.Join(' ', entry.Words)} {entry.ArgumentsHint}";
    }

    /// <summary>The usage line of one command, found by its words.</summary>
    /// <remarks>
    /// Looked up rather than written out, so a command whose words change cannot leave
    /// a second copy of them behind in a message. Throws on an unknown name because the
    /// caller is this assembly, not a user - a wrong name here is a mistake in the
    /// product, and swallowing it would print a usage line for the wrong command.
    /// </remarks>
    public static string UsageOf(string[] words)
    {
        ArgumentNullException.ThrowIfNull(words);

        CommandEntry entry = All.FirstOrDefault(candidate => candidate.Words.SequenceEqual(words))
            ?? throw new ArgumentException(
                $"No command is invoked by '{string.Join(' ', words)}'.", nameof(words));

        return Invocation(entry);
    }

    private static bool Starts(string[] arguments, string[] words)
    {
        if (arguments.Length < words.Length)
        {
            return false;
        }

        for (int index = 0; index < words.Length; index++)
        {
            // Ordinal and case sensitive. A command name is an identifier in somebody
            // else's script, not prose, so "RUN" is not "run".
            if (!string.Equals(arguments[index], words[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
