using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The promise of no network use, held on the source where the built files cannot hold it: the
/// programs the storage adapter starts, and where its WMI questions go. <see cref="OutboundSource"/>
/// has the four rules and what they do not see.
///
/// Every rule is tried twice here: on the product, and on source written for the purpose, where it
/// must accept what it exists to accept and refuse what it exists to refuse. A rule that stopped
/// recognising its shape would otherwise read exactly like a product that has none.
/// </summary>
public sealed class OutboundSourceGuards
{
    /// <summary>
    /// Floors under what the product scan finds. They catch a scan that stopped finding its shape,
    /// not a product that changed. Since 2026-12-22 each tool and each scope is asked for in one
    /// place, so there are three tool starts and two scopes, and those two floors are the counts.
    /// </summary>
    private const int FewestToolStartsSeen = 3;
    private const int FewestScopesSeen = 2;
    private const int FewestLocalPathsSeen = 3;

    private const string ProcessDoorExempt = "src/Vpl.Adapters.Launch/";

    private static readonly Lazy<(string File, SyntaxNode Root)[]> Product = new(() =>
        [.. Sources.Shipped().Select(path => (CodeShape.NameOf(path), CodeShape.TreeOf(path).GetRoot()))]);

    [Fact]
    public void EveryProgramTheStorageAdapterStartsIsNamedFromTheListAtTheCall()
    {
        var starts = Product.Value.SelectMany(file => OutboundSource.ToolStarts(file.Root).Select(call => (file.File, Call: call))).ToArray();
        var unlisted = starts.Where(start => OutboundSource.ListedTool(start.Call) is null).Select(start => Where(start.File, start.Call)).ToArray();
        var named = starts.Select(start => OutboundSource.ListedTool(start.Call)).OfType<string>().ToHashSet(StringComparer.Ordinal);

        Assert.True(starts.Length >= FewestToolStartsSeen, $"The scan found {starts.Length} tool starts - it no longer recognises the call.");
        Assert.True(
            unlisted.Length == 0,
            "These start a program the list does not name, or name it by a value. A program the product starts does " +
            "whatever it does, network included - add it to OutboundSource.ToolsWeStart only as the owner's decision:" +
            Environment.NewLine + string.Join(Environment.NewLine, unlisted));
        Assert.True(
            named.SetEquals(OutboundSource.ToolsWeStart),
            $"The list names {string.Join(", ", OutboundSource.ToolsWeStart.Except(named))}, which no call starts any more. " +
            "Take it off, so the list keeps meaning what the product does.");
    }

    [Fact]
    public void OutsideTheLaunchAdapterAProcessStartsOnlyThroughTheStorageAdaptersOneDoor()
    {
        var outside = Product.Value
            .Where(file => !file.File.StartsWith(ProcessDoorExempt, StringComparison.Ordinal))
            .SelectMany(file => OutboundSource.ProcessStartsOutsideTheDoor(file.Root).Select(node => Where(file.File, node)))
            .ToArray();

        Assert.True(
            outside.Length == 0,
            "These name Process or ProcessStartInfo outside SystemTool.Run, which is the one place the list of " +
            "programs is checked. Go through SystemTool.Run instead:" + Environment.NewLine + string.Join(Environment.NewLine, outside));
    }

