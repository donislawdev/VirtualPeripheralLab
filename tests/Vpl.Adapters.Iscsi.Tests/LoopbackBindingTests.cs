using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Every socket the executor opens binds to loopback, and the initiator is only ever
/// pointed at loopback.
/// </summary>
/// <remarks>
/// 🔴 THE THREAT MODEL PROMISED THIS GUARD AND IT DID NOT EXIST (OBS-35). Section 5b
/// says the loopback binding "is checkable by machine - an address other than
/// 127.0.0.1 must redden the run". Nothing checked it. The code was correct, held
/// there by a comment and somebody's attention.
///
/// WHAT THE MISTAKE WOULD COST. Changing one identifier to IPAddress.Any passes the
/// whole suite and publishes a WRITABLE BLOCK DEVICE to the local network. The
/// deviations register calls that the single way this product could become a vector
/// on somebody else's machine, which is why rule 14 section 3 was rewritten rather
/// than merely cited.
///
/// TWO PROPERTIES, ONE ROOT, and they are separate on purpose:
///   - WHERE WE LISTEN. A routable bind address exposes the device. This is the one
///     the threat model names.
///   - WHERE THE INITIATOR IS SENT. A routable portal address makes the tool open an
///     OUTBOUND connection to somebody else's machine, which rule 14 section 3
///     forbids outright and separately.
/// Guarding only the first would leave a hole of the same rank right beside a
/// plugged one.
///
/// 🔴 IT READS THE SOURCE RATHER THAN OPENING A SOCKET, and that is a decision. A
/// test that actually bound a port would need a free port, so a busy machine would
/// redden it for a reason that has nothing to do with what it guards - the worst kind
/// of guard, one that gets switched off. The project already uses this shape:
/// CoreIsolationTests reads usage, the reference matrix reads declarations.
///
/// WHAT IT DOES NOT CATCH, written down rather than discovered later: an address
/// assembled at run time from something this file cannot see, and anything the
/// LIBRARY opens on its own behalf. It guards our calls, not the whole process.
/// </remarks>
public sealed class LoopbackBindingTests
{
    /// <summary>The only address family member this adapter may name.</summary>
    private const string Allowed = "Loopback";

    /// <summary>The only address the initiator may be pointed at.</summary>
    private const string PortalAddress = "127.0.0.1";

