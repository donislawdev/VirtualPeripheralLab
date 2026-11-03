using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>
/// Holds the nearest rule name a refusal offers for a name that is not in the catalogue.
/// </summary>
/// <remarks>
/// W19 (R15) changed how the answer is worked out and nothing about what the answer is.
/// The oracle below is the method as it stood before W19 - a full table on the heap and
/// every name compared - kept here so that "nothing changed" is a comparison rather than
/// a promise.
/// </remarks>
public sealed class VerdictRulesTests
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyz-";

    [Fact]
    public void TheNearestNameIsWhatTheFullTableGives()
    {
        var differences = new List<string>();

        foreach (string? typed in Inputs())
        {
            string? expected = Oracle(typed);
            string? actual = VerdictRules.NearestName(typed);

            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                differences.Add($"'{typed}' ({typed?.Length}): expected {expected ?? "none"}, got {actual ?? "none"}");
            }
        }

        Assert.Empty(differences);
    }

    [Fact]
    public void ANameStillWithinReachIsOfferedARuleAndOneCharacterMoreIsNot()
    {
        // The bound is exact, so both sides of it are pinned. A bound one too low would
        // refuse a hint the full table gives, and the first assertion is what says so.
        VerdictRule farthest = VerdictRules.All.MaxBy(rule => rule.Name.Length + Reach(rule.Name))!;
        int reach = Reach(farthest.Name);

        Assert.NotNull(VerdictRules.NearestName(farthest.Name + new string('q', reach)));
        Assert.Null(VerdictRules.NearestName(farthest.Name + new string('q', reach + 1)));
    }

    [Fact]
    public void ComparingANameAllocatesNothingWorthMeasuring()
    {
        // 🔴 THE SECOND SHAPE OF A MEBIBYTE FILE. Many short names, each within the bound,
        // each compared in full. Measured 2026-11-03: the table on the heap allocated about
        // 17 KB per name of 30 characters, 535 MB for the 31 000 a file can hold, and the
        // rows on the stack leave 32 bytes - the enumerator of the catalogue. The limit is
        // a quarter of a kilobyte, below what even one row per rule on the heap would take.
        var random = new Random(20261103);
        string[] names = [.. Enumerable.Range(0, 1000).Select(_ => RandomName(random, 30))];
        _ = VerdictRules.NearestName(names[0]);

        long before = GC.GetAllocatedBytesForCurrentThread();

        foreach (string name in names)
        {
            _ = VerdictRules.NearestName(name);
        }

        long perName = (GC.GetAllocatedBytesForCurrentThread() - before) / names.Length;

        Assert.True(perName < 256, $"Comparing a name of 30 characters allocated {perName} bytes.");
    }

    /// <summary>A name far past the bound is answered without being compared.</summary>
    /// <remarks>
    /// 🔴 THE ONLY TIMING ASSERTION HERE, AND IT CAN ONLY FAIL TOWARDS NOISE. Inside the
    /// bound the answer takes microseconds. Without it, twenty million characters against
    /// nine rule names is billions of table cells, seconds on any machine - and the answer
    /// is null either way, so no other test can tell the two apart. Only a pause of a whole
    /// second in the test runner fails a correct method.
    /// </remarks>
    [Fact]
    public void ANameFarTooLongForAnyHintIsAnsweredWithoutBeingCompared()
    {
        string typed = new('q', 20_000_000);

        var clock = Stopwatch.StartNew();
        string? nearest = VerdictRules.NearestName(typed);
        clock.Stop();

        Assert.Null(nearest);
        Assert.True(
            clock.ElapsedMilliseconds < 1000,
            $"A name of {typed.Length} characters took {clock.ElapsedMilliseconds} ms to answer.");
    }

    private static int Reach(string ruleName) => Math.Max(2, ruleName.Length / 2);

    /// <summary>The method as it stood before W19, the oracle for every input.</summary>
    private static string? Oracle(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return null;
        }

        string? best = null;
        int bestDistance = int.MaxValue;

        foreach (VerdictRule rule in VerdictRules.All)
        {
            int distance = FullTable(typed, rule.Name);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = rule.Name;
            }
        }

        int furthestWorthOffering = Math.Max(2, Math.Min(typed.Length, best?.Length ?? 0) / 2);
        return bestDistance <= furthestWorthOffering ? best : null;
    }

    private static int FullTable(string one, string other)
    {
        int[,] cost = new int[one.Length + 1, other.Length + 1];

        for (int i = 0; i <= one.Length; i++)
        {
            cost[i, 0] = i;
        }

        for (int j = 0; j <= other.Length; j++)
        {
            cost[0, j] = j;
        }

        for (int i = 1; i <= one.Length; i++)
        {
            for (int j = 1; j <= other.Length; j++)
            {
                int substitution = one[i - 1] == other[j - 1] ? 0 : 1;
                cost[i, j] = Math.Min(
                    Math.Min(cost[i - 1, j] + 1, cost[i, j - 1] + 1),
                    cost[i - 1, j - 1] + substitution);
            }
        }

        return cost[one.Length, other.Length];
    }

    /// <summary>
    /// Every slip of every rule name one edit away, names stretched on both sides past the
    /// bound, random names of every length up to past it, and the edges of the input.
    /// </summary>
    private static IEnumerable<string?> Inputs()
    {
        string notAscii = ((char)0x142).ToString();
        string beyondTheBasicPlane = char.ConvertFromUtf32(0x1F600);

        yield return null;
        yield return string.Empty;
        yield return " ";
        yield return "\t\n";
        yield return beyondTheBasicPlane;

        foreach (VerdictRule rule in VerdictRules.All)
        {
            string name = rule.Name;
            yield return name;
            yield return name.ToUpperInvariant();

            for (int i = 0; i < name.Length; i++)
            {
                yield return name.Remove(i, 1);
                yield return name[..i] + "x" + name[(i + 1)..];
                yield return name[..i] + notAscii + name[(i + 1)..];
                yield return name[..i] + beyondTheBasicPlane + name[(i + 1)..];

                if (i + 1 < name.Length)
                {
                    yield return name[..i] + name[i + 1] + name[i] + name[(i + 2)..];
                }
            }

            for (int i = 0; i <= name.Length; i++)
            {
                yield return name.Insert(i, "z");
            }

            for (int extra = 1; extra <= 16; extra++)
            {
                yield return name + new string('q', extra);
                yield return new string('q', extra) + name;
                yield return name + new string(' ', extra);
            }
        }

        var random = new Random(20261103);

        for (int length = 0; length <= 40; length++)
        {
            for (int sample = 0; sample < 25; sample++)
            {
                yield return RandomName(random, length);
            }
        }
    }

    private static string RandomName(Random random, int length)
    {
        var letters = new char[length];

        for (int i = 0; i < length; i++)
        {
            letters[i] = Letters[random.Next(Letters.Length)];
        }

        return new string(letters);
    }
}