    [Fact]
    public void EveryWmiQuestionIsAskedOfThisMachineOnly()
    {
        var scopes = Product.Value.SelectMany(file => OutboundSource.Scopes(file.Root).Select(scope => (file.File, scope.Creation, scope.Local))).ToArray();
        var wrong = scopes.Where(scope => !scope.Local).Select(scope => Where(scope.File, scope.Creation))
            .Concat(Product.Value.SelectMany(file => OutboundSource.Questions(file.Root)
                .Where(question => !question.ThroughAScope).Select(question => Where(file.File, question.Creation))))
            .Concat(Product.Value.SelectMany(file => OutboundSource.WmiPointedElsewhere(file.Root).Select(node => Where(file.File, node))))
            .ToArray();

        Assert.True(scopes.Length >= FewestScopesSeen, $"The scan found {scopes.Length} WMI scopes - it no longer recognises them.");
        Assert.True(
            wrong.Length == 0,
            @"WMI here asks this machine only: a scope from one literal \\.\ path, every question through a scope in a " +
            "variable, and no ConnectionOptions or ManagementPath. These do otherwise:" +
            Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    [Fact]
    public void NoLiteralInTheProductNamesAnotherMachine()
    {
        var paths = Product.Value.SelectMany(file => OutboundSource.MachinePaths(file.Root).Select(path => (file.File, path.Literal, path.Text, path.Local))).ToArray();
        var remote = paths.Where(path => !path.Local).Select(path => $"{Where(path.File, path.Literal)} {path.Text}").ToArray();

        Assert.True(paths.Length >= FewestLocalPathsSeen, $"The scan found {paths.Length} paths starting with two backslashes - it no longer reads literals.");
        Assert.True(
            remote.Length == 0,
            "These literals name another machine, and a file or WMI call on one leaves this machine:" +
            Environment.NewLine + string.Join(Environment.NewLine, remote));
    }

    [Fact]
    public void TheToolRuleTakesAListedLiteralAndRefusesAValueOrAnUnlistedName()
    {
        var root = Parse(
            """
            static class SystemTool
            {
                public static (int, string) Run(string tool, params string[] words) => Run(System.TimeSpan.Zero, tool, words);
                static (int, string) Run(System.TimeSpan limit, string tool, params string[] words) => (0, "");
                static void Ask(string tool) { Run("sc.exe", "query"); Run(tool); Run("powershell.exe"); }
            }

            static class Elsewhere
            {
                static void Go(Command command)
                {
                    SystemTool.Run("iscsicli.exe", "SessionList");
                    SystemTool.Run("curl.exe");
                    System.Threading.Tasks.Task.Run(() => { });
                    command.Run(1);
                }
            }
            """);

        var starts = OutboundSource.ToolStarts(root).ToArray();

        Assert.Equal(5, starts.Length);
        Assert.Equal(["sc.exe", "iscsicli.exe"], starts.Select(OutboundSource.ListedTool).OfType<string>());
        Assert.Equal(["Run(tool)", "Run(\"powershell.exe\")", "SystemTool.Run(\"curl.exe\")"], starts.Where(call => OutboundSource.ListedTool(call) is null).Select(call => call.ToString()));
    }

    [Fact]
    public void TheProcessRuleTakesTheDoorAndRefusesAnyOtherPlace()
    {
        var root = Parse(
            """
            static class SystemTool
            {
                static void Run(string tool) { var info = new ProcessStartInfo(tool); Process.Start(info); }
                static void Sideways() { Process.Start("curl.exe"); }
            }

            static class Elsewhere
            {
                static void Run() { new ProcessStartInfo("x"); }
                static void Other(Launch launch) { new System.Diagnostics.Process(); _ = launch.Process; _ = launch with { Process = null }; }
            }
            """);

        Assert.Equal([4, 9, 10], OutboundSource.ProcessStartsOutsideTheDoor(root).Select(Line));
    }

    [Fact]
    public void TheWmiRuleTakesALocalScopeAndAQuestionThroughItAndRefusesEveryOtherShape()
    {
        var root = Parse(
            """
            static class Wmi
            {
                static void Ask(string path, ObjectQuery query)
                {
                    var here = new ManagementScope(@"\\.\root\cimv2");
                    ManagementScope alsoHere = new(@"\\.\root\Microsoft\Windows\Storage");
                    var there = new ManagementScope(@"\\server\root\cimv2");
                    var unknown = new System.Management.ManagementScope(path);
                    var relative = new ManagementScope("root\\cimv2");
                    var noPath = new ManagementScope();
                    using var through = new ManagementObjectSearcher(here, query);
                    using var own = new ManagementObjectSearcher("SELECT * FROM Win32_Process");
                    var options = new ConnectionOptions();
                }
            }
            """);

        Assert.Equal([true, true, false, false, false, false], OutboundSource.Scopes(root).Select(scope => scope.Local));
        Assert.Equal([true, false], OutboundSource.Questions(root).Select(question => question.ThroughAScope));
        Assert.Single(OutboundSource.WmiPointedElsewhere(root));
    }

    [Fact]
    public void TheMachineRuleTakesThisMachineAndAPrefixCheckAndRefusesAnotherMachine()
    {
        var root = Parse(
            """
            static class Paths
            {
                static void Use(int number, string host)
                {
                    _ = @"\\.\PhysicalDrive0";
                    _ = @"\\?\Volume{0}\";
                    _ = $@"\\.\PhysicalDrive{number}";
                    _ = "\\\\";
                    _ = @"\\server\share";
                    _ = "\\\\server\\share";
                    _ = $@"\\{host}\share";
                    _ = @"C:\Windows";
                }
            }
            """);

        Assert.Equal(
            [(@"\\.\PhysicalDrive0", true), (@"\\?\Volume{0}\", true), (@"\\.\PhysicalDrive{value}", true),
             (@"\\server\share", false), (@"\\server\share", false), (@"\\{value}", false)],
            OutboundSource.MachinePaths(root).Select(path => (path.Text, path.Local)));
    }

    private static string Where(string file, SyntaxNode node) => $"  {file}:{Line(node)}";

    private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    private static SyntaxNode Parse(string text) => CSharpSyntaxTree.ParseText(text, CodeShape.Language).GetRoot();
}
