using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core.Observation;

namespace Vpl.Application.Sessions;

/// <summary>Which programs use the device of a manual session, what goes wrong for them, and which of their files are lost.</summary>
/// <param name="voice">Says it.</param>
/// <param name="held">The device.</param>
/// <param name="watch">What Windows tells, or null when the process is ending and nothing is watched any more.</param>
internal sealed class SessionUse(SessionVoice voice, HeldDevice held, IDeviceWatch? watch)
{
    /// <summary>What was said since a fault was last switched on or taken back.</summary>
    private readonly HashSet<(string? Program, int Code, bool CameLater)> said = [];
    private readonly List<string> lost = [];
    private IReadOnlyList<string>? expected;
    private HashSet<int> notSaidYet = [];
    private long seen;

    /// <summary>What is known now.</summary>
    public DeviceUseReading Now { get; private set; } = Read(watch);

    /// <summary>
    /// The last thing that went wrong for a program since a fault was switched on or taken back, or nothing. For a
    /// screen, which has one place that is always in sight.
    /// </summary>
    public NarratorLine? News { get; private set; }

    /// <summary>The files that were not on the device any more when it was plugged in again.</summary>
    public IReadOnlyList<string> Lost => lost;

    /// <summary>Says that nobody can tell which programs use the device, when that is so from the beginning.</summary>
    public void SayIfNothingIsWatched()
    {
        if (!Now.IsWatching)
        {
            Say(SessionMessageKeys.NotWatched, Now.Problem);
        }
    }

    /// <summary>Asks again, and says what went wrong since the last look, once for each program and error.</summary>
    /// <remarks>
    /// One sentence and not one for each file: a program that copies a folder meets the same error a thousand times.
    /// Data that Windows could not store is said one look later. A program that flushes hears of it a moment after
    /// it happened, and then it is not true that it does not know.
    /// </remarks>
    public void Look()
    {
        Now = Read(watch);
        HashSet<int> due = notSaidYet;
        notSaidYet = [];
        long latest = seen;

        foreach (DeviceTrouble trouble in Now.Troubles)
        {
            bool isNews = trouble.Latest > seen;
            latest = Math.Max(latest, trouble.Latest);

            if (trouble.CameLater && isNews && !due.Contains(trouble.Number))
            {
                _ = notSaidYet.Add(trouble.Number);
            }
            else if ((isNews || due.Contains(trouble.Number))
                && said.Add((trouble.Program, trouble.Code, trouble.CameLater)))
            {
                Tell(SessionText.Of(trouble));
            }
        }

        seen = latest;
    }

    /// <summary>
    /// The same look with everything that has happened until now taken in. Windows tells of an error up to two
    /// seconds late, and after "the device works properly again" it would be told as if it came from a healthy one.
    /// </summary>
    public void CatchUp()
    {
        watch?.CatchUp();
        Look();
    }

    /// <summary>The session is over: what waited for one more look is said now, because there will be none.</summary>
    public void LookForTheLastTime()
    {
        CatchUp();
        Look();
    }

    /// <summary>A fault is switched on or taken back, so the same error is worth a sentence again.</summary>
    public void SomethingChanges()
    {
        said.Clear();
        News = null;
    }

    /// <summary>The device is about to be plugged in again: notes which files a person will look for on it.</summary>
    public void BeforeTheReturn()
    {
        CatchUp();
        expected = watch?.FilesThatShouldBeThere();
    }

    /// <summary>The device is plugged in again: says which of those files are not on it.</summary>
    public void AfterTheReturn()
    {
        // The volume has a new name each time, and without it nothing more would be heard.
        watch?.Follow(held.Readings.VolumeDeviceName);

        if (expected is { Count: 0 })
        {
            return;
        }

        if (expected is null || held.Control.GoneFrom(held.Created.Device, expected) is not { } gone)
        {
            Say(SessionMessageKeys.FilesNotChecked);
            return;
        }

        watch?.Forget(gone);
        lost.AddRange(gone.Order(StringComparer.OrdinalIgnoreCase));

        if (gone.Count == 0)
        {
            Say(SessionMessageKeys.FilesAllThere, SessionText.Of(expected.Count));
        }
        else
        {
            Tell(NarratorLine.Of(
                SessionMessageKeys.FilesGone, SessionText.Of(gone.Count), SessionText.Of(expected.Count), SessionText.SomeOf(gone)));
        }
    }

    private void Tell(NarratorLine news)
    {
        News = news;
        voice.Say(news);
    }

    private void Say(string key, params object?[] arguments) => voice.Say(NarratorLine.Of(key, arguments));

    private static DeviceUseReading Read(IDeviceWatch? watch) =>
        watch?.Read() ?? DeviceUseReading.NotWatching(string.Empty);
}
