using System.Globalization;
using CsCheck;

namespace Vpl.Fuzz.Tests;

/// <summary>The one way a property in this project is tried on random inputs.</summary>
/// <remarks>
/// TWO SPEEDS, ONE TEST. An ordinary run tries each property on the number of inputs it asks for and
/// is done in a second or so. The weekly run sets CsCheck_Time, which the library reads instead of
/// that number, and the same test searches for minutes. ci/fuzz.ps1 does that.
///
/// WHAT IS COUNTED AND WHY. A search that tried nothing is as green as one that tried a million
/// inputs, so the weekly run asks for the count in a file of its own and refuses a property that
/// has none.
///
/// A FAILURE IS THE INPUT. The library makes it as small as it can and prints it, escaped, so it can
/// be read in a log and pasted into an ordinary test beside the code that got it wrong. That test
/// is what keeps the finding. The random run may never meet the same input again.
/// </remarks>
internal static class Fuzzing
{
    /// <summary>The trait the weekly run finds properties by.</summary>
    public const string Trait = "fuzz";

    /// <summary>The value of that trait on a property to search.</summary>
    public const string Property = "property";

    /// <summary>Set by the weekly run to the file the number of tried inputs goes to.</summary>
    private const string CountVariable = "VPL_FUZZ_COUNT";

    /// <summary>What an ordinary run may take of the machine, which runs every other suite at the same time.</summary>
    /// <remarks>Some of those start programs and wait for them, and a machine with no processor to spare fails them.</remarks>
    private const int OrdinaryThreads = 1;

    private static readonly Lock Writing = new();

    /// <summary>Tries a property, which fails by throwing, and returns how many inputs it was tried on.</summary>
    /// <param name="inputs">Where the inputs come from.</param>
    /// <param name="draws">How many to try on an ordinary run.</param>
    /// <param name="property">Throws when the property does not hold.</param>
    /// <param name="show">The input as a failure prints it.</param>
    public static long Holds<T>(this Gen<T> inputs, int draws, Action<T> property, Func<T, string> show)
    {
        long tried = 0;

        try
        {
            inputs.Sample(
                input =>
                {
                    Interlocked.Increment(ref tried);
                    property(input);
                },
                iter: draws,
                threads: IsTheLongSearch ? Environment.ProcessorCount : OrdinaryThreads,
                print: show);
        }
        finally
        {
            Report(Interlocked.Read(ref tried));
        }

        return Interlocked.Read(ref tried);
    }

    /// <summary>The weekly run has the machine to itself and uses all of it.</summary>
    private static bool IsTheLongSearch => Environment.GetEnvironmentVariable("CsCheck_Time") is { Length: > 0 };

    private static void Report(long count)
    {
        if (Environment.GetEnvironmentVariable(CountVariable) is not { Length: > 0 } file)
        {
            return;
        }

        lock (Writing)
        {
            File.AppendAllText(file, count.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
        }
    }
}
