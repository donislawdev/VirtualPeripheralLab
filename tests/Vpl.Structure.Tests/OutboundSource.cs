using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vpl.Structure.Tests;

/// <summary>
/// The rules for the ways out of this machine that the built files cannot show, read from the source.
///
/// <see cref="OutboundGuards"/> reads what the built assemblies name, and that cannot show where a
/// call goes when the place is a value. WMI reaches another machine through a scope path that names
/// it, over DCOM in ole32, which no register of network types or native imports sees. A started
/// program does whatever it does. Both were read from the source on 2026-12-21 (OBS-126, items 2 and
/// 4): WMI on this machine only, and two tools from the system directory. Until these rules nothing
/// held either. Four rules, each one sentence a reviewer can check by eye:
///
///   1. Every program the storage adapter starts is named, at the call, by a literal from
///      <see cref="ToolsWeStart"/>. A name held in a variable could be anything, so it is refused
///      rather than traced.
///   2. Outside the launch adapter a process starts only inside WindowsStorage.Run - no
///      ProcessStartInfo, Process.Start or new Process anywhere else, so rule 1 cannot be walked
///      around. Which assemblies may start a process at all is ExecutionBoundaryTests.
///   3. Every WMI scope is created from one literal path on this machine (\\.\), and every searcher,
///      class or object asks through a scope held in a variable, never through a path of its own.
///      ConnectionOptions and ManagementPath, the two types that point WMI somewhere else, are not
///      named at all.
///   4. No literal in the product names another machine: one that starts with two backslashes must
///      go on with .\ (a device or namespace on this machine) or ?\ (a path on this machine in its
///      long form). A bare pair of backslashes, which code uses to recognise such a path, names
///      nothing. An interpolated string that puts a value right after the pair names a machine from
///      that value and is refused.
///
/// <b>WHAT THESE DO NOT SEE:</b> a path that comes from outside - a scenario, a launch profile, a
/// folder typed in the window - is a value, not a literal, and stays with OBS-126 item 1. A path
/// assembled from parts in code. A target-typed new() assigned to a scope declared elsewhere. The
/// application under test, which the launch adapter starts on the person's word and is theirs.
/// </summary>
internal static class OutboundSource
{
    /// <summary>The programs the storage adapter starts, each refused unless it is in the system directory.</summary>
    internal static readonly HashSet<string> ToolsWeStart = new(StringComparer.Ordinal) { "iscsicli.exe", "sc.exe" };

    /// <summary>Types that ask WMI a question through a scope.</summary>
    internal static readonly HashSet<string> AsksThroughAScope = new(StringComparer.Ordinal)
    {
        "ManagementObjectSearcher", "ManagementClass", "ManagementObject", "ManagementEventWatcher",
    };

    /// <summary>The types that carry WMI to another machine: its credentials, and a path that can name it.</summary>
    internal static readonly HashSet<string> PointsWmiElsewhere = new(StringComparer.Ordinal) { "ConnectionOptions", "ManagementPath" };

    private const string Starter = "WindowsStorage";
    private const string StartMethod = "Run";
    private const string ScopeType = "ManagementScope";
    private const string ProcessType = "Process";
    private const string StartInfoType = "ProcessStartInfo";
    private const string MachinePrefix = @"\\";
    private const string ValueStandIn = "{value}";

