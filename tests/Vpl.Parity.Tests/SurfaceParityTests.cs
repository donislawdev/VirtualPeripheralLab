using Xunit;

namespace Vpl.Parity.Tests;

/// <summary>
/// Holds surface parity: no product function lives on one surface only without that
/// being either an owed debt or a written decision.
/// </summary>
/// <remarks>
/// Inviolable rule 12, and the architecture note lists this guard by name. Rule 16
/// says a guard written into a document and missing from the code is worse than one
/// nobody wrote down, which is what this file is here to stop being true.
///
/// The command side is checked against the built binary as a separate process, for
/// the reason the command line suite already measured: a table in a test and a table
/// in the tool agree with each other right up until one of them is the one that is
/// wrong. Asking the real thing is the only answer a registry cannot fake.
///
/// WHAT THIS DOES NOT CHECK, written here rather than discovered later:
///
///   - that both surfaces DO the same thing. It checks that a function is NAMED on
///     both, never that the screen and the command agree about what happens.
///   - that a view file with the right name contains a working view. A file is a
///     file.
///   - that the registry matches the architecture note. That note lives outside the
///     repository, so no test here may read it, and the two can drift apart with
///     nothing to say so.
///   - ~~that the tool has no command the registry never heard of~~ ✅ CHECKED since
///     2026-08-22. This entry has now been wrong twice, which is worth leaving visible.
///     First it said the commands were a chain of branches with nothing to enumerate -
///     true until OBS-16 turned them into a catalogue the help renders. Then it said
///     the check was merely unwritten. It is written: the help block is located and its
///     line count compared against the commands this registry claims.
///
///   - that the help DESCRIBES a command correctly. The line is found and counted,
///     never read. A command advertised with somebody else's description would pass
///     everything here.
/// </remarks>
public sealed class SurfaceParityTests
{
    /// <summary>
    /// How many surfaces are missing and owed. A CEILING: it may fall and never rise.
    /// </summary>
    /// <remarks>
    /// The first of the two dials the rules ask for on any metric that decays slowly.
    /// Raising this number to make a run green is the same act as editing a baseline
    /// to match a wrong answer, and it is the owner's call rather than a way out.
    /// </remarks>
    private const int OwedSidesCeiling = 2;

    /// <summary>
    /// How many functions are registered. A FLOOR: it may rise and never fall.
    /// </summary>
    /// <remarks>
    /// The second dial, and without it the first one is worthless. A debt can be made
    /// to disappear by deleting the entry that records it, which lowers the owed count
    /// and leaves every assertion green. One dial catches a debt growing, the other
    /// catches a debt being tidied away.
    /// </remarks>
    private const int RegisteredFunctionsFloor = 3;

