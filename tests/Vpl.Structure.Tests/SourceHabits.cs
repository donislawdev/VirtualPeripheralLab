using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vpl.Structure.Tests;

/// <summary>
/// The shapes in the source that lose something without a word - a failure, an answer, a thread -
/// read from the syntax tree for the guards that hold where each may stand.
/// </summary>
/// <remarks>
/// Syntax only, so a type is known where it is written and nowhere else. Every guard says what
/// that leaves out of its own sight. Modelled on Better Windows Services, which searches the text
/// for these. The tree is read instead because a search finds the word in a comment too, and
/// misses a call the formatter wrapped onto the next line.
/// </remarks>
internal static class SourceHabits
{
    private const string AsyncSuffix = "Async";

    private static readonly HashSet<string> KeyedByFirstArgument = new(StringComparer.Ordinal)
    {
        "Dictionary", "HashSet", "SortedDictionary", "SortedSet", "ConcurrentDictionary",
    };

    /// <summary>Types that start another thread, or that exist only because there is one.</summary>
    private static readonly HashSet<string> ThreadTypes = new(StringComparer.Ordinal)
    {
        "Thread", "Lock", "Mutex", "Semaphore", "SemaphoreSlim", "ManualResetEvent", "ManualResetEventSlim", "AutoResetEvent",
        "Barrier", "CountdownEvent", "ReaderWriterLockSlim", "SpinLock", "Timer", "PeriodicTimer", "BlockingCollection",
        "ConcurrentDictionary", "ConcurrentBag", "ConcurrentQueue", "ConcurrentStack", "ThreadLocal", "AsyncLocal",
    };

    /// <summary>Types whose static members do the same.</summary>
    private static readonly HashSet<string> ThreadCallers = new(StringComparer.Ordinal)
    {
        "Interlocked", "Volatile", "Monitor", "ThreadPool", "Parallel",
    };

    /// <summary>
    /// Every catch that neither throws nor reads what it caught. A filter does not count as reading:
    /// it narrows what is caught and says nothing about what happens to it. A nested function
    /// belongs to itself, because it runs later or never.
    /// </summary>
    internal static IEnumerable<CatchClauseSyntax> SilentCatches(SyntaxNode root) =>
        root.DescendantNodes().OfType<CatchClauseSyntax>().Where(clause => !Throws(clause.Block) && !ReadsWhatItCaught(clause));

