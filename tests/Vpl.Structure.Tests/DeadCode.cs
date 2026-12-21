using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Vpl.Tests;

namespace Vpl.Structure.Tests;

/// <summary>
/// Finds code in the product that nothing alive reaches any more.
///
/// Added 2026-12-21 on the owner's decision, taken from Better Windows Services, which took the
/// method from two other projects. A test is not a consumer, and life spreads from roots to a fixed
/// point, so two definitions that only name each other are both found. Three details matter:
///
///   - <b>Definitions and mentions come from the syntax tree</b>, not from lines, so a constructor is
///     not taken for a definition and a mention is credited to the definition it stands inside.
///   - <b>A comment is NOT life.</b> Prose still naming a symbol does not keep it, and neither does a
///     doc-comment reference - a comment describing a caller that has gone is exactly the leftover
///     this exists to find.
///   - <b>Only names that can be references count</b> - never the name a declaration introduces.
///
/// <b>WHAT THIS DOES NOT SEE, said before anybody trusts a green run:</b>
///
///   - Names, not symbols. A member called Status survives on any other Status in the tree. That is
///     the safe direction - a miss leaves dead code, it never accuses living code.
///   - Anything reached by a string - reflection, a binding path assembled in code.
///   - Overrides, explicit interface members, bodyless methods (native declarations among them) and
///     the names in CalledByContract, as definitions of their own - something else calls them by
///     their place. Their bodies still count, credited to the type that holds them.
///   - Fields of a struct laid out for a native call. Each holds a place Windows reads or writes, so
///     none is a definition - measured 2026-12-21: seventy-odd such fields in EtwNative read as dead.
///   - Definitions under tests/.
///
/// <b>A WPF attached property used only from markup is handled</b>, because markup spells it
/// Owner.Name and never GetName, SetName or NameProperty: a markup word after a dot keeps all three
/// alive. Measured 2026-12-21: four owners in the window (ButtonLook, VerdictLook, WheelHandover,
/// WindowSizing) read as dead without it.
///
/// <b>A class that only holds extension methods is handled</b>, because a call to one spells the
/// method and never the class: an extension method that is alive keeps the class it stands in.
/// </summary>
internal static class DeadCode
{
    /// <summary>A mention from product code outside any definition, or from markup. Life starts here.</summary>
    internal const int Root = -1;

    /// <summary>A mention from a test. Read, recorded, and never counted as life.</summary>
    internal const int Test = -2;

    /// <summary>
    /// Members the language or the framework reaches by contract, so no line in the product names
    /// them. Exact names rather than a pattern, so a future member cannot slip in by being called
    /// something similar. Each one is here because a construct reaches it without spelling it:
    ///
    ///   Convert, ConvertBack   a binding calls them on a converter named in markup.
    ///   GetErrors, HasErrors   INotifyDataErrorInfo, which a class carries whole or not at all.
    ///   Dispose, DisposeAsync  a using statement calls them.
    ///   GetEnumerator          a foreach calls it.
    ///   GetAwaiter             an await calls it.
    ///   Deconstruct            a deconstructing assignment calls it.
    ///   Main                   the runtime calls a program's entry point - and names the type holding it,
    ///                          which DeadCodeScan.MentionEntryPoints records. Both programs here start
    ///                          in a Main of their own.
    /// </summary>
    internal static readonly HashSet<string> CalledByContract = new(StringComparer.Ordinal)
    {
        "Convert", "ConvertBack", "GetErrors", "HasErrors", "Dispose", "DisposeAsync", "GetEnumerator", "GetAwaiter", "Deconstruct",
        "Main",
    };

    /// <summary>A static method called Main - what the runtime starts a program from.</summary>
    internal static bool IsEntryPoint(MethodDeclarationSyntax method) =>
        method.Identifier.ValueText == "Main" && method.Modifiers.Any(SyntaxKind.StaticKeyword);

