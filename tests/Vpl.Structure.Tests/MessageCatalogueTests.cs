using System.Reflection;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Every message key the product can emit has a sentence behind it.
/// </summary>
/// <remarks>
/// 🔴 THIS GUARD EXISTS BECAUSE FOUR KEYS DID NOT, AND HAD NOT SINCE THEY WERE
/// WRITTEN. Rendering an unknown key returns the key in brackets on purpose, so that a
/// missing translation shows itself instead of coming back blank. That is the right
/// behaviour and it is not a guard: nothing measured whether it was ever happening.
/// Measured 2026-09-03 - error.device.readFailed, faultNotSupported, noDeviceToFault
/// and faultHasNowhereToBite were declared, reachable, and absent from the catalogue.
/// A person whose verifying read failed got the string "[error.device.readFailed]" and
/// nothing else. Three of them carried carefully written remarks explaining why each
/// needed a sentence of its own.
///
/// 🔴 IT LIVES IN THIS SUITE RATHER THAN BESIDE THE COMMAND LINE, and that placement is
/// a recorded decision rather than convenience. Vpl.Cli.Tests is deliberately a black
/// box - it runs the built tool and reads what a pipeline would see - because the line
/// that turns an exit code into a process result was once measured unguarded. This
/// property cannot be seen from outside: a key with no sentence is invisible until
/// somebody reaches the one path that emits it. So it belongs with the guards that read
/// the tree, next to the reference matrix and the execution boundary.
///
/// It reads the BUILT assemblies, which is why it needs no visibility granted to it:
/// reflection sees a private catalogue without anybody opening it up.
/// </remarks>
public sealed class MessageCatalogueTests
{
    /// <summary>
    /// Assemblies that may declare a key, in the order a reader would look for them.
    /// </summary>
    private static readonly string[] Sources =
    [
        "Vpl.Core",
        "Vpl.Application",
        "Vpl.Cli",
        "Vpl.Adapters.Iscsi",
        "Vpl.Adapters.Storage",
        "Vpl.Adapters.Launch",
    ];

    /// <summary>
    /// 🔴 THE FLOOR. A guard that found no keys would pass in silence.
    /// </summary>
    /// <remarks>
    /// Held as a lower bound rather than an equality, because keys are added by design
    /// and every addition would otherwise redden a test that has nothing to say about
    /// it. The number is a floor against the mode this suite fears most: a rename that
    /// makes the search find nothing and report success.
    ///
    /// ⚠️ Deliberately well under the real count. It is a canary, not an inventory.
    /// </remarks>
    private const int FewestKeysWorthTrusting = 40;

    /// <summary>Types holding message keys are named for it, and that is the contract.</summary>
    private const string KeyHolderSuffix = "Keys";

    /// <summary>
    /// The types that hold keys, named one by one rather than counted.
    /// </summary>
    /// <remarks>
    /// 🔴 A LIST RATHER THAN A FLOOR, AND THE MUTATION REGISTRY IS WHY. The first
    /// version of this guard held a floor on the NUMBER OF KEYS found, and a mutation
    /// that broke the naming contract outright SURVIVED it: Messages is matched by its
    /// own name rather than by the suffix, and it declares more than forty keys on its
    /// own, so the floor was still cleared while every other holder had vanished from
    /// the search.
    ///
    /// ⚠️ THE SURVIVOR WAS RIGHT ABOUT THE GUARD, not about a missing test. A number
    /// that a single class can satisfy measures that class, not the mechanism.
    ///
    /// Held as an exact set, so that renaming a holder, adding one, or breaking the
    /// suffix all say precisely what changed. Adding a key holder is meant to redden
    /// this - it is a new place message keys can hide.
    /// </remarks>
    private static readonly string[] ExpectedKeyHolders =
    [
        "AdapterMessageKeys",

        // A4a: the keys the use cases speak, moved out of the command line's catalogue.
        "ApplicationMessageKeys",
        "DeviceRefusalKeys",
        "LaunchMessageKeys",
        "MetaRefusalKeys",
        "ProofNarrationKeys",
        "RunMessageKeys",
        "ScenarioShapeRefusalKeys",

        // W15, ADR-60: the top level sections of the wrong node kind.
        "SectionRefusalKeys",

        // ADR-78: what a manual session says and what it refuses.
        "SessionMessageKeys",
        "SessionRefusalKeys",
        "TargetRefusalKeys",
        "TimelineRefusalKeys",
    ];

