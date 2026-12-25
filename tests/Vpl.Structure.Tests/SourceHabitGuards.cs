using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Where the product may drop a failure, an answer or a thread. Every place is on a list, so the
/// next one is a decision instead of a habit.
/// </summary>
/// <remarks>
/// Nothing here says a place on a list is wrong. All of them were read on 2026-12-21, and each turns
/// what it drops into something a person sees or argues beside the code why there is nothing to say.
/// What a guard cannot tell is whether the next one does, so it asks. Every list is exact in both
/// directions: a place that is gone comes off, or the list turns into a permission nobody checks.
///
/// WHY THESE. The product promises not to be silent about what it did not do, and it holds a
/// device that has to be let go of whatever happens. A caught failure nobody hears of, a task whose
/// failure nobody reads and a second thread touching a device mid-release each break that without
/// failing a single test.
/// </remarks>
public sealed class SourceHabitGuards
{
    private const string Iscsi = "src/Vpl.Adapters.Iscsi/";
    private const string Observation = "src/Vpl.Adapters.Observation/";
    private const string Storage = "src/Vpl.Adapters.Storage/";
    private const string Cli = "src/Vpl.Cli/";
    private const string Core = "src/Vpl.Core/";
    private const string Gui = "src/Vpl.Gui/";
    private const string Launch = "src/Vpl.Adapters.Launch/";

    /// <summary>Catches that neither throw nor read what they caught, counted file by file.</summary>
    private static readonly Dictionary<string, int> SilentCatches = new(StringComparer.Ordinal)
    {
        [Iscsi + "CommandQueue.cs"] = 1,
        [Iscsi + "DeferredArmingLoop.cs"] = 1,
        [Iscsi + "DeviceConnection.cs"] = 1,
        [Iscsi + "DeviceMountFolder.cs"] = 3,
        [Iscsi + "DeviceServer.cs"] = 1,
        [Iscsi + "IscsiDevice.cs"] = 3,
        [Iscsi + "IscsiDeviceExecutor.cs"] = 2,
        [Iscsi + "MountFolders.cs"] = 1,
        [Iscsi + "NoSpaceBallast.cs"] = 1,
        [Iscsi + "ReconnectCheck.cs"] = 1,
        [Iscsi + "RemovalBlocker.cs"] = 1,
        [Iscsi + "StorageObjects.cs"] = 2,
        [Iscsi + "StorageRescan.cs"] = 1,
        [Iscsi + "SystemTool.cs"] = 2,
        [Iscsi + "VirtualDisk.cs"] = 1,
        [Iscsi + "VolumeFiles.cs"] = 1,
        [Iscsi + "VplScsiTarget.cs"] = 1,
        [Iscsi + "WindowsStorage.cs"] = 5,
        [Launch + "ElevatedRestart.cs"] = 1,
        [Launch + "ProcessLauncher.cs"] = 1,
        [Launch + "ProcessNames.cs"] = 2,
        [Observation + "KernelEventReading.cs"] = 2,
        [Observation + "KernelSession.cs"] = 1,
        [Observation + "MachineRunLock.cs"] = 2,
        [Storage + "AtomicFile.cs"] = 1,
        ["src/Vpl.Application/Sessions/SessionInbox.cs"] = 3,
        [Storage + "ScenarioFile.cs"] = 1,
        [Storage + "ScenarioIntakeReader.cs"] = 1,
        [Cli + "Commands/ScenarioRunCommand.cs"] = 1,
        [Cli + "Messages.cs"] = 1,
        [Cli + "Program.cs"] = 1,
        [Cli + "Terminal/ConsoleNarrator.cs"] = 1,
        [Cli + "Terminal/SessionInput.cs"] = 1,
        [Core + "Runs/LastResort.cs"] = 1,
        [Gui + "App.xaml.cs"] = 1,
        [Gui + "FormHandover.cs"] = 3,
        [Gui + "UiStrings.cs"] = 1,
        [Gui + "Views/CopyButton.xaml.cs"] = 1,
    };

