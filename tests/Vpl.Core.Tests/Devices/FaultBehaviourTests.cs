using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Which operations each injectable fault actually touches.
/// </summary>
/// <remarks>
/// 🔴 THIS FILE IS A DEFECT MOVED WITHIN REACH, not a new feature described. The test
/// deciding whether a write is refused used to sit inside the SCSI command handler and
/// read "is any fault active" - correct while one fault existed, wrong the moment a
/// second one arrived. It would have made silent-corruption refuse every write, which
/// is write-error under somebody else's name, on a run that still looks right.
///
/// It was reachable only with a device attached, so nothing could redden for it. These
/// assertions exist because the question moved into the core, where they can be asked
/// at a desk.
/// </remarks>
public sealed class FaultBehaviourTests
{
    [Fact]
    public void OnlyWriteErrorRefusesWrites()
    {
        Assert.True(FaultBehaviour.RefusesWrites(FaultKind.WriteError));
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.None));
    }

    [Fact]
    public void OnlySilentCorruptionAltersContentOnRead()
    {
        Assert.True(FaultBehaviour.AltersContentOnRead(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.WriteError));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.None));
    }

    /// <summary>
    /// 🔴 The regression itself, written as its own assertion so it cannot be lost.
    /// </summary>
    /// <remarks>
    /// silent-corruption ACCEPTS every write - that is the whole fault. A device that
    /// refused them would produce a run reporting a corruption injection while the
    /// application saw write failures, and the two findings send an investigation in
    /// opposite directions.
    /// </remarks>
    [Fact]
    public void SilentCorruptionAcceptsWritesBecauseThatIsTheWholeFault()
    {
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.SilentCorruption));
    }

    /// <summary>No fault does both, and a device with none does neither.</summary>
    /// <remarks>
    /// Pins the shape rather than the two answers above. A predicate widened to "any
    /// fault at all" passes both of the first two tests for write-error and fails here
    /// - which is the mutation this file was written against.
    /// </remarks>
    [Theory]
    [InlineData(FaultKind.None)]
    [InlineData(FaultKind.WriteError)]
    [InlineData(FaultKind.SilentCorruption)]
    public void NoFaultBothRefusesWritesAndAltersContent(FaultKind fault)
    {
        Assert.False(
            FaultBehaviour.RefusesWrites(fault) && FaultBehaviour.AltersContentOnRead(fault),
            $"{fault} claims to do both, so a device carrying it would be two faults at once.");
    }

    [Fact]
    public void ADeviceWithNoFaultBehavesLikeAnOrdinaryOne()
    {
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.None));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.None));
    }
}
