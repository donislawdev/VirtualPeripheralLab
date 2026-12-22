using System.Reflection;
using CsCheck;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>The search itself is able to fail, and says on what.</summary>
public sealed class FuzzingTests
{
    /// <summary>The weekly run sets this and expects <see cref="APlantedFaultIsRedWhenTheWeeklyRunAsksForIt"/> to be red.</summary>
    private const string PlantedVariable = "VPL_FUZZ_PLANTED";

    [Fact]
    public void APropertyThatDoesNotHoldFailsAndPrintsItsInput()
    {
        Exception failure = Assert.ThrowsAny<Exception>(() =>
            Gen.Int[0, 1_000_000].Holds(1_000, number => Assert.True(number < 1_000), number => $"input {number}"));

        Assert.Contains("input ", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>The weekly run finds properties by their trait, so a class without it would never be searched.</summary>
    [Fact]
    public void EveryClassOfPropertiesIsFoundByTheWeeklyRun()
    {
        Type[] classes = [.. typeof(FuzzingTests).Assembly.GetTypes()
            .Where(type => type.GetMethods().Any(method => method.IsDefined(typeof(FactAttribute))))];
        Type[] searched = [.. classes.Where(type => type.GetCustomAttributes<TraitAttribute>()
            .Any(trait => (trait.Name, trait.Value) == (Fuzzing.Trait, Fuzzing.Property)))];

        Assert.NotEmpty(searched);
        Assert.Equal([typeof(FuzzingTests)], classes.Except(searched));
    }

    [Fact]
    public void EveryInputIsCounted() =>
        Assert.True(Gen.Int.Holds(1_000, _ => { }, number => $"{number}") >= 1_000);

    [Fact]
    public void APlantedFaultIsRedWhenTheWeeklyRunAsksForIt()
    {
        bool planted = Environment.GetEnvironmentVariable(PlantedVariable) == "1";

        Gen.Int[0, 1_000_000].Holds(1_000, number => Assert.True(!planted || number < 1_000), number => $"input {number}");
    }
}
