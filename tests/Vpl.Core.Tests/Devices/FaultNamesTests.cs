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

    /// <summary>The mandatory faults this version still does not deliver, named one by one.</summary>
    /// <remarks>
    /// 🔴 A PROGRESS MARKER, AND IT IS MEANT TO GO RED. Each name here is a real catalogue
    /// entry from the mandatory seven that this version refuses, and the day one of them
    /// is delivered this test reddens on purpose - the row comes out, and the slice that
    /// delivered it says so. unflushed-write-cache came out on 2026-09-22, abrupt-disconnect
    /// on 2026-12-23. A test whose
    /// fixture expires by design is honest only when its name says so. The timeline test
    /// that asked the same question with the same borrowed name has moved to a fixture
    /// that cannot expire, because its property is a different one.
    /// </remarks>
    [Theory]
    [InlineData("slow-motion")]
    public void AMandatoryFaultThisVersionStillDoesNotInjectIsRefused(string name)
    {
        // These are real catalogue entries, not nonsense. A version that cannot deliver
        // them must say so - treating them as "no fault requested" would make a run
        // that skipped the work look like a run where nothing was asked of it.
        Assert.False(FaultNames.TryResolve(name, out FaultKind kind));
        Assert.Equal(FaultKind.None, kind);
    }

    /// <summary>The name in a scenario reaches the fault that takes the device away, and no other.</summary>
    [Fact]
    public void AbruptDisconnectResolvesToItsOwnKind()
    {
        Assert.True(FaultNames.TryResolve("abrupt-disconnect", out FaultKind kind));
        Assert.Equal(FaultKind.AbruptDisconnect, kind);
    }

    /// <summary>The fifth name resolves, to a kind of its own.</summary>
    [Fact]
    public void UnflushedWriteCacheResolvesToItsOwnKind()
    {
        Assert.True(FaultNames.TryResolve("unflushed-write-cache", out FaultKind kind));
        Assert.Equal(FaultKind.UnflushedWriteCache, kind);

        FaultNames.TryResolve("latency", out FaultKind latency);
        Assert.NotEqual(latency, kind);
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

    /// <summary>Every name this version resolves is spelled exactly as the catalogue spells it.</summary>
    /// <remarks>
    /// 🔴 ONE ROW PER PUBLIC NAME, AND THE STRING IS WRITTEN OUT RATHER THAN READ FROM THE
    /// CONSTANT. The test above pins one name. The mutation register found on 2026-09-22
    /// that a twisted write-protect constant survived, because the timeline test it had
    /// been pointed at had long since moved to a fixture without that fault. A row here
    /// is what a twisted constant has to get past, for every name at once, and adding a
    /// fault means adding a row - a name resolved by no row is a name nothing pins.
    /// </remarks>
    [Theory]
    [InlineData("write-error", FaultKind.WriteError)]
    [InlineData("silent-corruption", FaultKind.SilentCorruption)]
    [InlineData("write-protect", FaultKind.WriteProtect)]
    [InlineData("latency", FaultKind.Latency)]
    [InlineData("unflushed-write-cache", FaultKind.UnflushedWriteCache)]
    public void EveryPublicNameResolvesAsTheCatalogueSpellsIt(string name, FaultKind expected)
    {
        Assert.True(FaultNames.TryResolve(name, out FaultKind kind));
        Assert.Equal(expected, kind);
    }
}
