using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>The application's output on its way to the screen: whole lines, newest kept, the rest counted.</summary>
public sealed class ApplicationOutputBufferTests
{
    [Fact]
    public void LinesArriveWholeAndInOrder()
    {
        using var buffer = new ApplicationOutputBuffer(capacity: 10);

        buffer.WriteLine("first");
        buffer.Write("sec");
        buffer.Write("ond\r\n");
        buffer.WriteLine("third");

        (var lines, long dropped) = buffer.Take();

        Assert.Equal(new[] { "first", "second", "third" }, lines);
        Assert.Equal(0, dropped);
    }

    /// <summary>
    /// 🔴 Over capacity the oldest go and are counted, so the log can say how much it did not show.
    /// </summary>
    [Fact]
    public void OnlyTheNewestAreKeptAndTheRestAreCounted()
    {
        using var buffer = new ApplicationOutputBuffer(capacity: 3);

        foreach (string line in new[] { "1", "2", "3", "4", "5" })
        {
            buffer.WriteLine(line);
        }

        (var lines, long dropped) = buffer.Take();
        Assert.Equal(new[] { "3", "4", "5" }, lines);
        Assert.Equal(2, dropped);

        // Taken means taken: the next look starts from nothing.
        (var again, long droppedAgain) = buffer.Take();
        Assert.Empty(again);
        Assert.Equal(0, droppedAgain);
    }

    [Fact]
    public void ALineStillBeingWrittenWaitsUntilTheRunIsOver()
    {
        using var buffer = new ApplicationOutputBuffer(capacity: 10);
        buffer.Write("no newline yet");

        Assert.Empty(buffer.Take().Lines);
        Assert.Equal(new[] { "no newline yet" }, buffer.Take(includeUnfinished: true).Lines);
    }
}
