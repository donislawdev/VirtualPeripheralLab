using Vpl.Core.Observation;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A watcher that tells what a test makes programs do, and writes its own life into the shared log.</summary>
internal sealed class ScriptedWatcher(EventLog log) : IDeviceWatcher
{
    private readonly EventLog log = log;
    private long errorsSoFar;

    /// <summary>What it answers now.</summary>
    public DeviceUseReading Seen { get; set; } =
        new(IsWatching: true, MissedSome: false, string.Empty, [], [], 0);

    /// <summary>The files programs wrote and did not delete, or null when that is not known.</summary>
    public IReadOnlyList<string>? Expected { get; set; } = [];

    /// <summary>What programs met that nobody hears of until the watch catches up.</summary>
    public DeviceTrouble? StillOnTheWay { get; set; }

    /// <summary>The volumes it was told to listen to, in order.</summary>
    public List<string?> Followed { get; } = [];

    /// <summary>The files it was told are gone.</summary>
    public List<string> Forgotten { get; } = [];

    /// <summary>A program meets an error, or meets the same one again.</summary>
    /// <param name="trouble">The error. Its place among the others is worked out here.</param>
    public void Meets(DeviceTrouble trouble)
    {
        Seen = Seen with
        {
            Troubles =
            [
                .. Seen.Troubles.Where(known => known.Number != trouble.Number),
                trouble with { Latest = ++errorsSoFar },
            ],
        };
    }

    /// <summary>A program is told after all, so what it did not know is taken off the list.</summary>
    /// <param name="number">Which error.</param>
    public void TakesBack(int number) =>
        Seen = Seen with { Troubles = [.. Seen.Troubles.Where(known => known.Number != number)] };

    /// <inheritdoc/>
    public void Prepare() => log.Add("watch:prepare");

    /// <inheritdoc/>
    public IDeviceWatch Watch(string? volumeDeviceName)
    {
        log.Add("watch:start");
        Followed.Add(volumeDeviceName);
        return new Watching(this);
    }

    private sealed class Watching(ScriptedWatcher owner) : IDeviceWatch
    {
        public void Follow(string? volumeDeviceName)
        {
            owner.log.Add("watch:follow");
            owner.Followed.Add(volumeDeviceName);
        }

        public DeviceUseReading Read() => owner.Seen;

        public void CatchUp()
        {
            if (owner.StillOnTheWay is { } late)
            {
                owner.StillOnTheWay = null;
                owner.Meets(late);
            }
        }

        public IReadOnlyList<string>? FilesThatShouldBeThere()
        {
            owner.log.Add("watch:expected");
            return owner.Expected;
        }

        public void Forget(IReadOnlyCollection<string> gone) => owner.Forgotten.AddRange(gone);

        public void Dispose() => owner.log.Add("watch:dispose");
    }
}