    /// <summary>A method called as if it belonged to its first argument.</summary>
    internal static bool IsExtension(MethodDeclarationSyntax method) =>
        method.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) is true;

    /// <summary>
    /// The pure half: life spreads from the roots to a fixed point, and whatever it never reaches is
    /// returned by index.
    ///
    /// <b>From the roots, not from the leaves, and the direction is the whole point.</b> Crossing out
    /// what has no living mention handles a chain but not a cycle: two methods naming only each other
    /// each see one mention and both survive for ever. Spreading from roots finds the cycle. A test
    /// site is never a root, and a definition naming itself is recursion, not life.
    /// </summary>
    internal static int[] Unreached(IReadOnlyList<string> names, IReadOnlyDictionary<string, List<int>> sites)
    {
        var alive = names.Select(name => SitesOf(sites, name).Contains(Root)).ToArray();
        var grew = true;
        while (grew)
        {
            grew = false;
            for (var index = 0; index < names.Count; index++)
            {
                if (!alive[index] && SitesOf(sites, names[index]).Any(site => site >= 0 && site != index && alive[site]))
                {
                    alive[index] = true;
                    grew = true;
                }
            }
        }

        return [.. Enumerable.Range(0, names.Count).Where(index => !alive[index])];
    }

    /// <summary>The name a node introduces, when it is a definition this scan follows, or nothing.</summary>
    internal static string? NameOf(SyntaxNode node) => node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
        VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax { Parent: TypeDeclarationSyntax holder } } when HasLayout(holder) => null,
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } field => field.Identifier.ValueText,
        EnumMemberDeclarationSyntax member => member.Identifier.ValueText,
        MemberDeclarationSyntax member when !AnswersSomebodyElse(member) => MemberName(member),
        _ => null,
    };

    /// <summary>How a definition is named in a message and on the list of exceptions: its type, then itself.</summary>
    internal static string KeyOf(SyntaxNode node, string name) => node switch
    {
        BaseTypeDeclarationSyntax type => Naming.TypeOf(type),
        _ when node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault() is { } owner => $"{Naming.TypeOf(owner)}.{name}",
        _ => name,
    };

    /// <summary>
    /// The three names a WPF attached property is made of, for the one name markup spells. Markup
    /// writes <c>Owner.Name</c>, and the property itself is <c>NameProperty</c> with its accessors
    /// <c>GetName</c> and <c>SetName</c> - none of which markup ever spells out.
    /// </summary>
    internal static IEnumerable<string> AttachedPropertyParts(string name) => ["Get" + name, "Set" + name, name + "Property"];

    /// <summary>
    /// A type laid out field by field for a native call. Every field holds a place Windows reads or
    /// writes, so a field nothing in our code names is not dead - removing it would move every field
    /// after it.
    /// </summary>
    private static bool HasLayout(TypeDeclarationSyntax type) =>
        type.AttributeLists.SelectMany(list => list.Attributes)
            .Any(attribute => attribute.Name.ToString().Split('.')[^1] is "StructLayout" or "StructLayoutAttribute");

    private static string? MemberName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        EventDeclarationSyntax @event => @event.Identifier.ValueText,
        _ => null,
    };

    /// <summary>
    /// A member somebody else calls by its place rather than by its name: an override, an explicit
    /// interface member, a method with no body (abstract, an interface's own, a partial or native
    /// declaration), and the contract names above. Its body still counts - a mention inside it is
    /// credited to the type that holds it.
    /// </summary>
    private static bool AnswersSomebodyElse(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.OverrideKeyword)
        || member is BasePropertyDeclarationSyntax { ExplicitInterfaceSpecifier: not null }
        || member is MethodDeclarationSyntax method && Unnamed(method)
        || CalledByContract.Contains(MemberName(member) ?? string.Empty);

    private static bool Unnamed(MethodDeclarationSyntax method) =>
        method.ExplicitInterfaceSpecifier is not null || method is { Body: null, ExpressionBody: null };

    private static IEnumerable<int> SitesOf(IReadOnlyDictionary<string, List<int>> sites, string name) =>
        sites.TryGetValue(name, out var found) ? found : [];
}

/// <summary>One definition the scan follows.</summary>
internal sealed record Definition(string Key, string Name, string File, int Line, SyntaxNode Node)
{
    internal string Where => $"{Key} ({File}:{Line})";
}

/// <summary>
/// One reading of the product: every definition, and every place each name is mentioned from.
/// Built from syntax roots and markup text rather than from paths, so the tests of the scan itself
/// can hand it three lines of source instead of the tree.
/// </summary>
internal sealed class DeadCodeScan
{
    private static readonly Regex Word = new("[A-Za-z_][A-Za-z0-9_]*", RegexOptions.None, RegexLimit.Time);

    private readonly List<Definition> _definitions = [];
    private readonly Dictionary<SyntaxNode, int> _index = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _sites = new(StringComparer.Ordinal);

    private DeadCodeScan()
    {
    }

    internal IReadOnlyList<Definition> Definitions => _definitions;

    internal int FilesRead { get; private set; }

