using Vpl.Application.Devices;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Application.Tests.Fakes;

/// <summary>
/// A device executor that holds no device: every call is written into the log, and every
/// answer can be scripted.
/// </summary>
/// <remarks>
/// It stands where the iSCSI executor stands in the product, which is what lets the run with a
/// device be driven here without creating one (ADR-33). It carries no guard of its own - the use
/// case wraps it in the real GuardedDeviceExecutor, so the claim and the admission are the
/// product's, not the fake's.
///
/// Writes, reads and flushes are logged once per kind rather than per call, so a test can ask
/// "did the layout get cleared before arming" without counting how many ranges the layout has.
/// </remarks>
internal sealed class FakeExecutor(EventLog log) : IDeviceExecutor, IDeviceReadings, IReconnectCheck, IDisposable
{
    public static readonly DeviceId Device = new("fake-device-1");

    private readonly Dictionary<long, byte[]> medium = [];
    private readonly Dictionary<long, byte[]> flushed = [];
    private FaultSchedule? armed;
    private long refused;

    // ----- scripting ------------------------------------------------------

    public Func<CreateOutcome> CreateWith { get; set; } = () => CreateOutcome.Success(Device);

    public Action? DuringCreate { get; set; }

    public Func<long, WriteOutcome>? WriteWith { get; set; }

    public Func<InjectOutcome> ArmWith { get; set; } = InjectOutcome.Success;

    public Func<ReleaseOutcome> ReleaseWith { get; set; } = () => ReleaseOutcome.Success();

    /// <summary>The counters the evidence closes with.</summary>
    public FaultCounters CountersAtClose { get; set; }

    /// <summary>The medium's accepted byte count the evidence closes with.</summary>
    public long MediumBytesAtClose { get; set; }

    /// <summary>
    /// The counters the port answers while the device is held - what formatting and the mount left
    /// before the application starts. Refusals the fake counts itself are added on top.
    /// </summary>
    public FaultCounters CountersNow { get; set; }

    /// <summary>The medium's accepted byte count the port answers while the device is held.</summary>
    public long MediumBytesNow { get; set; }

    /// <summary>When true, every write after a successful arming is refused - a write-error device.</summary>
    public bool RefusesWritesOnceArmed { get; set; }

    /// <summary>When true, a read after the loss finds only what was flushed - an unflushed-write-cache device.</summary>
    public bool HoldsWritesBackOnceArmed { get; set; }

    /// <summary>When true, a flush request brings nothing to the medium.</summary>
    public bool SwallowsFlushes { get; set; }

    /// <summary>What the read after the loss answers instead, for a device that cannot be read any more.</summary>
    public ReadOutcome? ReadAfterLossWith { get; set; }

    /// <summary>The instant every armed step switched at, as the evidence closes with it - ADR-67.</summary>
    public RunInstant? FiredAt { get; set; }

    /// <summary>When true, the device is gone once something is armed, and Windows shows no disk - ADR-76.</summary>
    public bool GoesAwayOnceArmed { get; set; }

    /// <summary>The free space a no-space arming reads back, once something is armed - ADR-65.</summary>
    public long? FreeBytesOnceArmed { get; set; }

    // ----- what happened --------------------------------------------------

    public bool WasCreated => log.Saw("executor:create");

    public bool WasReleased => log.Saw("executor:release");

    public bool WasDisposed => log.Saw("executor:dispose");

    // ----- IDeviceExecutor ------------------------------------------------

    public CreateOutcome Create(DeviceProperties properties)
    {
        log.Add("executor:create");
        CreatedWith = properties;
        DuringCreate?.Invoke();
        return CreateWith();
    }