    /// <summary>
    /// Methods that are async and return nothing. A failure leaving one has no caller to reach, so
    /// it goes to the window's last handler, which releases the device, says so and ends the
    /// program. That is an answer only in a window, so only a window may have one, and there only a
    /// handler, whose shape the event dictates. The rest return a task, and DispatcherPost.ReportFailureOf
    /// takes the one a window cannot wait for.
    /// </summary>
    private static readonly Dictionary<string, string[]> AsyncVoids = new(StringComparer.Ordinal)
    {
        [Gui + "Views/CreateDeviceWindow.xaml.cs"] = ["OnPathSettled", "OnCreate"],
        [Gui + "Views/DeviceForm.xaml.cs"] = ["OnScenarioPathSettled"],
        [Gui + "Views/ManualSessionWindow.xaml.cs"] = ["OnCreate"],
        [Gui + "Views/PreviewDeviceWindow.xaml.cs"] = ["OnPathSettled"],
        [Gui + "Views/RunScenarioWindow.xaml.cs"] = ["OnScenarioPathSettled", "OnRun", "OnConfirmStop", "OnSaveReport"],
    };

    /// <summary>
    /// Files where two things can happen at once, and why. A race does not reproduce when asked, so
    /// what can be held is where one is possible at all.
    /// </summary>
    private static readonly Dictionary<string, string> Threads = new(StringComparer.Ordinal)
    {
        [Iscsi + "CommandQueue.cs"] = "commands come from every connection and are carried out on one thread, which a release ends",
        [Iscsi + "DeviceAdmission.cs"] = "the library asks for a session and ends one on threads of its own",
        [Iscsi + "DeviceConnection.cs"] = "one thread reads a connection, another answers on it, and a release or a failed answer closes it from a third",
        [Iscsi + "DevicePresence.cs"] = "a scenario or a release takes the device away while the library's threads still serve commands",
        [Iscsi + "DeviceServer.cs"] = "connections begin and end on threads of their own while the run may be ending the device",
        [Iscsi + "DivergenceRegister.cs"] = "a write reaches the medium on the library's thread while the run's thread gives up the write cache",
        [Iscsi + "FaultArming.cs"] = "a switch that needs a system call is made on a thread of its own, never on the one serving the device",
        [Iscsi + "FaultSwitchboard.cs"] = "writes move the schedule on the library's threads while the run arms, reads and stops it",
        [Iscsi + "LibraryInternals.cs"] = "the count of commands in progress goes up on the thread reading a connection and down on the one carrying them out",
        [Iscsi + "TransferMemory.cs"] = "transfers on several connections count at once, and only the one that crosses the line gives memory back",
        [Iscsi + "VirtualDisk.cs"] = "the device serves reads and writes on the library's threads while the run turns faults on and reads the counters",
        [Iscsi + "VolumeBallast.cs"] = "the thread that finishes a switch lays the ballast while the run may already be giving it back",
        [Iscsi + "VplScsiTarget.cs"] = "commands arrive on the library's threads and the run reads their counters",
        [Iscsi + "WriteBackCache.cs"] = "withheld sectors are written, read and dropped by different commands at once",
        [Launch + "OutputChannel.cs"] = "a channel is read on a thread of its own while the run waits for the end, and the run may leave it before it closes",
        [Launch + "ProcessLauncher.cs"] = "the application's two channels are read on two threads, and a stop comes from a third",
        [Observation + "EtwDeviceWatch.cs"] = "a session asks who uses its device while the last resort may be closing the watch",
        [Observation + "EtwIoMonitor.cs"] = "the last resort may close the monitor while the run asks for its evidence",
        [Observation + "KernelEventReading.cs"] = "events are decoded on a thread of their own, so that the one delivering them never waits",
        [Observation + "KernelSession.cs"] = "Windows delivers events on a thread it keeps until the session ends",
        [Observation + "VolumeNames.cs"] = "a manual session gives the volume its new name while events are being read",
        [Observation + "MachineRunLock.cs"] = "a mutex belongs to the thread that took it, so one thread takes it, holds it and lets it go",
        ["src/Vpl.Application/Devices/KeptBeside.cs"] = "the last resort may close what a use case is just opening beside its device",
        [Core + "Observation/DeviceUse.cs"] = "events are taken on the decoding thread while a session asks what they come to",
        ["src/Vpl.Application/Sessions/SessionInbox.cs"] = "requests come from the keyboard or the window while the session carries out the one before",
        [Cli + "Terminal/SessionInput.cs"] = "nothing can end a read of the keyboard, so it waits on a thread the program may leave behind",
        [Core + "Runs/LastResort.cs"] = "a failure on any thread releases the device another thread is using or still creating",
        [Core + "Runs/RunInterruption.cs"] = "a stop asked for from outside meets the run between two phases",
        [Core + "Runs/SingleRelease.cs"] = "three callers may ask for the one release, and the later ones wait for it",
        [Gui + "ApplicationOutputBuffer.cs"] = "the application's lines arrive on the launcher's threads and the window takes them on its own",
        [Gui + "DeviceCustody.cs"] = "closing the window, pressing Release and a failure elsewhere can all ask at once",
        [Gui + "RunningSession.cs"] = "the session holds its device on a thread of its own while the window asks things of it and closes it",
        [Gui + "ScenarioReading.cs"] = "a scenario is read off the window's thread, one at a time, and dropped when the window has closed",
        [Gui + "Views/CreateDeviceWindow.xaml.cs"] = "creating and releasing a device take seconds, and the window has to keep answering",
        [Gui + "Views/RunScenarioWindow.xaml.cs"] = "a run, a stop and saving a report take seconds, and the window has to keep answering",
    };

