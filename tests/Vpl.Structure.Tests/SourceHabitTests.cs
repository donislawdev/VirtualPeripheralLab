using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Tries every shape <see cref="SourceHabits"/> looks for on source written for the purpose. The
/// guards that use them find nothing new in a healthy tree, so this is what shows they still can.
/// </summary>
public sealed class SourceHabitTests
{
    [Theory]
    [InlineData("try { } catch (System.IO.IOException) { }", 1)]
    [InlineData("try { } catch { return; }", 1)]
    [InlineData("try { } catch (System.Exception e) when (e is System.IO.IOException) { return; }", 1)]
    [InlineData("try { } catch (System.IO.IOException) { System.Action later = () => throw new System.Exception(); }", 1)]
    [InlineData("try { } catch (System.IO.IOException e) { Report(e); }", 0)]
    [InlineData("try { } catch (System.IO.IOException e) { Later(() => Report(e.Message)); }", 0)]
    [InlineData("try { } catch (System.IO.IOException) { throw; }", 0)]
    [InlineData("try { } catch { throw new System.InvalidOperationException(); }", 0)]
    public void ACatchIsSilentWhenItNeitherThrowsNorReadsWhatItCaught(string body, int expected) =>
        Assert.Equal(expected, SourceHabits.SilentCatches(Method(body)).Count());

    [Theory]
    [InlineData("SaveAsync();", 1)]
    [InlineData("_ = SaveAsync();", 1)]
    [InlineData("_ = window.Dispatcher\n    .InvokeAsync(Refresh);", 1)]
    [InlineData("Task.Run(Work);", 1)]
    [InlineData("_ = System.Threading.Tasks.Task\n    .Run(Work);", 1)]
    [InlineData("SaveAsync().ConfigureAwait(false);", 1)]
    [InlineData("await SaveAsync().ConfigureAwait(true);", 0)]
    [InlineData("Task kept = Task.Run(Work);", 0)]
    [InlineData("_ = set.Add(1);", 0)]
    [InlineData("run.Run(Work);", 0)]
    public void WorkIsAbandonedWhenNobodyHoldsItsTask(string body, int expected) =>
        Assert.Equal(expected, SourceHabits.AbandonedWork(Method(body)).Count());

    [Fact]
    public void AnAsyncMethodThatReturnsNothingIsNamed()
    {
        SyntaxNode root = Parse("""
            class C
            {
                async void Handler() { }
                async System.Threading.Tasks.Task Fine() { async void Inner() { } }
                void Wire() { button.Click += async (_, _) => await Fine(); button.Click += Handler; }
            }
            """);

        Assert.Equal(["Handler", "Inner", "button.Click +="], SourceHabits.AsyncVoids(root));
    }

    [Theory]
    [InlineData("lock (gate) { }")]
    [InlineData("var worker = new System.Threading.Thread(Work);")]
    [InlineData("Interlocked.Increment(ref count);")]
    [InlineData("var held = Task\n    .Run(Work);")]
    [InlineData("var held = Task.Factory.StartNew(Work);")]
    public void AFileThatSharesAThreadIsSeen(string body) => Assert.True(SourceHabits.SharesAThread(Method(body)));

    [Theory]
    [InlineData("class C { volatile bool stopped; }", true)]
    [InlineData("class C { readonly Lock gate = new(); }", true)]
    [InlineData("class C { Task Run() => run.Run(); /* Task.Run, lock (x) */ }", false)]
    [InlineData("class C { async Task M() => await Task.Delay(1); }", false)]
    public void AFieldThatSharesAThreadIsSeenAndAWordIsNot(string source, bool expected) =>
        Assert.Equal(expected, SourceHabits.SharesAThread(Parse(source)));

    [Fact]
    public void ANativeAnswerIsDroppedByADiscardOrByStandingAlone()
    {
        SyntaxNode root = Parse("""
            class C
            {
                [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
                [LibraryImport("kernel32.dll")] static partial uint Ask();
                [DllImport("kernel32.dll")] static extern void Sleep(uint ms);
                void M() { CloseHandle(1); _ = Ask(); Sleep(1); if (CloseHandle(2)) { } uint kept = Ask(); }
            }
            """);
        HashSet<string> functions = SourceHabits.NativeFunctionsWithAnAnswer(root).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(["Ask", "CloseHandle"], functions.Order(StringComparer.Ordinal));
        Assert.Equal(["CloseHandle(1)", "Ask()"], SourceHabits.DroppedAnswers(root, functions).Select(call => call.ToString()));
    }

    [Theory]
    [InlineData("var a = new Dictionary<string, int>();", 1)]
    [InlineData("HashSet<string> a = [];", 1)]
    [InlineData("HashSet<string>? a = new(other);", 1)]
    [InlineData("var a = new HashSet<string>(other);", 1)]
    [InlineData("var a = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);", 0)]
    [InlineData("HashSet<string> a = new(comparer);", 0)]
    [InlineData("var a = new Dictionary<int, string>();", 0)]
    [InlineData("List<string> a = [];", 0)]
    public void StringKeysWithNoComparisonAreSeen(string body, int expected) =>
        Assert.Equal(expected, SourceHabits.KeysWithNoComparison(Method(body)).Count());

    [Fact]
    public void EveryUseOfTheConsoleIsSeen() =>
        Assert.Equal(["Console.Out", "System.Console.WriteLine"], SourceHabits.ConsoleUses(Method("Show(Console.Out); System.Console.WriteLine(1); screen.Out.Flush();")).Select(use => use.ToString()));

    private static SyntaxNode Method(string body) => Parse($"class C {{ async System.Threading.Tasks.Task M() {{ {body} }} }}");

    private static SyntaxNode Parse(string source)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, CodeShape.Language, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(tree.GetDiagnostics(TestContext.Current.CancellationToken));
        return tree.GetRoot(TestContext.Current.CancellationToken);
    }
}