    /// <summary>Every proof sentence formats with the arguments the proof run hands it.</summary>
    /// <remarks>
    /// 🔴 MEASURED 2026-12-01 ON THE TEST MACHINE, NOT IMAGINED. The no-space sentence asked for
    /// {10} while the proof run passed ten arguments, the format threw, and `vpl device create`
    /// printed the sentence with its braces in it. The sentence is only reached with a real
    /// device, so nothing else could see it. The arguments come from the core's own builder
    /// (ProofNarrationKeys.ArgumentsFor), the one the use case calls, so this renders exactly
    /// what a person would read.
    /// </remarks>
    [Fact]
    public void EveryProofSentenceFormatsWithTheArgumentsTheProofRunPasses()
    {
        IReadOnlyDictionary<string, string> catalogue = Catalogue();
        Assembly core = ProjectGraph.Built("Vpl.Core");
        Type keys = core.GetType("Vpl.Core.Runs.ProofNarrationKeys", throwOnError: true)!;
        Type proof = core.GetType("Vpl.Core.Runs.FaultProof", throwOnError: true)!;

        object nothingAsked = proof.GetMethod("NothingAsked", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;
        var arguments = (object[])keys.GetMethod("ArgumentsFor", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [nothingAsked, (long?)0])!;

        string[] proofKeys =
        [
            .. keys.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (string)field.GetRawConstantValue()!),
        ];

        // A floor, so a renamed type cannot leave this checking nothing: eleven sentences today.
        Assert.True(proofKeys.Length >= 10, $"Only {proofKeys.Length} proof sentences were found.");

        string[] broken = [.. proofKeys.Where(key => !FormatsCompletely(catalogue[key], arguments))];

        Assert.True(
            broken.Length == 0,
            "These proof sentences do not format with the arguments the proof run passes, so a "
            + "person would read them with braces in them: " + string.Join(", ", broken));

        // 🔴 THE CANARY: the defect this test was written for, put through the same check.
        Assert.False(
            FormatsCompletely("the volume has {" + arguments.Length + "} bytes free", arguments),
            "A placeholder one past the last argument was not caught - the check above measures nothing.");
    }

