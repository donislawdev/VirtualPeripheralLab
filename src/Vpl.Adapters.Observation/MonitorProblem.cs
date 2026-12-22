namespace Vpl.Adapters.Observation;

/// <summary>Puts together the sentences that say what the monitor could not do.</summary>
internal static class MonitorProblem
{
    /// <summary>Both sentences with a space between them, or the one that is not empty.</summary>
    public static string Join(string first, string second)
    {
        if (first.Length == 0)
        {
            return second;
        }

        return second.Length == 0 ? first : first + " " + second;
    }
}