    /// <summary>
    /// Native functions whose answer may be dropped, with how many calls do it and why. Windows
    /// reports a refusal only through that answer, so everywhere else it is read.
    /// </summary>
    private static readonly Dictionary<string, (int Calls, string Reason)> DroppedAnswers = new(StringComparer.Ordinal)
    {
        ["FindVolumeClose"] = (2, "gives a search handle back after the answer is already known"),
        ["ControlTraceW"] = (4, "stops an orphan whose name the next start asks for again, and asks three times for events early - they come later without it"),
        ["ProcessTrace"] = (1, "returns when the session ends, and returning before that is itself seen and reported"),
        ["CloseTrace"] = (1, "gives the reading handle back after the session has stopped"),
        ["DwmSetWindowAttribute"] = (2, "colours the title bar, and a Windows that cannot leaves the default one"),
    };

    /// <summary>The floor under the files read. A scan that reads nothing finds nothing.</summary>
    private const int FewestFiles = 150;

    [Fact]
    public void ACatchThatDropsWhatItCaughtIsCounted() => Report(
        "A catch neither throws nor reads what it caught. If the failure still reaches a person, say how beside the catch and raise "
        + "the number here. If it does not, send it somewhere a person sees it. A lower number goes here in the same change:",
        CountProblems(Counted(root => SourceHabits.SilentCatches(root).Count()), SilentCatches));

    [Fact]
    public void AnAsyncMethodThatReturnsNothingStandsOnlyInAWindow() => Report(
        "A method is async and returns nothing, so a failure leaving it has no caller to reach. Return a Task, or put a window's "
        + "handler on the list:",
        SetProblems(Shipped().Select(file => (file.Name, Found: SourceHabits.AsyncVoids(file.Root).ToArray())).Where(file => file.Found.Length > 0)
            .ToDictionary(file => file.Name, file => file.Found, StringComparer.Ordinal), AsyncVoids));

    /// <summary>
    /// No list, because there is no case for it. A task nobody holds takes its failure with it. That
    /// happened in the window's log: measured 2026-12-21, a failure inside a discarded InvokeAsync
    /// never reached the last handler, and DispatcherPost exists since then.
    /// </summary>
    [Fact]
    public void NoWorkIsStartedAndLeft() => Report(
        "Work is started and nobody waits for it, so its failure is lost. Await it, or keep the task and read it. From a window's "
        + "own thread, DispatcherPost.Post reports a failure to the last handler:",
        [.. Shipped().SelectMany(file => SourceHabits.AbandonedWork(file.Root).Select(call => $"  {file.Name}: {call.ToString().ReplaceLineEndings(" ")}"))]);

    [Fact]
    public void TwoThingsHappenAtOnceOnlyWhereItWasDecided() => Report(
        "A file starts a thread, takes a lock or shares state between threads, and is not on the list - or is on it and stopped. "
        + "Say what meets what there, and try it with a test that makes them meet:",
        ListProblems([.. Shipped().Where(file => SourceHabits.SharesAThread(file.Root)).Select(file => file.Name)], Threads.Keys));