    private static bool FormatsCompletely(string sentence, object[] arguments)
    {
        try
        {
            string formatted = string.Format(System.Globalization.CultureInfo.InvariantCulture, sentence, arguments);
            return !System.Text.RegularExpressions.Regex.IsMatch(
                formatted, @"\{\d+\}", System.Text.RegularExpressions.RegexOptions.None, RegexLimit.Time);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    [Fact]
    public void EveryDeclaredKeyHasASentenceInTheCatalogue()
    {
        IReadOnlyDictionary<string, string> catalogue = Catalogue();
        (string Owner, string Name, string Key)[] declared = DeclaredKeys();

        string[] missing =
        [
            .. declared
                .Where(entry => !catalogue.ContainsKey(entry.Key))
                .Select(entry => $"{entry.Owner}.{entry.Name} = \"{entry.Key}\"")
                .OrderBy(line => line, StringComparer.Ordinal),
        ];

        // Assert.Empty prints a message nobody can act on. The names are the whole point.
        Assert.True(
            missing.Length == 0,
            "These keys are declared and have no sentence, so a person reaching them "
            + "sees the key in brackets and nothing else:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, missing));
    }

    /// <summary>
    /// 🔴 THE GUARD PROVES IT LOOKED AT SOMETHING. Both halves, separately.
    /// </summary>
    /// <remarks>
    /// A search that matched no type, or a catalogue that came back empty, would make
    /// the test above pass while measuring nothing at all. That is the failure this
    /// project has measured more than once: the guard does not go red, it goes quiet.
    /// </remarks>
    [Fact]
    public void TheSearchFoundEveryTypeThatHoldsKeys()
    {
        string[] found =
        [
            .. DeclaredKeys()
                .Select(entry => entry.Owner)
                .Where(owner => owner.EndsWith(KeyHolderSuffix, StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(owner => owner, StringComparer.Ordinal),
        ];

        Assert.True(
            found.SequenceEqual(ExpectedKeyHolders, StringComparer.Ordinal),
            "The types holding message keys are not the ones this guard expects, so the "
            + "check above is looking somewhere else than it thinks."
            + Environment.NewLine
            + "expected: " + string.Join(", ", ExpectedKeyHolders)
            + Environment.NewLine
            + "found:    " + string.Join(", ", found));
    }

    [Fact]
    public void TheSearchFoundKeysAndACatalogueToCheckThemAgainst()
    {
        (string Owner, string Name, string Key)[] declared = DeclaredKeys();

        Assert.True(
            declared.Length >= FewestKeysWorthTrusting,
            $"Only {declared.Length} declared keys were found and at least "
            + $"{FewestKeysWorthTrusting} were expected. Either the assemblies were not "
            + "built, or the search stopped reaching them - and in both cases the check "
            + "above is empty.");

        Assert.True(
            Catalogue().Count >= FewestKeysWorthTrusting,
            "The message catalogue came back with fewer entries than there are keys, "
            + "which means it was not the catalogue that was read.");
    }

    /// <summary>
    /// The types in an assembly that can actually be loaded from here.
    /// </summary>
    /// <remarks>
    /// 🔴 ASKING AN ASSEMBLY FOR ITS TYPES THROWS WHEN ONE OF THEM MENTIONS A LIBRARY
    /// THAT IS NOT BESIDE THIS TEST, and the iSCSI adapter mentions two. The types this
    /// guard cares about hold nothing but string constants and load fine. The ones that
    /// fail are the ones that talk to the library.
    ///
    /// ⚠️ THE PARTIAL RESULT IS TAKEN ON PURPOSE AND THE FLOOR IS WHAT MAKES THAT SAFE.
    /// Swallowing the failure could hide an assembly that loaded nothing at all, so the
    /// count of keys found is asserted separately rather than trusted.
    /// </remarks>
    private static IEnumerable<Type> LoadableTypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partial)
        {
            return partial.Types.OfType<Type>();
        }
    }

    private static IReadOnlyDictionary<string, string> Catalogue()
    {
        Type messages = LoadableTypesOf(ProjectGraph.Built("Vpl.Cli"))
            .Single(type => string.Equals(type.Name, "Messages", StringComparison.Ordinal));

        FieldInfo field = messages.GetField(
            "English",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new InvalidOperationException(
                "Messages no longer carries a field named English. This guard reads it by "
                + "name, so a rename has to be followed here rather than silently passing.");

        return (IReadOnlyDictionary<string, string>)(field.GetValue(null)
            ?? throw new InvalidOperationException("The message catalogue was null."));
    }

    /// <summary>
    /// Every message key constant declared anywhere in the product.
    /// </summary>
    /// <remarks>
    /// Found by the naming contract - a type holding keys is named for it - rather than
    /// by pattern matching on the values. A pattern loose enough to catch every key also
    /// catches a loopback address and an IQN prefix, and a guard that reports those as
    /// missing sentences is a guard people learn to ignore.
    ///
    /// Messages carries keys of its own without the suffix, because it is the catalogue
    /// as well as a key holder, so it is named explicitly.
    /// </remarks>
    private static (string Owner, string Name, string Key)[] DeclaredKeys()
    {
        var found = new List<(string, string, string)>();

        foreach (string source in Sources)
        {
            foreach (Type type in LoadableTypesOf(ProjectGraph.Built(source)))
            {
                bool holdsKeys =
                    type.Name.EndsWith(KeyHolderSuffix, StringComparison.Ordinal)
                    || string.Equals(type.Name, "Messages", StringComparison.Ordinal);

                if (!holdsKeys)
                {
                    continue;
                }

                foreach (FieldInfo field in type.GetFields(
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field is { IsLiteral: true, IsInitOnly: false }
                        && field.FieldType == typeof(string)
                        && field.GetRawConstantValue() is string value
                        && value.Contains('.', StringComparison.Ordinal))
                    {
                        found.Add((type.Name, field.Name, value));
                    }
                }
            }
        }

        return [.. found];
    }
}