    [Fact]
    public void NoEntryIsHalfWritten()
    {
        foreach (ProductFunction function in ProductFunctions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(function.Id), "A function was registered with no id.");
            Assert.False(
                string.IsNullOrWhiteSpace(function.Origin),
                $"'{function.Id}' does not say which document requires it to exist.");

            // Both names are carried whatever the state, because the absence of a side
            // is checked by name too. An entry without them cannot be checked either way.
            Assert.NotEmpty(function.Command);
            Assert.False(
                string.IsNullOrWhiteSpace(function.View),
                $"'{function.Id}' carries no view name, so nothing can be said about its screen side.");

            bool bothPresent =
                function.CommandSide == SideState.Present && function.ViewSide == SideState.Present;

            if (!bothPresent)
            {
                Assert.False(
                    string.IsNullOrWhiteSpace(function.Note),
                    $"'{function.Id}' is missing a surface and does not say why or since when. "
                    + "An undated debt reads as a decision within two sessions.");
            }
        }
    }

    [Fact]
    public void EveryFunctionIsRegisteredOnlyOnce()
    {
        string[] ids = ProductFunctions.All.Select(function => function.Id).ToArray();

        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EveryCommandTheRegistryClaimsIsKnownToTheRealTool()
    {
        foreach (ProductFunction function in ProductFunctions.All)
        {
            if (function.CommandSide != SideState.Present)
            {
                continue;
            }

            Assert.True(
                CommandProbe.IsRecognised(function.Command),
                $"The registry says '{string.Join(' ', function.Command)}' exists, and the built "
                + "tool answers that it does not know it. Either the command was removed and the "
                + "registry was not, or the registry was written for a command nobody built.");
        }
    }

    [Fact]
    public void ACommandTheRegistryCallsAbsentIsAbsentFromTheRealTool()
    {
        // The mutation this catches runs the other way round from the obvious one: a
        // command that gets built while its entry still says the side is missing. The
        // debt was paid and nothing recorded it, which is how a register stops being
        // worth reading.
        foreach (ProductFunction function in ProductFunctions.All)
        {
            if (function.CommandSide == SideState.Present)
            {
                continue;
            }

            Assert.False(
                CommandProbe.IsRecognised(function.Command),
                $"The built tool knows '{string.Join(' ', function.Command)}', and the registry "
                + $"still records that side of '{function.Id}' as {function.CommandSide}. "
                + "If it was built on purpose, say so here.");
        }
    }

    [Fact]
    public void EveryViewTheRegistryClaimsIsOnDisk()
    {
        foreach (ProductFunction function in ProductFunctions.All)
        {
            if (function.ViewSide != SideState.Present)
            {
                continue;
            }

            Assert.True(
                File.Exists(ViewPath(function)),
                $"The registry says '{function.Id}' has a screen, and {function.View} is not there.");
        }
    }

    [Fact]
    public void AViewTheRegistryCallsAbsentIsAbsentFromDisk()
    {
        foreach (ProductFunction function in ProductFunctions.All)
        {
            if (function.ViewSide == SideState.Present)
            {
                continue;
            }

            Assert.False(
                File.Exists(ViewPath(function)),
                $"{function.View} exists, and the registry still records the screen side of "
                + $"'{function.Id}' as {function.ViewSide}. A debt that was paid has to be "
                + "written off here, or the next session reads it as still owed.");
        }
    }

    [Fact]
    public void TheNumberOfOwedSurfacesNeverRises()
    {
        // Counted per SIDE and not per function. A function owing both of its surfaces
        // is two debts, and counting it once would let the second one arrive for free.
        int owed = ProductFunctions.All.Sum(function =>
            (function.CommandSide == SideState.Owed ? 1 : 0)
            + (function.ViewSide == SideState.Owed ? 1 : 0));

        Assert.True(
            owed <= OwedSidesCeiling,
            $"{owed} surfaces are owed and the ceiling is {OwedSidesCeiling}. The ceiling only "
            + "moves down. Build the missing surface, or take the raise to the owner.");
    }

    [Fact]
    public void TheNumberOfRegisteredFunctionsNeverFalls()
    {
        Assert.True(
            ProductFunctions.All.Length >= RegisteredFunctionsFloor,
            $"{ProductFunctions.All.Length} functions are registered and the floor is "
            + $"{RegisteredFunctionsFloor}. A missing surface can be hidden by deleting the "
            + "entry that records it, and this is the assertion that notices.");
    }

    /// <summary>
    /// Every command the registry claims can be FOUND, not merely answered.
    /// </summary>
    /// <remarks>
    /// A command the dispatcher accepts and the help never mentions is a command
    /// nobody can discover. The surface exists and is unreachable, which is the same
    /// broken promise as it not existing - worse, because everything else reports it
    /// as present.
    ///
    /// This closes a gap named in the command line suite on 2026-08-22 and left open
    /// there on purpose. That suite can only walk what the help lists, so an entry the
    /// help SKIPS is missing from its walk as well. Until today only one command was
    /// protected against that, by name, written out by hand. The registry protects all
    /// of them, and the registry has a floor under it so it cannot be quietly emptied.
    /// </remarks>
    [Fact]
    public void EveryCommandTheRegistryClaimsIsDiscoverableInTheHelp()
    {
        string[] usage = UsageBlock();

        foreach (ProductFunction function in ProductFunctions.All)
        {
            if (function.CommandSide != SideState.Present)
            {
                continue;
            }

            string words = string.Join(' ', function.Command);

            Assert.Contains(
                usage,
                line => line.Contains(words, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// The help offers nothing the registry never heard of.
    /// </summary>
    /// <remarks>
    /// The direction this guard said it could not check until 2026-08-22, when the
    /// commands stopped being a chain of branches and became a catalogue the help
    /// renders. A command added to that catalogue without an entry here would exist,
    /// be advertised, and carry NO record of its screen side - so the debt K6 exists
    /// to make visible would arrive invisible.
    ///
    /// Counted rather than parsed, and that is deliberate. Pulling the words back out
    /// of the help text would be a second copy of the thing the catalogue was built to
    /// stop being copied. Paired with the assertion above - every registered command is
    /// in the block - equal counts leave no room for an extra one.
    ///
    /// The one line that is not a command is the help flag itself. It is added rather
    /// than derived because the registry records, in writing, that asking for help is
    /// not a product function.
    /// </remarks>
    [Fact]
    public void TheHelpAdvertisesNoCommandTheRegistryNeverHeardOf()
    {
        int claimed = ProductFunctions.All.Count(
            function => function.CommandSide == SideState.Present);

        string[] usage = UsageBlock();

        Assert.Equal(claimed + 1, usage.Length);
    }

    /// <summary>
    /// The floor under both assertions above.
    /// </summary>
    /// <remarks>
    /// One of them walks a collection and the other compares two numbers. With an
    /// empty registry the walk has nothing to fail on, and with an unreadable help
    /// block the comparison would be between two wrong numbers that could still match.
    /// Either way the pair would report a clean surface having looked at nothing.
    ///
    /// Structural rather than a count on purpose: at least one command is claimed, and
    /// the block holds at least the help line plus that command.
    /// </remarks>
    [Fact]
    public void TheHelpOracleIsLookingAtSomethingRealBeforeItFindsNothingWrong()
    {
        Assert.Contains(
            ProductFunctions.All,
            function => function.CommandSide == SideState.Present);

        string[] usage = UsageBlock();

        Assert.True(
            usage.Length >= 2,
            $"The usage block of the real help holds {usage.Length} lines. Either the help "
            + "stopped listing commands or the block can no longer be located, and both "
            + "assertions above would pass on that.");
    }

    /// <summary>
    /// The lines of the usage block in the real tool's help output.
    /// </summary>
    /// <remarks>
    /// Located rather than parsed - the block runs from the usage heading to the first
    /// blank line, and the lines come back whole. Nothing here takes them apart into
    /// command words, because that would be the second reader of a contract shaped
    /// output and the whole point of the catalogue was to stop having two.
    /// </remarks>
    private static string[] UsageBlock()
    {
        var lines = new List<string>();
        bool inBlock = false;

        foreach (string line in CommandProbe.Help().Split('\n'))
        {
            string trimmed = line.Trim();

            if (!inBlock)
            {
                inBlock = trimmed.Equals("Usage:", StringComparison.Ordinal);
                continue;
            }

            if (trimmed.Length == 0)
            {
                break;
            }

            lines.Add(trimmed);
        }

        return [.. lines];
    }

    private static string ViewPath(ProductFunction function) =>
        Path.Combine(CommandProbe.RepositoryRoot(), "src", "Vpl.Gui", "Views", function.View);
}
