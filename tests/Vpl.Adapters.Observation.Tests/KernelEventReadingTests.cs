using System.Runtime.Versioning;
using Vpl.Core.Observation;
using Xunit;

namespace Vpl.Adapters.Observation.Tests;

/// <summary>
/// What the reading says about events that reached this program and were not read. The system's own
/// count never sees them, so this is the only place that can tell.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class KernelEventReadingTests
{
    /// <summary>One more than the queue holds, so exactly one has nowhere to go.</summary>
    private const int OneTooMany = KernelEventReading.QueueCapacity + 1;

    [Fact]
    public void AnEventThatFindsNoRoomIsCountedAndNamed()
    {
        using KernelEventReading reading = NewReading();

        TakeEvents(reading, OneTooMany);
        reading.Start();
        reading.Finish();

        Assert.True(reading.MissedSome);
        Assert.Equal(1, reading.NotRead);
        Assert.Equal("1 events came faster than they could be read.", reading.Problem);
    }

    [Fact]
    public void AReadingWithRoomForEverythingSaysNothing()
    {
        using KernelEventReading reading = NewReading();

        TakeEvents(reading, 1000);
        reading.Start();
        reading.Finish();

        Assert.False(reading.MissedSome);
        Assert.Equal(0, reading.NotRead);
        Assert.Equal(string.Empty, reading.Problem);
    }

    /// <summary>
    /// Whoever asks which files should be on the device waits for this clock to pass the question, so it has to stand
    /// before the first event and to show the last one read, not the last one taken.
    /// </summary>
    [Fact]
    public void AReadingSaysHowFarItHasRead()
    {
        using KernelEventReading reading = NewReading();

        TakeEvents(reading, 3);
        Assert.Equal(long.MinValue, reading.ReadUpTo);

        reading.Start();
        reading.Finish();
        Assert.Equal(3, reading.ReadUpTo);
    }

    /// <summary>A reading nobody decodes yet, so what it takes stays in the queue until it is started.</summary>
    private static KernelEventReading NewReading() =>
        new(new KernelFileJoin(@"\Device\HarddiskVolume7", new MonitorEvidenceBuilder(900)), TimeSpan.FromSeconds(30), (_, _, _) => true);

    /// <summary>Events of a source the decoder does not know, so only the taking and the counting are at work.</summary>
    private static void TakeEvents(KernelEventReading reading, int count)
    {
        for (int taken = 1; taken <= count; taken++)
        {
            var header = new EtwNative.EVENT_HEADER { ProviderId = Guid.Empty, TimeStamp = taken };
            reading.Take(in header, []);
        }
    }
}
