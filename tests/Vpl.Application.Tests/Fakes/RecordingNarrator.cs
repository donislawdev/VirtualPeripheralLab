using Vpl.Application.Narration;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A narrator that writes each line into the shared log as "say:key" or "said:words".</summary>
internal sealed class RecordingNarrator(EventLog log) : INarrator
{
    public List<NarratorLine> Lines { get; } = [];

    public List<NarratorLine> TriedLines { get; } = [];

    public void Say(NarratorLine line)
    {
        Lines.Add(line);
        log.Add(Describe(line));
    }

    public void TrySay(NarratorLine line)
    {
        TriedLines.Add(line);
        log.Add("try:" + Describe(line));
    }

    public string Render(NarratorLine line) => Describe(line);

    public bool Said(string key) => Lines.Any(line => line.Key == key);

    public NarratorLine The(string key) => Lines.Single(line => line.Key == key);

    public static string Describe(NarratorLine line) =>
        line.AsIs is { } words ? "said:" + words : "say:" + line.Key;
}