    /// <summary>Every method, local function and event handler that is async and returns nothing, by name.</summary>
    internal static IEnumerable<string> AsyncVoids(SyntaxNode root) =>
        root.DescendantNodes().Select(node => node switch
        {
            MethodDeclarationSyntax method when IsAsync(method.Modifiers) && IsVoid(method.ReturnType) => method.Identifier.ValueText,
            LocalFunctionStatementSyntax local when IsAsync(local.Modifiers) && IsVoid(local.ReturnType) => local.Identifier.ValueText,
            AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression, Right: AnonymousFunctionExpressionSyntax handler } added
                when handler.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) => added.Left + " +=",
            _ => null,
        }).OfType<string>();

    /// <summary>
    /// Work started and left: a call to something named ...Async, Task.Run or StartNew that stands as
    /// a statement of its own, or whose task goes into a discard.
    /// </summary>
    internal static IEnumerable<InvocationExpressionSyntax> AbandonedWork(SyntaxNode root) =>
        root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => AnswerIsDropped(call) && StartsWork(call));

    /// <summary>Whether the file starts a thread, takes a lock or shares state between threads.</summary>
    internal static bool SharesAThread(SyntaxNode root) => root.DescendantNodes().Any(node => node switch
    {
        LockStatementSyntax => true,
        FieldDeclarationSyntax field => field.Modifiers.Any(SyntaxKind.VolatileKeyword) || ThreadTypes.Contains(NameOf(field.Declaration.Type)),
        ObjectCreationExpressionSyntax creation => ThreadTypes.Contains(NameOf(creation.Type)),
        MemberAccessExpressionSyntax access => ThreadCallers.Contains(NameOf(access.Expression))
            || (NameOf(access.Expression) == "Task" && access.Name.Identifier.ValueText is "Run" or "Factory"),
        _ => false,
    });

    /// <summary>The native functions a file declares that return something.</summary>
    internal static IEnumerable<string> NativeFunctionsWithAnAnswer(SyntaxNode root) =>
        root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => !IsVoid(method.ReturnType)
                && method.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => NameOf(attribute.Name) is "DllImport" or "LibraryImport"))
            .Select(method => method.Identifier.ValueText);

    /// <summary>Every call to one of these functions whose answer is dropped, by a discard or by standing alone.</summary>
    internal static IEnumerable<InvocationExpressionSyntax> DroppedAnswers(SyntaxNode root, IReadOnlySet<string> functions) =>
        root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(call => functions.Contains(NameOf(call.Expression)) && AnswerIsDropped(call));

    /// <summary>Every collection keyed by a string that is built without saying how its keys compare.</summary>
    internal static IEnumerable<SyntaxNode> KeysWithNoComparison(SyntaxNode root) =>
        root.DescendantNodes().Where(node => node switch
        {
            ObjectCreationExpressionSyntax creation => IsKeyedByString(creation.Type) && !SaysHowKeysCompare(creation.ArgumentList),
            ImplicitObjectCreationExpressionSyntax created => IsKeyedByString(DeclaredTypeOf(created)) && !SaysHowKeysCompare(created.ArgumentList),
            CollectionExpressionSyntax listed => IsKeyedByString(DeclaredTypeOf(listed)),
            _ => false,
        });

    /// <summary>Every use of Console in a file, as the expression naming its member.</summary>
    internal static IEnumerable<MemberAccessExpressionSyntax> ConsoleUses(SyntaxNode root) =>
        root.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(access => NameOf(access.Expression) == "Console");

    private static bool Throws(BlockSyntax body) =>
        body.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .Any(node => node is ThrowStatementSyntax or ThrowExpressionSyntax);

    private static bool ReadsWhatItCaught(CatchClauseSyntax clause) =>
        clause.Declaration?.Identifier.ValueText is { Length: > 0 } caught
        && clause.Block.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => name.Identifier.ValueText == caught);

    private static bool AnswerIsDropped(InvocationExpressionSyntax call) =>
        call.Parent is ExpressionStatementSyntax or AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" } };

    private static bool StartsWork(InvocationExpressionSyntax call) =>
        NameOf(call.Expression) is { } name
        && (name.EndsWith(AsyncSuffix, StringComparison.Ordinal) || name == "StartNew"
            || (name == "Run" && call.Expression is MemberAccessExpressionSyntax { Expression: var owner } && NameOf(owner) == "Task")
            || (name == "ConfigureAwait" && call.Expression is MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax }));

    private static bool IsAsync(SyntaxTokenList modifiers) => modifiers.Any(SyntaxKind.AsyncKeyword);

    private static bool IsVoid(TypeSyntax type) => type is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword };

    private static bool IsKeyedByString(TypeSyntax? type) => type switch
    {
        NullableTypeSyntax nullable => IsKeyedByString(nullable.ElementType),
        QualifiedNameSyntax qualified => IsKeyedByString(qualified.Right),
        GenericNameSyntax generic => KeyedByFirstArgument.Contains(generic.Identifier.ValueText)
            && generic.TypeArgumentList.Arguments[0] is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.StringKeyword },
        _ => false,
    };

    private static bool SaysHowKeysCompare(ArgumentListSyntax? arguments) =>
        arguments?.Arguments.Any(argument => argument.ToString().Contains("Comparer", StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>The type a value is given by what it initialises, when that is written beside it.</summary>
    private static TypeSyntax? DeclaredTypeOf(ExpressionSyntax value) => value.Parent switch
    {
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } => declaration.Type,
        EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
        _ => null,
    };

    /// <summary>The last name in a type or an expression: Task for System.Threading.Tasks.Task, Run for Task.Run.</summary>
    private static string NameOf(SyntaxNode node) => node switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        NullableTypeSyntax nullable => NameOf(nullable.ElementType),
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };
}