    [Fact]
    public void ANativeAnswerIsDroppedOnlyWhereItDecidesNothing()
    {
        HashSet<string> functions = Shipped().SelectMany(file => SourceHabits.NativeFunctionsWithAnAnswer(file.Root)).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, int> dropped = Shipped()
            .SelectMany(file => SourceHabits.DroppedAnswers(file.Root, functions))
            .GroupBy(call => call.Expression.ToString().Split('.')[^1], StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        Assert.True(functions.Count >= 20, $"Only {functions.Count} native functions were found in the product, so this reads the wrong shape.");
        Report(
            "A call into Windows drops its answer, which is the only place a refusal shows. Read it, or say here why it decides nothing:",
            CountProblems(dropped, DroppedAnswers.ToDictionary(entry => entry.Key, entry => entry.Value.Calls, StringComparer.Ordinal)));
    }

    /// <summary>
    /// Windows compares paths and drive letters without case, and the default comparison for a string
    /// key does not. A set of folders left to the default misses the same folder in another spelling.
    /// Not seen: a collection made by ToDictionary or ToHashSet, where the type of the key is not written.
    /// </summary>
    [Fact]
    public void ACollectionKeyedByTextSaysHowItsKeysCompare() => Report(
        "A collection keyed by text does not say how its keys compare. Name the comparer, also when it is the ordinary one:",
        [.. Shipped().SelectMany(file => SourceHabits.KeysWithNoComparison(file.Root).Select(node => $"  {file.Name}: {node.ToString().ReplaceLineEndings(" ")}"))]);

    [Fact]
    public void AListAndTheCodeDisagreeingInEitherDirectionIsNamed()
    {
        var code = new Dictionary<string, int>(StringComparer.Ordinal) { ["same"] = 1, ["more"] = 2, ["new"] = 1 };
        var list = new Dictionary<string, int>(StringComparer.Ordinal) { ["same"] = 1, ["more"] = 1, ["gone"] = 1 };

        Assert.Equal(["  gone: 0 in the code, 1 on the list", "  more: 2 in the code, 1 on the list", "  new: 1 in the code, 0 on the list"], CountProblems(code, list));
        Assert.Equal(["  b: in the code and not on the list", "  c: on the list and no longer in the code"], ListProblems(["a", "b"], ["a", "c"]));
    }

    private static (string Name, Microsoft.CodeAnalysis.SyntaxNode Root)[] Shipped()
    {
        (string, Microsoft.CodeAnalysis.SyntaxNode)[] files =
            [.. Sources.Shipped().Select(path => (CodeShape.NameOf(path), CodeShape.TreeOf(path).GetRoot(TestContext.Current.CancellationToken)))];

        Assert.True(files.Length >= FewestFiles, $"Only {files.Length} source files were read.");
        return files;
    }

    private static Dictionary<string, int> Counted(Func<Microsoft.CodeAnalysis.SyntaxNode, int> count) =>
        Shipped().Select(file => (file.Name, Count: count(file.Root))).Where(file => file.Count > 0)
            .ToDictionary(file => file.Name, file => file.Count, StringComparer.Ordinal);

    private static string[] CountProblems(Dictionary<string, int> code, Dictionary<string, int> list) =>
    [
        .. code.Keys.Union(list.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Where(key => code.GetValueOrDefault(key) != list.GetValueOrDefault(key))
            .Select(key => $"  {key}: {code.GetValueOrDefault(key)} in the code, {list.GetValueOrDefault(key)} on the list"),
    ];

    private static string[] SetProblems(Dictionary<string, string[]> code, Dictionary<string, string[]> list) =>
        ListProblems([.. code.SelectMany(file => file.Value.Select(name => $"{file.Key} {name}"))], list.SelectMany(file => file.Value.Select(name => $"{file.Key} {name}")));

    private static string[] ListProblems(string[] code, IEnumerable<string> list) =>
    [
        .. code.Except(list, StringComparer.Ordinal).Select(key => $"  {key}: in the code and not on the list"),
        .. list.Except(code, StringComparer.Ordinal).Select(key => $"  {key}: on the list and no longer in the code"),
    ];

    private static void Report(string what, string[] problems) =>
        Assert.True(problems.Length == 0, what + Environment.NewLine + string.Join(Environment.NewLine, problems));
}