    public WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data)
    {
        if (!log.Saw("executor:write"))
        {
            log.Add("executor:write");
        }

        if (RefusesWritesOnceArmed && armed is not null)
        {
            refused++;
            return WriteOutcome.Failed(1117, "error.device.writeFailed", ExitCode.Io);
        }

        WriteOutcome outcome = WriteWith?.Invoke(offset) ?? WriteOutcome.Success();

        if (outcome.Succeeded)
        {
            medium[offset] = data.ToArray();
        }

        return outcome;
    }

    public ReadOutcome Read(DeviceId target, long offset, int length) =>
        ReadOutcome.Success(medium.TryGetValue(offset, out byte[]? held) ? held : new byte[length], ReadPath.DeviceDirect);

    public FlushOutcome Flush(DeviceId target)
    {
        foreach ((long offset, byte[] held) in SwallowsFlushes ? [] : medium)
        {
            flushed[offset] = held;
        }

        return FlushOutcome.Success();
    }

    public ReadOutcome ReadAfterLoss(DeviceId target, long offset, int length)
    {
        log.Add("executor:lose");

        if (ReadAfterLossWith is { } scripted)
        {
            return scripted;
        }

        return !HoldsWritesBackOnceArmed ? Read(target, offset, length)
            : ReadOutcome.Success(flushed.GetValueOrDefault(offset) ?? new byte[length], ReadPath.DeviceDirect);
    }

    public InjectOutcome ArmSchedule(DeviceId target, FaultSchedule schedule)
    {
        log.Add("executor:arm");
        InjectOutcome outcome = ArmWith();

        if (outcome.Armed)
        {
            armed = schedule;
        }

        return outcome;
    }

    public long MediumBytesWritten => MediumBytesNow;

    public IReadOnlyList<long> FaultFiredAtBytes => armed is null ? [] : [.. armed.Entries.Select(_ => 0L)];

    public ClosedEvidence CloseEvidence()
    {
        log.Add("executor:close");

        if (armed is null)
        {
            return new ClosedEvidence(CountersAtClose, MediumBytesAtClose, [], [], default, null);
        }

        return new ClosedEvidence(
            CountersAtClose,
            MediumBytesAtClose,
            [.. armed.Entries.Select(_ => 0L)],
            [.. armed.Entries.Select(_ => default(FaultCounters))],
            FaultState,
            null)
        {
            FiredAt = [.. armed.Entries.Select(_ => FiredAt)],
        };
    }

    public string? DeferredArmingProblem => null;

    public long RefusedOperations => refused + CountersNow.RefusedOperations;

    public long ServedOperations => CountersNow.ServedOperations;

    public long AlteredBytes => CountersNow.AlteredBytes;

    public FaultStateReading FaultState => armed is null
        ? default
        : new(FreeBytes: FreeBytesOnceArmed, DiskGone: GoesAwayOnceArmed);

    public long DelayedOperations => CountersNow.DelayedOperations;

    public long FrequencyCandidates => CountersNow.FrequencyCandidates;

    public long FrequencyStrikes => CountersNow.FrequencyStrikes;

    public long UnflushedBytes => CountersNow.UnflushedBytes;

    public long FlushedBytes => CountersNow.FlushedBytes;

    public long FlushRequests => CountersNow.FlushRequests;

    public ReleaseOutcome Release(DeviceId target)
    {
        log.Add("executor:release");
        return ReleaseWith();
    }

    // ----- IDeviceReadings -------------------------------------------------

    /// <summary>The letter the partition is read to carry. Settable for a letter asked for and not there.</summary>
    public char? AssignedDriveLetter
    {
        get => FaultState.DiskGone ? null : field;
        set;
    } = 'T';

    /// <summary>The properties the last Create was handed, so a test can see what reached the executor.</summary>
    public DeviceProperties? CreatedWith { get; private set; }

    /// <summary>The folder asked for, echoed as though the mount had worked - the real executor reads it back.</summary>
    public string? MountPath => FaultState.DiskGone ? null : CreatedWith?.MountPath;

    public string? VolumeDeviceName { get; set; } = @"\Device\HarddiskVolume9";

    public long HighestSectorWritten => 41;

    public MediumDivergence? MediumDivergence { get; set; }

    /// <summary>The file system the volume is read to carry, while there is a volume to ask.</summary>
    public string? CreatedFileSystem
    {
        get => FaultState.DiskGone ? null : field;
        set;
    }

    public ObservedLayout ObservedLayout => ObservedLayout.Read("MBR", 1048576, 15728640);

    public bool? LayoutAdopted(DeviceProperties planned) => true;

    public uint? LastDriveLetterStatus { get; set; }

    public uint? LastDriveLetterRemovalStatus { get; set; }

    public string CreationTranscript { get; set; } = string.Empty;

    public Exception? CreationFailure { get; set; }

    // ----- IReconnectCheck -------------------------------------------------

    /// <summary>What the check after reconnecting hands back. A device that kept everything, unless a test says otherwise.</summary>
    public Func<CancellationToken, ReconnectReading> CheckWith { get; set; } = _ => ReconnectReading.NotNeeded;

    public ReconnectReading Check(DeviceId target, CancellationToken stop)
    {
        log.Add("executor:check");
        return CheckWith(stop);
    }

    // ----- lifetime -------------------------------------------------------

    public void Dispose() => log.Add("executor:dispose");

    /// <summary>The factory a use case is handed, counting how often it was asked.</summary>
    public Func<ExecutorHandle> Factory() => () =>
    {
        log.Add("factory:executor");
        return new ExecutorHandle(this, this, this, this);
    };
}