    [Fact]
    public void EveryAddressTheAdapterNamesIsLoopback()
    {
        var offenders = new List<string>();
        int seen = 0;

        foreach ((string file, string text) in AdapterSources())
        {
            foreach (Match match in Regex.Matches(text, @"IPAddress\.(\w+)", RegexOptions.None, RegexLimit.Time))
            {
                seen++;
                string member = match.Groups[1].Value;
                if (!string.Equals(member, Allowed, StringComparison.Ordinal))
                {
                    offenders.Add($"{file} names IPAddress.{member}");
                }
            }
        }

        Assert.True(
            seen > 0,
            "The adapter names no IP address at all. Either the executor stopped binding a "
            + "socket, or this guard is reading the wrong place - and both are reasons to "
            + "stop, not to pass.");

        Assert.True(
            offenders.Count == 0,
            "An address other than loopback would publish a writable block device to the "
            + "local network:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void EveryEndpointTheAdapterBuildsStartsAtLoopback()
    {
        // Catches what the first assertion cannot: an endpoint built from a field or a
        // parsed string names no IPAddress member at all, so it would slip past.
        var offenders = new List<string>();
        int seen = 0;

        foreach ((string file, string text) in AdapterSources())
        {
            foreach (Match match in Regex.Matches(text, @"new IPEndPoint\(\s*([^,]+),", RegexOptions.None, RegexLimit.Time))
            {
                seen++;
                string first = match.Groups[1].Value.Trim();
                if (!first.EndsWith("IPAddress." + Allowed, StringComparison.Ordinal))
                {
                    offenders.Add($"{file} builds an endpoint at '{first}'");
                }
            }
        }

        Assert.True(
            seen > 0,
            "The adapter builds no endpoint at all. The executor listens for the life of a "
            + "device, so finding nothing means this guard lost sight of it.");

        Assert.True(
            offenders.Count == 0,
            "An endpoint whose address does not read as loopback at the call site cannot be "
            + "checked here at all:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void TheInitiatorIsOnlyEverPointedAtLoopback()
    {
        // The other direction, and a different rule. A routable portal address is an
        // OUTBOUND connection to somebody else's machine - forbidden by rule 14
        // section 3 on its own terms, quite apart from exposing anything of ours.
        var offenders = new List<string>();
        int seen = 0;

        foreach ((string file, string text) in AdapterSources())
        {
            foreach (Match match in Regex.Matches(text, @"PortalAddress\s*=\s*""([^""]*)""", RegexOptions.None, RegexLimit.Time))
            {
                seen++;
                string value = match.Groups[1].Value;
                if (!string.Equals(value, PortalAddress, StringComparison.Ordinal))
                {
                    offenders.Add($"{file} points the initiator at '{value}'");
                }
            }
        }

        Assert.True(
            seen > 0,
            "No portal address constant found. The initiator has to be told where to look, "
            + "so its absence means the guard is looking in the wrong place.");

        Assert.True(
            offenders.Count == 0,
            "Pointing the initiator anywhere but loopback is an outbound connection:\n"
            + string.Join("\n", offenders));
    }

    [Fact]
    public void TheGuardIsReadingRealSourceBeforeItFindsNothingWrong()
    {
        // The structural floor. An empty set has no violations, so a guard that reads
        // nothing reports clean - measured three times in this project already, most
        // sharply when the cross-reference checker announced success having read ZERO
        // files (OBS-19).
        var files = AdapterSources().ToList();

        Assert.True(
            files.Count > 0,
            "No adapter source files were read. Every assertion in this class would pass "
            + "on an empty set, so this is the one that has to fail first.");

        // Assert.True rather than Assert.Contains, and the reason was measured on this
        // very guard: with a predicate, Contains prints "Filter not matched in
        // collection" and nothing else - the verdict arrives, the sentence saying what
        // to do does not.
        Assert.True(
            files.Any(f => f.Text.Contains("IPAddress." + Allowed, StringComparison.Ordinal)),
            $"Read {files.Count} adapter source files and not one of them names "
            + $"IPAddress.{Allowed}. Either the loopback binding this guard exists for is "
            + "gone, or the guard is reading somewhere that never held it. A clean run "
            + "would mean neither.");
    }

    /// <summary>
    /// The library's server is made by <see cref="DeviceServer"/> alone, which keeps a failure of the library
    /// from ending the program. A second place that made one would work, and would be without it.
    /// </summary>
    [Fact]
    public void OnlyTheGuardedServerMakesTheLibrarysOne() =>
        Assert.Equal(
            ["DeviceServer.cs"],
            AdapterSources()
                .Where(source => Regex.IsMatch(source.Text, @"ISCSIServer\??\s+\w+|new\s+ISCSIServer", RegexOptions.None, RegexLimit.Time))
                .Select(source => source.File));

    private static List<(string File, string Text)> AdapterSources()
    {
        string directory = Path.Combine(RepositoryRoot(), "src", "Vpl.Adapters.Iscsi");

        return Directory
            .EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                                    StringComparison.Ordinal))
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
                                    StringComparison.Ordinal))
            .Select(p => (Path.GetFileName(p), File.ReadAllText(p)))
            .ToList();
    }

    /// <summary>Walks up from the test binary until the solution file appears.</summary>
    /// <remarks>
    /// ⚠️ DUPLICATED FROM Vpl.Structure.Tests ON PURPOSE, and the reason is the
    /// reference matrix. A project reference to that suite is not allowed - it holds
    /// ZERO references to product projects because a guard over the graph must not be
    /// a node in it, and reaching into it from here would make it one. Fifteen lines
    /// of duplication is the cheaper half of that trade, and naming it beats letting
    /// somebody discover it.
    /// </remarks>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Vpl.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root could not be located.");
    }
}
