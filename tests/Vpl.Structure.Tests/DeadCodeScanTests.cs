using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The dead-code scan's own correctness, on source written for the purpose.
///
/// Not on a live symbol, on purpose: a probe that uses a real definition works for exactly as long
/// as that definition exists and then goes quietly green. Each rule below is one <see cref="DeadCode"/> states, and a
/// scan that stopped keeping it would read exactly like a scan that found nothing.
/// </summary>
public sealed class DeadCodeScanTests
{
    [Fact]
    public void ADefinitionOnlyItsTestsNameIsReported()
    {
        var sites = new Dictionary<string, List<int>> { ["Helper"] = [DeadCode.Test, DeadCode.Test] };

        Assert.Equal(new[] { 0 }, DeadCode.Unreached(["Helper"], sites));
    }

    [Fact]
    public void TwoDefinitionsThatOnlyNameEachOtherAreBothReported()
    {
        var sites = new Dictionary<string, List<int>> { ["Ping"] = [1], ["Pong"] = [0] };

        Assert.Equal(new[] { 0, 1 }, DeadCode.Unreached(["Ping", "Pong"], sites));
    }

    [Fact]
    public void ATypeOnlyATestNamesIsReportedByTheScan()
    {
        // The same rule as the first test, asked of the whole scan rather than of the pure half: that
        // one hands Unreached a site already marked as a test, and cannot see whether reading a test
        // file still marks it so.
        var found = UnreachedBesideTests(
            "public static class OnlyTested { public static int Answer() => 42; }",
            "var answer = OnlyTested.Answer();");

        Assert.Equal(["OnlyTested"], found);
    }

    [Fact]
    public void ADefinitionThatOnlyNamesItselfIsReported()
    {
        var sites = new Dictionary<string, List<int>> { ["Again"] = [0] };

        Assert.Equal(new[] { 0 }, DeadCode.Unreached(["Again"], sites));
    }

    [Fact]
    public void LifeReachesDownAChainFromARoot()
    {
        var sites = new Dictionary<string, List<int>> { ["Entry"] = [DeadCode.Root], ["Middle"] = [0], ["Leaf"] = [1] };

        Assert.Empty(DeadCode.Unreached(["Entry", "Middle", "Leaf"], sites));
    }

    [Fact]
    public void ACommentOrADocumentationReferenceKeepsNothingAlive()
    {
        // The reference stands on a LIVING type on purpose. Written on Forgotten itself, as the first
        // draft had it, a counted reference would be Forgotten naming itself - recursion, not life -
        // and the test stayed green with the rule broken - a mutation run found that, in the project
        // this scan comes from.
        var found = Unreached(
            """
            // Forgotten is kept for the next session, which will want it.
            /// <summary>Took over from <see cref="Forgotten"/>.</summary>
            public static class Used { public static void Go() { } }

            public static class Forgotten { }
            """,
            "Used.Go();");

        Assert.Equal(["Forgotten"], found);
    }

    [Fact]
    public void AMentionFromInsideDeadCodeKeepsNothingAlive()
    {
        var found = Unreached(
            """
            public static class Orphan { public static int Ask() => Helper.Answer(); }
            public static class Helper { public static int Answer() => 42; }
            """,
            string.Empty);

        Assert.Equal(["Orphan", "Helper"], found);
    }

    [Fact]
    public void AnOverrideAndAMemberCalledByContractAreNotDefinitions()
    {
        var found = Unreached(
            """
            public sealed class Thing : System.IDisposable
            {
                public override string ToString() => "thing";
                public void Dispose() { }
            }
            """,
            "using var thing = new Thing();");

        Assert.Empty(found);
    }

    [Fact]
    public void AStaticMainKeepsItsTypeAndWhatItCallsAliveAndAnInstanceOneDoesNot()
    {
        var found = Unreached(
            """
            internal static class Entry
            {
                [System.STAThread]
                private static int Main(string[] args) => Helper.Answer(args.Length);
            }
            internal static class Helper { internal static int Answer(int count) => count; }
            internal sealed class Lonely { public int Main() => 1; }
            """,
            string.Empty);

        Assert.Equal(["Lonely"], found);
    }

    [Fact]
    public void AClassOfExtensionMethodsLivesWhileOneOfThemIsCalledAndDiesWithTheLast()
    {
        var found = Unreached(
            """
            public static class Reached { public static int Twice(this int number) => number * 2; }

            public static class Unused { public static int Thrice(this int number) => number * 3; }

            public static class NotAnExtension { public static int Twice(int number) => number; }
            """,
            "var answer = 21.Twice();");

        Assert.Equal(["Unused", "NotAnExtension"], found);
    }

    [Fact]
    public void MarkupAndAnAttributeEachKeepANameAlive()
    {
        var found = Unreached(
            """
            public sealed class ShownInMarkup { }
            public sealed class MarkedAttribute : System.Attribute { }
            """,
            "[assembly: Marked]",
            "<local:ShownInMarkup Width=\"10\" />");

        Assert.Empty(found);
    }

    [Fact]
    public void AnAttachedPropertyMarkupSpellsByItsShortNameIsAliveAndOneItDoesNotSpellIsNot()
    {
        // Markup writes Look.Hover and never GetHover, SetHover or HoverProperty. Both halves: the
        // property markup spells lives, the one beside it that markup does not spell is still found.
        var found = Unreached(
            """
            public static class Look
            {
                public static readonly object HoverProperty = new();
                public static object GetHover(object target) => HoverProperty;
                public static void SetHover(object target, object value) { }
                public static readonly object PressedProperty = new();
                public static object GetPressed(object target) => PressedProperty;
            }
            """,
            "_ = 0;",
            "<Setter Property=\"local:Look.Hover\" Value=\"Red\" />");

        Assert.Equal(["PressedProperty", "GetPressed"], found);
    }

    [Fact]
    public void AFieldOfAStructLaidOutForANativeCallIsNotADefinitionAndAPlainOneIs()
    {
        // Every field of a laid-out struct holds a place Windows reads. Both halves: the same unused
        // field in a struct without the layout attribute is still found.
        var found = Unreached(
            """
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            public struct Native { public int Size; public int Reserved; }
            public struct Plain { public int Size; public int Reserved; }
            """,
            "var n = new Native(); var p = new Plain(); _ = n.Size + p.Size;");

        Assert.Equal(["Reserved"], found);
    }

    /// <summary>The names the scan reports, for one file of types, one of top-level statements and one of markup.</summary>
    private static string[] Unreached(string types, string program, string markup = "") =>
        Names(DeadCodeScan.Of([("Program.cs", Parse(program)), ("Types.cs", Parse(types))], [], [markup]));

    /// <summary>The names the scan reports, for one file of types and one of test code beside it.</summary>
    private static string[] UnreachedBesideTests(string types, string tests) =>
        Names(DeadCodeScan.Of([("Types.cs", Parse(types))], [Parse(tests)], []));

    private static string[] Names(DeadCodeScan scan) => [.. scan.Unreached().Select(definition => definition.Name)];

    private static SyntaxNode Parse(string text) => CSharpSyntaxTree.ParseText(text, CodeShape.Language).GetRoot();
}
