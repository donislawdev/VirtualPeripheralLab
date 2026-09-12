using System.Collections.Generic;
using System.Linq;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Holds the promise that a run is reproducible, which is the one thing about
/// randomness this product actually sells.
/// </summary>
/// <remarks>
/// 🔴 THE FROZEN NUMBERS BELOW ARE THE POINT OF THIS CLASS. Format section 9b makes the
/// derivation part of the contract and says the tool's version must not enter it, which
/// together mean one thing: somebody holding a recorded baseline expects the same
/// answers next year. Nothing enforces that except a test that knows what today's
/// answers are - so changing the mixer reddens here, loudly, instead of silently moving
/// everybody's results.
///
/// ⚠️ THE VECTORS WERE NOT TAKEN FROM THIS CODE. They were computed by a second,
/// independent implementation of SplitMix64 written from its published definition in a
/// different language, which is what makes them a cross check rather than a photograph
/// of whatever the product happened to do. A test that records its own subject's output
/// proves only that the subject is deterministic, and determinism was never in doubt -
/// agreement with an outside implementation is the thing worth knowing.
/// </remarks>
public sealed class CoordinateDrawTests
{
    /// <summary>The signature preset's seed, so the vectors describe a real file.</summary>
    private const long PresetSeed = 20260908;

    /// <summary>The preset's step that carries `frequency: { oneIn: 5 }`.</summary>
    private const int PresetStep = 2;

    private static readonly FaultFrequency OneInFive = new(5);

    [Fact]
    public void TheStepKeyMatchesAnIndependentImplementation()
    {
        Assert.Equal(16825394279211598847UL, CoordinateDraw.KeyFor(PresetSeed, PresetStep));
    }

    [Fact]
    public void TheFirstFortyDrawsMatchAnIndependentImplementation()
    {
        ulong key = CoordinateDraw.KeyFor(PresetSeed, PresetStep);

        int[] struck = Enumerable.Range(0, 40)
            .Where(index => CoordinateDraw.Hits(key, index, OneInFive))
            .ToArray();

        // 🔴 THE WHOLE SEQUENCE, NOT A COUNT. A count would pass for any seven indices,
        // and the thing being frozen is WHICH operations a scenario strikes - two runs
        // hitting seven different writes are two different experiments.
        Assert.Equal<IEnumerable<int>>([4, 7, 9, 16, 27, 30, 32], struck);
    }

    [Fact]
    public void AppendingAStepDoesNotMoveTheDrawsOfTheOnesBeforeIt()
    {
        // The user visible half of section 9b: somebody adds a fourth step to a timeline
        // and expects their recorded baseline for steps one to three to still match. A
        // stream would fail this - one extra draw early on displaces everything after it.
        ulong before = CoordinateDraw.KeyFor(PresetSeed, PresetStep);
        ulong after = CoordinateDraw.KeyFor(PresetSeed, PresetStep + 1);

        Assert.Equal(16825394279211598847UL, before);
        Assert.NotEqual(before, after);
    }

    [Fact]
    public void ADifferentSeedDrawsDifferently()
    {
        // The negative control for the two above: if the key ignored one of its
        // coordinates, the frozen vectors would still pass while the seed did nothing.
        Assert.NotEqual(
            CoordinateDraw.KeyFor(PresetSeed, PresetStep),
            CoordinateDraw.KeyFor(PresetSeed + 1, PresetStep));
    }

    [Fact]
    public void OneInFiveStrikesAboutAFifthOfOperations()
    {
        // ⚠️ A RANGE RATHER THAN A NUMBER, and it is not a soft assertion. The draw is a
        // hash, so the exact count is fixed and could be frozen - but freezing it here
        // would assert the mixer twice and say nothing about the property that matters,
        // which is that "one in five" is honest about its rate. Measured over 100000 the
        // independent implementation gives 20254, so anything outside 19000 to 21000
        // means the distribution has moved, not that it wobbled.
        ulong key = CoordinateDraw.KeyFor(PresetSeed, PresetStep);

        int struck = Enumerable.Range(0, 100_000)
            .Count(index => CoordinateDraw.Hits(key, index, OneInFive));

        Assert.InRange(struck, 19_000, 21_000);
    }

    [Fact]
    public void AlwaysStrikesEverythingWithoutConsultingTheKey()
    {
        // The default a step without a modifier carries. It has to answer yes for every
        // index AND for any key, because the key is zero on entries that never asked -
        // a draw that consulted it would make the common case depend on a number nobody
        // set.
        foreach (ulong key in (ulong[])[0UL, 1UL, ulong.MaxValue])
        {
            for (long index = 0; index < 50; index++)
            {
                Assert.True(CoordinateDraw.Hits(key, index, FaultFrequency.Always));
            }
        }
    }

    [Fact]
    public void TheSameCoordinatesAlwaysGiveTheSameAnswer()
    {
        // Reproducibility stated directly, so that a mixer accidentally made to depend on
        // process state - a randomised string hash is the classic - fails here rather
        // than in somebody's comparison against a baseline six months from now.
        ulong key = CoordinateDraw.KeyFor(PresetSeed, PresetStep);

        for (long index = 0; index < 200; index++)
        {
            Assert.Equal(
                CoordinateDraw.Hits(key, index, OneInFive),
                CoordinateDraw.Hits(CoordinateDraw.KeyFor(PresetSeed, PresetStep), index, OneInFive));
        }
    }
}
