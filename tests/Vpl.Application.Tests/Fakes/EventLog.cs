namespace Vpl.Application.Tests.Fakes;

/// <summary>One ordered record of everything the fakes saw, shared between them.</summary>
/// <remarks>
/// Order is what most of these tests are about - the device lives exactly as long as the
/// application, the report comes before the sentences after it - so every fake writes into
/// the same list and a test reads the sequence, not each fake on its own.
/// </remarks>
internal sealed class EventLog
{
    private readonly List<string> events = [];

    public IReadOnlyList<string> Events => events;

    public void Add(string what) => events.Add(what);

    public int IndexOf(string what)
    {
        int at = events.IndexOf(what);
        Xunit.Assert.True(at >= 0, $"'{what}' never happened. Seen: {string.Join(" | ", events)}");
        return at;
    }

    public bool Saw(string what) => events.Contains(what);

    public int CountOf(string what) => events.Count(seen => seen == what);

    /// <summary>Requires the named events to have happened, each once, in this order.</summary>
    /// <remarks>
    /// Throws through the test framework, so a canary can require it to fail on a log in the
    /// wrong order - OrderCanaryTests does.
    /// </remarks>
    public void RequireInOrder(params string[] expected)
    {
        int previous = -1;

        foreach (string what in expected)
        {
            Xunit.Assert.True(CountOf(what) == 1, $"'{what}' happened {CountOf(what)} times. Seen: {string.Join(" | ", events)}");
            int at = IndexOf(what);
            Xunit.Assert.True(at > previous, $"'{what}' came out of order. Seen: {string.Join(" | ", events)}");
            previous = at;
        }
    }
}
