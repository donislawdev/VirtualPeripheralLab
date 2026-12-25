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

        public List<DeviceId> ReceivedReleases { get; } = [];

        public List<DeviceId> ReceivedInjections { get; } = [];

        public List<DeviceId> ReceivedReads { get; } = [];

        public int ReceivedCreates { get; private set; }

        public CreateOutcome Create(DeviceProperties properties)
        {
            ReceivedCreates++;
            return CreateOutcome.Success(OurDevice);
        }

        public WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data)
        {
            ReceivedWrites.Add(target);
            return WriteOutcome.Success();
        }

        public ReadOutcome Read(DeviceId target, long offset, int length)
        {
            ReceivedReads.Add(target);
            return ReadOutcome.Success(new byte[length], ReadPath.DeviceDirect);
        }

        public List<DeviceId> ReceivedFlushes { get; } = [];

        public FlushOutcome Flush(DeviceId target)
        {
            ReceivedFlushes.Add(target);
            return FlushOutcome.Success();
        }

        public List<DeviceId> ReceivedLosses { get; } = [];

        public ReadOutcome ReadAfterLoss(DeviceId target, long offset, int length)
        {
            ReceivedLosses.Add(target);
            return ReadOutcome.Success(new byte[length], ReadPath.DeviceDirect);
        }

        public long UnflushedBytes { get; set; }

        public long FlushedBytes { get; set; }

        public long FlushRequests { get; set; }

        public long RefusedOperations { get; set; }

        public long ServedOperations { get; set; }

        public long AlteredBytes { get; set; }

        public FaultStateReading FaultState { get; set; }

        public long DelayedOperations { get; set; }

        public long FrequencyCandidates { get; set; }

        public long FrequencyStrikes { get; set; }

        public long MediumBytesWritten { get; set; }

        public IReadOnlyList<long> FaultFiredAtBytes { get; set; } = [];

        public ClosedEvidence CloseEvidence() => ClosedEvidence.Nothing;

        public string? DeferredArmingProblem { get; set; }

        /// <summary>What the last injection asked the fault to be.</summary>
        /// <remarks>
        /// Recorded because the guard sits between a caller and the executor, and a
        /// guard that let the fault through while dropping how large it is would arm a
        /// device the scenario never described.
        ///
        /// ⚠️ NOW THE FIRST ENTRY OF A SCHEDULE RATHER THAN A LONE VALUE. The property is
        /// unchanged - what the guard passes on must be what it was given - and a schedule
        /// carries strictly more that could be dropped on the way through.
        /// </remarks>
        public FaultParameters LastInjectedParameters { get; private set; }

        /// <summary>The whole schedule the guard let through, so nothing can be lost quietly.</summary>
        public FaultSchedule? LastSchedule { get; private set; }

        public InjectOutcome ArmSchedule(DeviceId target, FaultSchedule schedule)
        {
            ReceivedInjections.Add(target);
            LastSchedule = schedule;
            LastInjectedParameters = schedule.Entries.Count > 0
                ? schedule.Entries[0].Parameters
                : FaultParameters.None;
            return InjectOutcome.Success();
        }

        public ReleaseOutcome Release(DeviceId target)
        {
            ReceivedReleases.Add(target);
            return ReleaseOutcome.Success();
        }
    }

    /// <summary>The simplest schedule there is: one fault, armed before anything runs.</summary>
    private static FaultSchedule WriteErrorAtStart() =>
        FaultSchedule.Of([new FaultScheduleEntry(0, FaultKind.WriteError, FaultParameters.None)]);

    private static GuardedDeviceExecutor Guarded(RecordingExecutor inner, params DeviceClaim[] claims) =>
        new(inner, ThisRun, claims);

    /// <summary>
    /// 🔴 The check after reconnecting dismounts a volume, so it stands behind the same guard as a write: asked
    /// about the user's disk, about nobody's device or about another run's, it never reaches the executor.
    /// </summary>
    [Fact]
    public void Check_ReachesTheExecutorOnlyForADeviceOfThisRun()
    {
        var inner = new RecordingCheck();

        _ = new GuardedReconnectCheck(inner, ThisRun, [new DeviceClaim(ThisRun, OurDevice)]).Check(OurDevice, TestContext.Current.CancellationToken);
        Assert.Equal([OurDevice], inner.Received);

        Refused([new DeviceClaim(ThisRun, OurDevice)], UsersPhysicalDisk);
        Refused([], OurDevice);
        Refused([new DeviceClaim(AnotherRun, OurDevice)], OurDevice);
        Assert.Single(inner.Received);

        void Refused(DeviceClaim[] claims, DeviceId target) =>
            Assert.Throws<InvalidOperationException>(() =>
                new GuardedReconnectCheck(inner, ThisRun, claims).Check(target, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// 🔴 Switching a fault on by hand is the same thing as arming one, so every request of a session stands
    /// behind the guard, the harmless looking questions about the state and the files included.
    /// </summary>
    [Fact]
    public void ManualControl_ReachesTheExecutorOnlyForADeviceOfThisRun()
    {
        var inner = new RecordingControl();
        Action<IManualControl, DeviceId>[] requests =
        [
            (control, target) => control.Read(target),
            (control, target) => control.SwitchOn(target, new FaultScheduleEntry(0, FaultKind.WriteError, FaultParameters.None)),
            (control, target) => control.CallOff(target),
            (control, target) => control.MakeHealthy(target),
            (control, target) => control.GoneFrom(target, ["a.txt"]),
        ];

        Assert.All(requests, request =>
        {
            inner.Received.Clear();
            request(new GuardedManualControl(inner, ThisRun, [new DeviceClaim(ThisRun, OurDevice)]), OurDevice);
            Assert.Equal([OurDevice], inner.Received);

            Refused(request, [new DeviceClaim(ThisRun, OurDevice)], UsersPhysicalDisk);
            Refused(request, [], OurDevice);
            Refused(request, [new DeviceClaim(AnotherRun, OurDevice)], OurDevice);
            Assert.Single(inner.Received);
        });

        void Refused(Action<IManualControl, DeviceId> request, DeviceClaim[] claims, DeviceId target) =>
            Assert.Throws<InvalidOperationException>(() => request(new GuardedManualControl(inner, ThisRun, claims), target));
    }

    private sealed class RecordingControl : IManualControl
    {
        public List<DeviceId> Received { get; } = [];

        public ControlReading Read(DeviceId target)
        {
            Received.Add(target);
            return ControlReading.Healthy;
        }

        public ControlOutcome SwitchOn(DeviceId target, FaultScheduleEntry fault) => Noted(target);

        public ControlOutcome CallOff(DeviceId target) => Noted(target);

        public ControlOutcome MakeHealthy(DeviceId target) => Noted(target);

        public IReadOnlyList<string>? GoneFrom(DeviceId target, IReadOnlyList<string> files)
        {
            Received.Add(target);
            return [];
        }

        private ControlOutcome Noted(DeviceId target)
        {
            Received.Add(target);
            return ControlOutcome.Success;
        }
    }

    private sealed class RecordingCheck : IReconnectCheck
    {
        public List<DeviceId> Received { get; } = [];

        public ReconnectReading Check(DeviceId target, CancellationToken stop)
        {
            Received.Add(target);
            return ReconnectReading.NotNeeded;
        }
    }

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
    public void InjectFault_IntoDeviceCreatedByThisRun_ReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        InjectOutcome outcome = guarded.ArmSchedule(OurDevice, WriteErrorAtStart());

        Assert.True(outcome.Armed);
        Assert.Equal([OurDevice], inner.ReceivedInjections);
    }

    /// <summary>
    /// 🔴 The sharpest one in this file. A write that got through would put our bytes
    /// on somebody else's disk once. A fault that got through would make that disk
    /// START REFUSING THEIR WRITES, and keep doing it after this run ends.
    /// </summary>
    [Fact]
    public void InjectFault_IntoTargetThisRunDidNotCreate_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        InjectOutcome outcome = guarded.ArmSchedule(UsersPhysicalDisk, WriteErrorAtStart());

        Assert.False(outcome.Armed);
        Assert.Empty(inner.ReceivedInjections);
    }

    [Fact]
    public void InjectFault_WithNoClaimsAtAll_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner);

        guarded.ArmSchedule(OurDevice, WriteErrorAtStart());

        Assert.Empty(inner.ReceivedInjections);
    }

    [Fact]
    public void InjectFault_IntoADeviceAnotherRunCreated_NeverReachesTheExecutor()
    {
        // A claim exists for this device, but it belongs to a different run. Identity
        // alone is not permission - the claim is a pair, and both halves have to match.
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(AnotherRun, OurDevice));

        guarded.ArmSchedule(OurDevice, WriteErrorAtStart());

        Assert.Empty(inner.ReceivedInjections);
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

    [Fact]
    public void Read_OfDeviceCreatedByThisRun_ReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        ReadOutcome outcome = guarded.Read(OurDevice, offset: 0, length: 512);

        Assert.True(outcome.Succeeded);
        Assert.Equal([OurDevice], inner.ReceivedReads);
    }

    /// <summary>
    /// The read counterpart, and it is guarded for a reason none of the others share.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS ONE DESTROYS NOTHING AND IS STILL REFUSED. A write puts our bytes on
    /// somebody else's disk, a fault makes it refuse theirs, a release disconnects it -
    /// all changes. A read CHANGES NOTHING and hands us the raw sectors of storage we
    /// were never pointed at. Inviolable rule 17 says the tool never touches a physical
    /// device, not that it never damages one.
    ///
    /// The mutation this is written against is the same as everywhere else in this
    /// file: dropping the guard, not breaking detection. So it asserts the call NEVER
    /// ARRIVED rather than that a flag came back false - a check that ran after the
    /// sectors were already in our hands would still pass the flag test.
    /// </remarks>
    [Fact]
    public void Read_OfTargetThisRunDidNotCreate_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        ReadOutcome outcome = guarded.Read(UsersPhysicalDisk, offset: 0, length: 512);

        Assert.False(outcome.Succeeded);
        Assert.True(
            inner.ReceivedReads.Count == 0,
            "The guard let a read through to: "
            + string.Join(", ", inner.ReceivedReads.Select(device => device.Value)));
    }

    [Fact]
    public void Read_WithNoClaimsAtAll_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner);

        guarded.Read(OurDevice, offset: 0, length: 512);

        // Default deny. A run holding no claims reads nothing, including a device that
        // carries our own naming.
        Assert.True(
            inner.ReceivedReads.Count == 0,
            "The guard let a read through to: "
            + string.Join(", ", inner.ReceivedReads.Select(device => device.Value)));
    }

    [Fact]
    public void Read_OfDeviceClaimedByAnotherRun_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(AnotherRun, OurDevice));

        guarded.Read(OurDevice, offset: 0, length: 512);

        Assert.True(
            inner.ReceivedReads.Count == 0,
            "The guard let a read through to: "
            + string.Join(", ", inner.ReceivedReads.Select(device => device.Value)));
    }

    /// <summary>A flush of our own device reaches the executor.</summary>
    [Fact]
    public void Flush_OfDeviceCreatedByThisRun_ReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        FlushOutcome outcome = guarded.Flush(OurDevice);

        Assert.True(outcome.Succeeded);
        Assert.Equal([OurDevice], inner.ReceivedFlushes);
    }

    /// <summary>
    /// 🔴 A FLUSH OF SOMEBODY ELSE'S DISK NEVER REACHES THE EXECUTOR, and the assertion is
    /// that the call did not ARRIVE.
    /// </summary>
    /// <remarks>
    /// A flush destroys nothing and discloses nothing, and is guarded anyway: it makes a
    /// device this run was never pointed at do work, which is the touch inviolable rule
    /// 17 forbids. The mutation that proves this test is a flush sent before the check,
    /// and a test asserting only the returned flag would pass on that mutant.
    /// </remarks>
    [Fact]
    public void Flush_OfTargetThisRunDidNotCreate_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        FlushOutcome outcome = guarded.Flush(UsersPhysicalDisk);

        Assert.False(outcome.Succeeded);
        Assert.Equal(ExitCode.UnsafeTarget, outcome.ExitCode);
        Assert.True(
            inner.ReceivedFlushes.Count == 0,
            "The guard let a flush through to: "
            + string.Join(", ", inner.ReceivedFlushes.Select(device => device.Value)));
    }

    [Fact]
    public void Flush_WithNoClaimsAtAll_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner);

        guarded.Flush(OurDevice);

        Assert.True(
            inner.ReceivedFlushes.Count == 0,
            "The guard let a flush through to: "
            + string.Join(", ", inner.ReceivedFlushes.Select(device => device.Value)));
    }

    /// <summary>
    /// 🔴 Taking away what a device holds loses data, so it reaches this run's device and nobody else's.
    /// </summary>
    [Fact]
    public void ReadAfterLoss_ReachesTheExecutorOnlyForADeviceOfThisRun()
    {
        var inner = new RecordingExecutor();
        GuardedDeviceExecutor guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        Assert.Equal(ExitCode.UnsafeTarget, guarded.ReadAfterLoss(UsersPhysicalDisk, offset: 0, length: 512).ExitCode);
        Assert.False(Guarded(inner).ReadAfterLoss(OurDevice, offset: 0, length: 512).Succeeded);
        Assert.False(
            Guarded(inner, new DeviceClaim(AnotherRun, OurDevice)).ReadAfterLoss(OurDevice, offset: 0, length: 512).Succeeded);
        Assert.Empty(inner.ReceivedLosses);

        Assert.True(guarded.ReadAfterLoss(OurDevice, offset: 0, length: 512).Succeeded);
        Assert.Equal([OurDevice], inner.ReceivedLosses);
    }

    /// <summary>
    /// A refused read hands back NO BYTES, which is a separate claim from the guard
    /// having refused.
    /// </summary>
    /// <remarks>
    /// The verdict this feeds compares content. An outcome that said "refused" while
    /// still carrying a buffer would let a caller comparing bytes reach a finding about
    /// a device it was never allowed to look at.
    /// </remarks>
    [Fact]
    public void Read_ThatWasRefused_CarriesNoBytesAndNoRoute()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        ReadOutcome outcome = guarded.Read(UsersPhysicalDisk, offset: 0, length: 512);

        Assert.Equal(0, outcome.Bytes.Length);
        Assert.Equal(ReadPath.Missing, outcome.Path);
    }

    /// <summary>
    /// The release counterpart of the test that matters, and it matters for a sharper
    /// reason than symmetry.
    /// </summary>
    /// <remarks>
    /// A release that reached an unclaimed target would log out an iSCSI session this
    /// run never opened. On a machine where somebody else's storage is attached that
    /// disconnects real data - so this asserts the call NEVER ARRIVED, not that a flag
    /// came back false.
    /// </remarks>
    [Fact]
    public void Release_OfTargetThisRunDidNotCreate_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        ReleaseOutcome outcome = guarded.Release(UsersPhysicalDisk);

        Assert.False(outcome.Succeeded);
        Assert.Empty(inner.ReceivedReleases);
    }

    [Fact]
    public void Release_WithNoClaimsAtAll_NeverReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner);

        guarded.Release(OurDevice);

        // Default deny again. A run holding no claims tears down nothing, including a
        // device that carries our own naming.
        Assert.Empty(inner.ReceivedReleases);
    }

    [Fact]
    public void Release_OfDeviceCreatedByThisRun_ReachesTheExecutor()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner, new DeviceClaim(ThisRun, OurDevice));

        ReleaseOutcome outcome = guarded.Release(OurDevice);

        Assert.True(outcome.Succeeded);
        Assert.Equal([OurDevice], inner.ReceivedReleases);
    }

    /// <summary>
    /// Creating is NOT guarded, written as a test so that the decision is visible
    /// rather than looking like an omission somebody should fix.
    /// </summary>
    /// <remarks>
    /// There is nothing to guard: creating takes properties and never a target, so it
    /// cannot name a device that already exists. A future session tempted to "close
    /// the hole" by refusing this call would stop the tool creating anything at all,
    /// because a run holds no claims until this call returns.
    /// </remarks>
    [Fact]
    public void Create_IsNotGuarded_BecauseItNamesNoTarget()
    {
        var inner = new RecordingExecutor();
        var guarded = Guarded(inner);

        CreateOutcome outcome = guarded.Create(new DeviceProperties());

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, inner.ReceivedCreates);
    }

    /// <summary>
    /// The initialising write a create has to perform goes through the guard like any
    /// other write, and this proves it can be stopped there.
    /// </summary>
    /// <remarks>
    /// Measured on the test machine: a freshly created device shows to Windows as an
    /// MBR disk with a remembered partition on it, and only a WRITE clears that. So
    /// creating a device necessarily writes to it.
    ///
    /// The mutation this is written against is a create that zeroes the device INSIDE
    /// the adapter. That write would never pass this class, and it would be the one
    /// write in the product that inviolable rule 17 does not cover - hidden in the
    /// place hardest to notice. Minting the claim first and writing through the guard
    /// is what keeps our own bytes on the same path as everybody else's.
    /// </remarks>
    [Fact]
    public void TheInitialisingWriteAfterCreate_IsRefusedWhenTheClaimWasNeverMinted()
    {
        var inner = new RecordingExecutor();
        CreateOutcome created = inner.Create(new DeviceProperties());

        // The claim is deliberately NOT minted here, which is exactly the mistake.
        var guarded = Guarded(inner);

        WriteOutcome outcome = guarded.Write(created.Device, offset: 0, new byte[512]);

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
