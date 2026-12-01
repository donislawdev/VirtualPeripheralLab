using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// When a path in a field counts as settled, now that no Load button says so (2026-12-01).
/// </summary>
/// <remarks>
/// Each test walks one way a person uses the field and checks the row would read the file
/// exactly as often as they meant it to: once per new path, again on request, never for a field
/// they only passed through.
/// </remarks>
public sealed class PathSettlingTests
{
    private const string Pendrive = @"C:\scenarios\dying-pendrive.yaml";
    private const string WriteError = @"C:\scenarios\write-error-after-1mb.yaml";

    [Fact]
    public void APathTheScreenPutThereIsSettledAlready()
    {
        var settling = new PathSettling();
        settling.SetByTheScreen(Pendrive);

        // The screen reads it itself, so neither the edit it causes nor leaving the field reads it again.
        Assert.False(settling.WaitsAfterEdit(Pendrive));
        Assert.False(settling.Settle(Pendrive, evenIfUnchanged: false));
    }

    [Fact]
    public void ANewPathSettlesOnceAndThenWaitsForTheNextChange()
    {
        var settling = new PathSettling();
        settling.SetByTheScreen(Pendrive);

        Assert.True(settling.WaitsAfterEdit(WriteError));
        Assert.True(settling.Settle(WriteError, evenIfUnchanged: false));

        // The quiet moment and then leaving the field: the second must not read the file twice.
        Assert.False(settling.Settle(WriteError, evenIfUnchanged: false));
        Assert.Equal(WriteError, settling.Settled);
    }

    [Fact]
    public void EnterReadsTheSamePathAgain()
    {
        var settling = new PathSettling();
        settling.SetByTheScreen(Pendrive);

        // How a file edited in another program is read again.
        Assert.True(settling.Settle(Pendrive, evenIfUnchanged: true));
        Assert.True(settling.Settle(Pendrive, evenIfUnchanged: true));
    }

    [Fact]
    public void TypingBackToTheSettledPathWaitsForNothing()
    {
        var settling = new PathSettling();
        settling.SetByTheScreen(Pendrive);

        Assert.True(settling.WaitsAfterEdit(Pendrive + "x"));
        Assert.False(settling.WaitsAfterEdit(Pendrive));
    }

    [Fact]
    public void AnEmptiedFieldIsANewPathAndNullIsEmpty()
    {
        var settling = new PathSettling();
        settling.SetByTheScreen(Pendrive);

        // Emptying the field takes the scenario away, so the screen has to hear about it.
        Assert.True(settling.Settle(string.Empty, evenIfUnchanged: false));
        Assert.False(settling.Settle(null, evenIfUnchanged: false));
    }
}
