using System.IO;
using System.Linq;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// The two properties that decide whether a failure leaves a device attached.
/// </summary>
/// <remarks>
/// 🔴 READ AS SOURCE TEXT, AND THAT IS A COMPROMISE RATHER THAN A PREFERENCE. The
/// behaviour these describe lives in window lifetime events - a close being cancelled, a
/// handler firing on a thread nobody owns - and reaching it from a test means building a
/// real window, on a real dispatcher, whose create button reaches a real machine. This
/// project has already paid once for a test suite that could touch storage, and the
/// price was eight real devices.
///
/// So the proof of the behaviour is a SCREENSHOT, per rule 13 section 8, and these two
/// guards pin the structural facts a screenshot cannot show: that the console is not
/// being written to by a program with no console, and that a failure nobody catches has
/// somewhere to arrive. Both were false before this slice, and both are exactly what the
/// external audit found as S-09 and S-38.
///
/// ⚠️ A TEXT GUARD IS WEAKER THAN A BEHAVIOURAL ONE and it is worth saying which way. It
/// cannot tell a handler that works from one that is wired and empty. It can tell a
/// handler that exists from one that does not, and the defect it was written for was the
/// second kind: there was no DispatcherUnhandledException anywhere in this project.
/// </remarks>
public sealed class UnattendedFailureTests
{
    /// <summary>
    /// 🔴 NOTHING IN THE INTERFACE WRITES TO A CONSOLE IT DOES NOT HAVE.
    /// </summary>
    /// <remarks>
    /// This project builds the interface as WinExe, so a copy started from the file
    /// manager has no console at all. The create screen used to report what it could not
    /// tidy up to the diagnostic channel, under a comment arguing that writing to a
    /// closing window would be silence - and then writing somewhere quieter still.
    ///
    /// The repair removed the premise rather than the sentence: the window no longer
    /// closes first. This guard is what stops the channel coming back.
    /// </remarks>
    [Fact]
    public void NoScreenReportsAnythingToAConsoleThisProgramDoesNotHave()
    {
        var offenders = new List<string>();

        foreach (string path in InterfaceSources())
        {
            string text = File.ReadAllText(path);

            // Console.Error and Console.Out both, and Console.Write on its own, because
            // the failure is the channel rather than any particular member of it.
            if (text.Contains("Console.", StringComparison.Ordinal))
            {
                offenders.Add(Path.GetFileName(path));
            }
        }

        Assert.True(
            offenders.Count == 0,
            "The interface writes to a console it does not have when started from the "
            + "file manager, so whatever it says there is said to nobody: "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// 🔴 A FAILURE NOBODY CATCHES HAS SOMEWHERE TO ARRIVE, ON BOTH THREADS.
    /// </summary>
    /// <remarks>
    /// Two handlers rather than one, because they see different failures. The dispatcher
    /// handler sees the interface thread. Creating a device runs off it, so a failure
    /// escaping there arrives at the runtime's handler instead - and that is the very
    /// path that holds a device while it runs.
    /// </remarks>
    [Fact]
    public void AFailureOnEitherThreadReachesAHandlerRatherThanEndingTheProcessQuietly()
    {
        string app = File.ReadAllText(
            Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "App.xaml.cs"));

        Assert.Contains("DispatcherUnhandledException", app, StringComparison.Ordinal);
        Assert.Contains("AppDomain.CurrentDomain.UnhandledException", app, StringComparison.Ordinal);

        // 🔴 AND IT REACHES THE RELEASE, not only a message. Reporting a crash while
        // leaving the disk attached would be the same silence in a louder voice. The whole
        // statement rather than the call, because since W12 the session handler calls it too
        // and a bare call would be found there after this one was gone.
        Assert.Contains(
            "IReadOnlyList<string> release = LastResort.Release();", app, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 A CLOSE THAT SKIPS THE CANCELLABLE EVENT STILL PUTS THE DEVICE DOWN - W12, OBS-83.
    /// </summary>
    /// <remarks>
    /// The WPF documentation says it plainly: an application shutdown ignores the cancel,
    /// and a session ending raises no Closing at all. Until W12 the window then withdrew the
    /// last resort and disposed the executor, which logs nothing out. Two facts pinned here:
    /// the session handler reaches the release, and the closed handler releases BEFORE it
    /// lets go of anything - the order is the whole repair.
    /// </remarks>
    [Fact]
    public void ACloseThatSkipsTheCancellableEventStillPutsTheDeviceDown()
    {
        string app = File.ReadAllText(
            Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "App.xaml.cs"));

        Assert.Contains(
            "SessionEnding += (_, _) => _ = LastResort.Release();", app, StringComparison.Ordinal);

        string window = CreateWindowSource();
        int start = window.IndexOf("protected override void OnClosed", StringComparison.Ordinal);
        Assert.True(start >= 0, "The create screen has no closed handler to read.");

        string closed = window[start..];
        int release = closed.IndexOf("_custody.Release()", StringComparison.Ordinal);
        int forget = closed.IndexOf("LastResort.Forget()", StringComparison.Ordinal);
        int dispose = closed.IndexOf("executor.Dispose()", StringComparison.Ordinal);

        Assert.True(
            release >= 0 && forget > release && dispose > release,
            "The closed handler must release what is still held before it withdraws the last "
            + $"resort or disposes the executor (release at {release}, forget at {forget}, "
            + $"dispose at {dispose}).");
    }

    /// <summary>The device is held on the thread that made it, not after the window hears about it.</summary>
    /// <remarks>
    /// Between the executor answering and the continuation on the interface thread there
    /// used to be a moment with a device attached and no last resort. The custody tests
    /// prove Hold registers it; this pins that the window calls Hold inside the work.
    /// </remarks>
    [Fact]
    public void TheCreateScreenHoldsTheDeviceOnTheThreadThatMadeIt()
    {
        string window = CreateWindowSource();
        int work = window.IndexOf("await Task.Run(() =>", StringComparison.Ordinal);
        Assert.True(work >= 0, "The create screen no longer runs creating as a block of work.");

        int end = window.IndexOf("});", work, StringComparison.Ordinal);
        string block = window[work..end];

        Assert.Contains("executor.Create(device)", block, StringComparison.Ordinal);
        Assert.Contains("custody.Hold(", block, StringComparison.Ordinal);
    }

    private static string CreateWindowSource() =>
        File.ReadAllText(Path.Combine(
            ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Views", "CreateDeviceWindow.xaml.cs"));

    /// <summary>
    /// The screen releases while it is still on screen, rather than after it is gone.
    /// </summary>
    /// <remarks>
    /// The close being cancellable is the whole of the S-38 repair. Releasing in the
    /// closed event, where the old code did it, means there is no longer anywhere to put
    /// the answer.
    /// </remarks>
    [Fact]
    public void TheScreenThatHoldsADeviceReleasesBeforeItLetsTheCloseThrough()
    {
        string window = File.ReadAllText(Path.Combine(
            ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Views", "CreateDeviceWindow.xaml.cs"));

        Assert.Contains("protected override void OnClosing", window, StringComparison.Ordinal);
        Assert.Contains("e.Cancel = true", window, StringComparison.Ordinal);

        // And the work leaves the interface thread, which is the other half of S-09.
        Assert.Contains("await Task.Run", window, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 THE FLOOR. A guard that read nothing finds nothing wrong.
    /// </summary>
    /// <remarks>
    /// Measured in this project four separate times: an empty set has no violations, so
    /// a search that reached the wrong directory reports success. The count is asserted
    /// as a floor rather than an equality because interface sources are added often and
    /// an equality here would be a second copy of the file list.
    /// </remarks>
    [Fact]
    public void TheGuardReadRealInterfaceSourcesBeforeFindingNothingWrong()
    {
        string[] sources = InterfaceSources();

        Assert.True(
            sources.Length >= 5,
            $"Only {sources.Length} interface sources were found, so these guards are "
            + "judging a directory they did not read.");

        // The one file every one of these guards depends on being reachable.
        Assert.Contains(
            sources,
            path => string.Equals(Path.GetFileName(path), "App.xaml.cs", StringComparison.Ordinal));
    }

    private static string[] InterfaceSources()
    {
        string root = Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui");

        return [.. Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))];
    }
}
