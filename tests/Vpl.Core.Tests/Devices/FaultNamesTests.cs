using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// The one place the catalogue's public names meet what this version can inject.
/// </summary>
/// <remarks>
/// Every assertion here is about the GAP between the two vocabularies rather than
/// about a table being copied correctly. The catalogue names 27 faults, this version
/// carries out two, and a name landing in that gap has to be refused rather than
/// quietly treated as nothing.
/// </remarks>
public sealed class FaultNamesTests
{
    [Fact]
    public void TheFaultThisVersionInjectsResolves()
    {
        Assert.True(FaultNames.TryResolve("write-error", out FaultKind kind));
        Assert.Equal(FaultKind.WriteError, kind);
    }

    [Fact]
    public void TheSecondFaultThisVersionInjectsResolves()
    {
        Assert.True(FaultNames.TryResolve("silent-corruption", out FaultKind kind));
        Assert.Equal(FaultKind.SilentCorruption, kind);
    }

    /// <summary>
    /// The two names resolve to two DIFFERENT kinds, asserted on its own.
    /// </summary>
    /// <remarks>
    /// 🔴 WRITTEN AGAINST A MUTATION THE TWO TESTS ABOVE CANNOT SEE ON THEIR OWN: a
    /// second branch that returns the FIRST kind. Everything still resolves, every
    /// "is this name known" check still passes, and a scenario asking for
    /// silent-corruption gets a device refusing writes - the fault under the wrong
    /// name, which is the failure mode this whole file exists to prevent.
    /// </remarks>
    [Fact]
    public void TheTwoFaultsThisVersionInjectsDoNotResolveToTheSameKind()
    {
        FaultNames.TryResolve("write-error", out FaultKind write);
        FaultNames.TryResolve("silent-corruption", out FaultKind corrupt);

        Assert.NotEqual(write, corrupt);
    }

    [Theory]
    [InlineData("unflushed-write-cache")]
    [InlineData("slow-motion")]
    [InlineData("abrupt-disconnect")]
    public void AFaultTheCatalogueHasAndThisVersionCannotInjectIsRefused(string name)
    {
        // These are real catalogue entries, not nonsense. A version that cannot deliver
        // them must say so - treating them as "no fault requested" would make a run
        // that skipped the work look like a run where nothing was asked of it.
        Assert.False(FaultNames.TryResolve(name, out FaultKind kind));
        Assert.Equal(FaultKind.None, kind);
    }

    [Theory]
    [InlineData("Write-Error")]
    [InlineData("WRITE-ERROR")]
    [InlineData("writeError")]
    [InlineData("Silent-Corruption")]
    [InlineData("SILENT-CORRUPTION")]
    [InlineData("silentCorruption")]
    public void ANameSpelledOutsideTheContractIsRefusedRatherThanGuessed(string name)
    {
        // Ordinal on purpose. These are identifiers in kebab-case (D20), and accepting
        // other spellings would make a scenario mean different things depending on how
        // it was typed - the contract would then be whatever the parser tolerated.
        Assert.False(FaultNames.TryResolve(name, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AbsentOrEmptyResolvesToNothingRatherThanThrowing(string? name)
    {
        // A scenario can carry an "apply:" with nothing after it. That is malformed
        // input arriving from outside, so it gets an answer rather than an exception.
        Assert.False(FaultNames.TryResolve(name, out FaultKind kind));
        Assert.Equal(FaultKind.None, kind);
    }

    [Fact]
    public void TheNameThisVersionKnowsIsTheOneTheCatalogueSpells()
    {
        // Pins the public identifier itself. Changing it is a contract break rather
        // than a rename (D20), and this assertion is what makes that break visible
        // here instead of in somebody else's scenario file.
        Assert.Equal("write-error", FaultNames.WriteError);
    }
}
