using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Every key the executor can emit has a sentence on this screen, in every language.
/// </summary>
/// <remarks>
/// WHY THIS IS NOT PART OF THE PARITY CHECK NEXT DOOR. That one reflects over UiStrings
/// and finds the keys the INTERFACE declares. The executor declares its own, in
/// AdapterMessageKeys, and hands them to the screen to render - so they reach a person
/// without ever appearing in UiStrings as a constant. Render falls back to printing the
/// key in brackets, which means the fault is visible only to somebody who happens to
/// open that screen in that state.
///
/// 🔴 THE GAP THIS CLOSES WAS REAL, NOT HYPOTHETICAL. Measured 2026-09-05: the executor
/// declared 25 keys and TEN had no sentence in either language. Among them
/// DriveLetterAlreadyInUse, which is reached by typing a letter that is taken - an
/// ordinary mistake, not an exotic path. OBS-30 predicted this exactly, including the
/// mechanism, and it happened anyway because the prediction had no mechanism behind it.
///
/// WHY IT READS THE FILE RATHER THAN THE TYPE, since the type is the obvious way. It is
/// reachable: Vpl.Gui references Vpl.Adapters.Iscsi and project references are
/// transitive, so naming the type here compiles today - measured, not assumed. It is
/// still not used, because the reference matrix judges DECLARED references, and this
/// suite declares only Vpl.Gui. Using the type would create an edge the matrix cannot
/// see, and widening the matrix to admit an edge no project file declares is permission
/// granted in advance - which is the thing that register exists to prevent. Reading the
/// file creates no edge at all.
///
/// ⚠️ THE PRICE, said plainly: this depends on the shape of a source file. If the keys
/// stop being "public const string", the scan finds fewer of them - which is why the
/// floor below asserts on NAMES it expects to find rather than on a count alone.
/// </remarks>
public sealed class AdapterMessageTests
{
    /// <summary>
    /// Keys that must be found for the scan itself to be believable. Named rather than
    /// counted: a count drifts upward with every key added and stops proving anything,
    /// while a name that vanishes means either a real rename or a broken reader.
    /// </summary>
    private static readonly string[] KeysTheScanMustFind =
    [
        "WriteFailed",
        "DriveLetterAlreadyInUse",
        "AdministratorRequired",
        "FaultNotSupported",
    ];

    [Fact]
    public void EveryKeyTheExecutorCanEmitHasASentenceInEveryLanguage()
    {
        IReadOnlyDictionary<string, string> keys = ExecutorKeys();
        var offences = new List<string>();

        foreach (string culture in UiStrings.Languages.Keys)
        {
            foreach ((string name, string value) in keys)
            {
                if (!UiStrings.Languages[culture].ContainsKey(value))
                {
                    offences.Add(
                        $"{culture} has no sentence for AdapterMessageKeys.{name} (\"{value}\"), "
                        + $"so the screen shows [{value}].");
                }
            }
        }

        // Assert.True with a joined message rather than Assert.Empty, which prints the
        // collection ELIDED - the verdict arrives and the sentence saying what to do
        // about it does not.
        Assert.True(offences.Count == 0, string.Join(Environment.NewLine, offences));
    }

    [Fact]
    public void TheScanForExecutorKeysReallyFoundThem()
    {
        // Without this the assertion above runs over an empty set, finds no key without a
        // sentence because it found no key at all, and passes. That hole has been measured
        // in this project's document guards and again in its appearance palette.
        IReadOnlyDictionary<string, string> keys = ExecutorKeys();

        var missing = KeysTheScanMustFind.Where(name => !keys.ContainsKey(name)).ToList();

        Assert.True(
            missing.Count == 0,
            $"The scan did not find these keys, which the executor does declare: "
            + $"{string.Join(", ", missing)}. It found {keys.Count}: "
            + $"{string.Join(", ", keys.Keys.Order())}. Either they were renamed or this "
            + "reader stopped understanding the file - and the second one leaves the guard "
            + "above checking nothing.");
    }

    private static readonly Regex KeyEntry =
        new(@"public\s+const\s+string\s+(\w+)\s*=\s*""([^""]+)""", RegexOptions.Compiled);

    /// <summary>
    /// The executor's message keys, read out of the adapter's source. Brace counting
    /// rather than "to the end of the file", so a class declared after this one cannot
    /// quietly contribute constants that are not message keys.
    /// </summary>
    private static IReadOnlyDictionary<string, string> ExecutorKeys()
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        string adapter = Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Adapters.Iscsi");
        if (!Directory.Exists(adapter))
        {
            return keys;
        }

        foreach (string file in Directory.GetFiles(adapter, "*.cs", SearchOption.AllDirectories))
        {
            string source = File.ReadAllText(file);
            int at = source.IndexOf("class AdapterMessageKeys", StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            foreach (Match match in KeyEntry.Matches(BodyAt(source, at)))
            {
                keys[match.Groups[1].Value] = match.Groups[2].Value;
            }
        }

        return keys;
    }

    /// <summary>The text between the first brace after <paramref name="at"/> and its partner.</summary>
    private static string BodyAt(string source, int at)
    {
        int open = source.IndexOf('{', at);
        if (open < 0)
        {
            return string.Empty;
        }

        int depth = 0;
        for (int index = open; index < source.Length; index++)
        {
            if (source[index] == '{')
            {
                depth++;
            }
            else if (source[index] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[open..index];
                }
            }
        }

        return string.Empty;
    }
}
