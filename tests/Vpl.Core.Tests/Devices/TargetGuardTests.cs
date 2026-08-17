using Vpl.Core;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Protects the rule whose breach would cost the most in this product: the tool
/// never touches a physical device belonging to the user.
/// </summary>
/// <remarks>
/// The mutation these tests are written against is INJECTING A WRITE to a physical
/// target, not breaking detection. That is why the central test asserts that the
/// wrapped executor never received the call, rather than asserting that a boolean
/// came back false. A test of the boolean would still pass if somebody wrote the
/// bytes first and evaluated the guard afterwards.
/// </remarks>
public sealed class TargetGuardTests
{
    private static readonly RunId ThisRun = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly RunId AnotherRun = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    private static readonly DeviceId OurDevice = new(@"\\?\vpl-virtual-device-1");
    private static readonly DeviceId UsersPhysicalDisk = new(@"\\.\PhysicalDrive0");

    /// <summary>Records every call instead of performing one, so a test can prove absence.</summary>
    private sealed class RecordingExecutor : IDeviceExecutor
    {
        public List<DeviceId> ReceivedWrites { get; } = [];

        public WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data)
        {
            ReceivedWrites.Add(target);
            return WriteOutcome.Success();
        }
    }

    private static GuardedDeviceExecutor Guarded(RecordingExecutor inner, params DeviceClaim[] claims) =>
        new(inner, ThisRun, claims);

    [Fact]
    public void Write_ToDeviceCreatedByThisRun_ReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        WriteOutcome outcome = guarded.Write(OurDevice, offset: 0, new byte[] { 1, 2, 3 });

        Assert.True(outcome.Succeeded);
        Assert.Equal([OurDevice], inner.ReceivedWrites);
    }

    /// <summary>
    /// The one that matters. If the guard is removed, this test goes red because the
    /// bytes arrive - not because a flag changed.
    /// </summary>
    [Fact]
    public void Write_ToTargetThisRunDidNotCreate_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        WriteOutcome outcome = guarded.Write(UsersPhysicalDisk, offset: 0, new byte[] { 1, 2, 3 });

        Assert.False(outcome.Succeeded);
        Assert.Empty(inner.ReceivedWrites);
    }

    [Fact]
    public void Write_WithNoClaimsAtAll_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner);

        guarded.Write(OurDevice, offset: 0, new byte[] { 1 });

        // Default deny. A run holding no claims may touch nothing, including a device
        // that carries our own naming.
        Assert.Empty(inner.ReceivedWrites);
    }

    [Fact]
    public void Write_ToDeviceClaimedByAnotherRun_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(AnotherRun, OurDevice));

        WriteOutcome outcome = guarded.Write(OurDevice, offset: 0, new byte[] { 1 });

        // A device left behind by an interrupted run is not ours. Otherwise a crash
        // would hand the next run a target it never created.
        Assert.False(outcome.Succeeded);
        Assert.Empty(inner.ReceivedWrites);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Evaluate_UnresolvedIdentity_IsRefusedRatherThanCompared(string unresolved)
    {
        // An empty identity must never match an empty claim, which is the shape of
        // bug that would turn the guard into a formality.
        TargetDecision decision = TargetGuard.Evaluate(
            new DeviceId(unresolved),
            ThisRun,
            [new DeviceClaim(ThisRun, new DeviceId(unresolved))]);

        Assert.False(decision.IsAllowed);
        Assert.Equal(TargetRefusalKeys.UnresolvedIdentity, decision.RefusalMessageKey);
    }

    [Fact]
    public void Evaluate_IdentityComparison_IsCaseSensitive()
    {
        // Windows paths are usually case insensitive, but the identity handed to the
        // core is a token produced by an adapter, not a path. Loosening the
        // comparison here would let an adapter bug widen the guard silently.
        TargetDecision decision = TargetGuard.Evaluate(
            new DeviceId(OurDevice.Value.ToUpperInvariant()),
            ThisRun,
            [new DeviceClaim(ThisRun, OurDevice)]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void Refusal_EndsTheRunWithUnsafeTarget()
    {
        // A separate exit code is what makes rule 17 checkable from CI. A generic
        // failure would be indistinguishable from any other error.
        TargetDecision decision = TargetGuard.Evaluate(UsersPhysicalDisk, ThisRun, []);

        Assert.Equal(ExitCode.UnsafeTarget, decision.ExitCode);
        Assert.Equal(20, (int)decision.ExitCode);
    }

    [Fact]
    public void Refusal_CarriesTranslationKeyNeverUserFacingText()
    {
        // User facing text is never a literal in code. This test fails if somebody
        // puts a sentence where a key belongs.
        TargetDecision decision = TargetGuard.Evaluate(UsersPhysicalDisk, ThisRun, []);

        string key = Assert.IsType<string>(decision.RefusalMessageKey);
        Assert.StartsWith("error.", key, StringComparison.Ordinal);
        Assert.DoesNotContain(' ', key);
    }

    [Fact]
    public void AllowedDecision_CarriesNoRefusal()
    {
        TargetDecision decision = TargetGuard.Evaluate(
            OurDevice, ThisRun, [new DeviceClaim(ThisRun, OurDevice)]);

        Assert.True(decision.IsAllowed);
        Assert.Null(decision.RefusalMessageKey);
        Assert.Equal(ExitCode.Ok, decision.ExitCode);
    }
}
