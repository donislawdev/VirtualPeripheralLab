using Vpl.Application.Tests.Fakes;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>The numbers behind the drawing on the manual screen.</summary>
public sealed class TrafficHistoryTests
{
    private readonly HeldTime time = new();

    [Fact]
    public void ASecondHoldsWhatWasAddedInIt()
    {
        var history = new TrafficHistory(time);

        time.Pass(0.5);
        Assert.False(history.Take(100, 10));
        time.Pass(0.6);
        Assert.True(history.Take(300, 30));
        time.Pass(1);
        Assert.True(history.Take(350, 30));

        Assert.Equal([new TrafficSecond(300, 30), new TrafficSecond(50, 0)], history.Seconds.TakeLast(2));
        Assert.Equal(new TrafficSecond(350, 30), history.Total);
    }

    [Fact]
    public void AWindowHeldUpLeavesTheSecondsItMissedEmpty()
    {
        var history = new TrafficHistory(time);

        time.Pass(1);
        _ = history.Take(10, 0);
        time.Pass(3);
        _ = history.Take(70, 0);

        Assert.Equal([10, 0, 0, 60], history.Seconds.TakeLast(4).Select(second => second.Written));
    }

    [Fact]
    public void AnHourWithoutALookKeepsAMinute()
    {
        var history = new TrafficHistory(time);

        time.Pass(3600);

        Assert.True(history.Take(5, 0));
        Assert.Equal(TrafficHistory.Length, history.Seconds.Count);
        Assert.Equal(new TrafficSecond(5, 0), history.Last);
    }

    [Theory]
    [InlineData(0, 1024)]
    [InlineData(1024, 1024)]
    [InlineData(1025, 2048)]
    [InlineData(3L << 20, 4L << 20)]
    public void TheTopOfTheDrawingIsNeverUnderTheBusiestSecond(long written, long scale)
    {
        var history = new TrafficHistory(time);

        time.Pass(1);
        _ = history.Take(written, 0);

        Assert.Equal(scale, history.Scale);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData((1L << 20) - 1, "1023 KB")]
    [InlineData(512L << 20, "512 MB")]
    [InlineData(5L << 40, "5120 GB")]
    public void AnAmountReadsAtAGlance(long bytes, string text) => Assert.Equal(text, SizeText.Of(bytes, "en"));

    [Fact]
    public void AnAmountHasTheDecimalSignOfTheLanguage() => Assert.Equal("1,5 KB", SizeText.Of(1536, "pl"));
}