    internal static DeadCodeScan Of(
        IEnumerable<(string File, SyntaxNode Root)> product, IEnumerable<SyntaxNode> tests, IEnumerable<string> markup)
    {
        var scan = new DeadCodeScan();
        var shipped = product.ToList();
        shipped.ForEach(file => scan.Define(file.File, file.Root));
        shipped.ForEach(file => scan.Mention(file.Root, fromTests: false));
        shipped.ForEach(file => scan.MentionEntryPoints(file.Root));
        shipped.ForEach(file => scan.MentionExtensionHolders(file.Root));
        foreach (var root in tests)
        {
            scan.Mention(root, fromTests: true);
        }

        foreach (var text in markup)
        {
            scan.MentionWords(text);
        }

        return scan;
    }

    /// <summary>
    /// Every definition nothing alive reaches, once per name and place - the outermost only, so a dead
    /// type is one finding rather than one per member.
    /// </summary>
    internal IReadOnlyList<Definition> Unreached()
    {
        var dead = DeadCode.Unreached([.. _definitions.Select(definition => definition.Name)], _sites).ToHashSet();

        return [.. _definitions
            .Where((definition, index) => dead.Contains(index) && !InsideOneOf(definition, dead))
            .DistinctBy(definition => definition.Key)];
    }

    /// <summary>Whether a test names this definition - for the message, which is worded differently.</summary>
    internal bool NamedByTests(Definition definition) =>
        _sites.TryGetValue(definition.Name, out var sites) && sites.Contains(DeadCode.Test);

    private void Define(string file, SyntaxNode root)
    {
        foreach (var node in root.DescendantNodes())
        {
            if (DeadCode.NameOf(node) is { } name)
            {
                _index[node] = _definitions.Count;
                _names.Add(name);
                _definitions.Add(new Definition(DeadCode.KeyOf(node, name), name, file, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, node));
            }
        }
    }

    /// <summary>
    /// Every name the code can use as a reference - a simple name, never the one a declaration
    /// introduces, and never inside a comment or a doc-comment reference, which are trivia.
    /// </summary>
    private void Mention(SyntaxNode root, bool fromTests)
    {
        FilesRead++;
        foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var site = fromTests ? DeadCode.Test : SiteOf(name);
            Add(name.Identifier.ValueText, site);

            // [Obsolete] names ObsoleteAttribute. The language drops the suffix, so this puts it back.
            if (name.FirstAncestorOrSelf<AttributeSyntax>() is { } attribute && attribute.Name.Span.Contains(name.Span))
            {
                Add(name.Identifier.ValueText + "Attribute", site);
            }
        }
    }

    /// <summary>
    /// The runtime names the type holding a program's entry point, and nothing in the source does - so
    /// that type is mentioned from a root here, and what Main calls is alive through it.
    /// </summary>
    private void MentionEntryPoints(SyntaxNode root)
    {
        var holders = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(DeadCode.IsEntryPoint)
            .Select(method => method.Parent)
            .OfType<BaseTypeDeclarationSyntax>();

        foreach (var holder in holders)
        {
            Add(holder.Identifier.ValueText, DeadCode.Root);
        }
    }

    /// <summary>
    /// A call to an extension method spells the method and never the class holding it, so the class
    /// is mentioned here from its own method: alive while one of them is, and dead with the last.
    /// </summary>
    private void MentionExtensionHolders(SyntaxNode root)
    {
        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(DeadCode.IsExtension))
        {
            if (method.Parent is BaseTypeDeclarationSyntax holder && _index.TryGetValue(method, out var index))
            {
                Add(holder.Identifier.ValueText, index);
            }
        }
    }

    /// <summary>
    /// Markup names code by bindings, handlers and types, and every word of it counts as a root. A
    /// word after a dot may be an attached property, which markup spells by its short name only.
    /// </summary>
    private void MentionWords(string text)
    {
        FilesRead++;
        foreach (Match word in Word.Matches(text))
        {
            Add(word.Value, DeadCode.Root);
            if (word.Index > 0 && text[word.Index - 1] == '.')
            {
                foreach (var part in DeadCode.AttachedPropertyParts(word.Value))
                {
                    Add(part, DeadCode.Root);
                }
            }
        }
    }

    /// <summary>The definition a mention stands inside, or a root when it stands inside none.</summary>
    private int SiteOf(SyntaxNode mention) =>
        mention.Ancestors().Select(ancestor => _index.TryGetValue(ancestor, out var index) ? index : DeadCode.Root)
            .FirstOrDefault(index => index != DeadCode.Root, DeadCode.Root);

    private bool InsideOneOf(Definition definition, HashSet<int> dead) =>
        definition.Node.Ancestors().Any(ancestor => _index.TryGetValue(ancestor, out var index) && dead.Contains(index));

    private void Add(string name, int site)
    {
        if (!_names.Contains(name))
        {
            return;
        }

        if (!_sites.TryGetValue(name, out var sites))
        {
            _sites[name] = sites = [];
        }

        sites.Add(site);
    }
}