    private static readonly string[] ThisMachine = [@"\\.\", @"\\?\"];

    /// <summary>Every call that starts a tool through the storage adapter's one door.</summary>
    internal static IEnumerable<InvocationExpressionSyntax> ToolStarts(SyntaxNode root) =>
        root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(IsToolStart);

    /// <summary>The tool a call names, when it names one from the list by a literal, or nothing.</summary>
    internal static string? ListedTool(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal
        && literal.IsKind(SyntaxKind.StringLiteralExpression)
        && ToolsWeStart.Contains(literal.Token.ValueText)
            ? literal.Token.ValueText
            : null;

    /// <summary>
    /// Rule 2: a way to start a process, outside the one method allowed to start one. Three shapes, by
    /// what they are rather than by the word: ProcessStartInfo named at all, Process.Start, and a new
    /// Process. A property that happens to be called Process is none of them - measured 2026-12-21,
    /// the first draft matched the word and found four such properties in the product.
    /// </summary>
    internal static IEnumerable<SyntaxNode> ProcessStartsOutsideTheDoor(SyntaxNode root) =>
        root.DescendantNodes().Where(node => StartsAProcess(node) && !InsideTheDoor(node));

    /// <summary>Rule 3: every scope creation, with whether it names this machine by one literal.</summary>
    internal static IEnumerable<(BaseObjectCreationExpressionSyntax Creation, bool Local)> Scopes(SyntaxNode root) =>
        Creations(root, ScopeType).Select(creation => (creation, NamesThisMachineByOneLiteral(creation)));

    /// <summary>Rule 3: every searcher, class or object, with whether it asks through a scope in a variable.</summary>
    internal static IEnumerable<(BaseObjectCreationExpressionSyntax Creation, bool ThroughAScope)> Questions(SyntaxNode root) =>
        root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()
            .Where(creation => CreatedType(creation) is { } type && AsksThroughAScope.Contains(type))
            .Select(creation => (creation, creation.ArgumentList?.Arguments.FirstOrDefault()?.Expression is IdentifierNameSyntax));

    /// <summary>Rule 3: a mention of a type that points WMI at another machine.</summary>
    internal static IEnumerable<SyntaxNode> WmiPointedElsewhere(SyntaxNode root) =>
        root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(name => PointsWmiElsewhere.Contains(name.Identifier.ValueText));

    /// <summary>Rule 4: every literal that starts with two backslashes, with whether it stays on this machine.</summary>
    internal static IEnumerable<(SyntaxNode Literal, string Text, bool Local)> MachinePaths(SyntaxNode root) =>
        root.DescendantNodes()
            .Select(node => (Node: node, Text: LeadingText(node)))
            .Where(found => found.Text is { Length: > 2 } text && text.StartsWith(MachinePrefix, StringComparison.Ordinal))
            .Select(found => (found.Node, found.Text!, ThisMachine.Any(prefix => found.Text!.StartsWith(prefix, StringComparison.Ordinal))));

    private static bool StartsAProcess(SyntaxNode node) => node switch
    {
        IdentifierNameSyntax { Identifier.ValueText: StartInfoType } => true,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Start" } access => RightmostName(access.Expression) == ProcessType,
        ObjectCreationExpressionSyntax creation => RightmostName(creation.Type) == ProcessType,
        _ => false,
    };

    private static bool IsToolStart(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: StartMethod, Expression: IdentifierNameSyntax { Identifier.ValueText: Starter } } => true,
        IdentifierNameSyntax { Identifier.ValueText: StartMethod } => InsideType(call, Starter) && !InsideTheDoor(call),
        _ => false,
    };

    /// <summary>Inside a method called Run of the type WindowsStorage - the door itself, and its forwarding overload.</summary>
    private static bool InsideTheDoor(SyntaxNode node) =>
        node.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { Identifier.ValueText: StartMethod } && InsideType(node, Starter);

    private static bool InsideType(SyntaxNode node, string type) =>
        node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(owner => owner.Identifier.ValueText == type);

    private static IEnumerable<BaseObjectCreationExpressionSyntax> Creations(SyntaxNode root, string type) =>
        root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Where(creation => CreatedType(creation) == type);

    private static bool NamesThisMachineByOneLiteral(BaseObjectCreationExpressionSyntax creation) =>
        creation.ArgumentList?.Arguments is [{ Expression: LiteralExpressionSyntax literal }]
        && literal.IsKind(SyntaxKind.StringLiteralExpression)
        && literal.Token.ValueText.StartsWith(ThisMachine[0], StringComparison.Ordinal);

    /// <summary>
    /// The type an object creation makes: written out, or for a target-typed new(), the type of the
    /// variable, field or property it initialises. Anywhere else a target-typed new() makes a type
    /// syntax alone cannot name, and the rule that reads the result says what follows from that.
    /// </summary>
    private static string? CreatedType(BaseObjectCreationExpressionSyntax creation) => creation switch
    {
        ObjectCreationExpressionSyntax written => RightmostName(written.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } } =>
            RightmostName(declaration.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } } =>
            RightmostName(property.Type),
        _ => null,
    };

    private static string? RightmostName(ExpressionSyntax type) => type switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        NullableTypeSyntax nullable => RightmostName(nullable.ElementType),
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => null,
    };

    /// <summary>
    /// The text a string starts with. For an interpolated string, its first piece of text, and when a
    /// value follows that piece, a stand-in for the value - so a machine named by a value still shows.
    /// </summary>
    private static string? LeadingText(SyntaxNode node) => node switch
    {
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
        InterpolatedStringExpressionSyntax { Contents: [InterpolatedStringTextSyntax first, InterpolationSyntax, ..] } =>
            first.TextToken.ValueText + ValueStandIn,
        InterpolatedStringExpressionSyntax { Contents: [InterpolatedStringTextSyntax first, ..] } => first.TextToken.ValueText,
        _ => null,
    };
}
