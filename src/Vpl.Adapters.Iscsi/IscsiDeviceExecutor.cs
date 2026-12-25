using System.Runtime.Versioning;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Creates virtual devices as an iSCSI target in user mode, attached through the
/// initiator Windows already ships.
/// </summary>
/// <remarks>
/// The mechanism chosen by measurement rather than preference - ADR-9 variant 5 and
/// ADR-10. It is the only measured mechanism that delivers removable media, sector
/// level faults and a real file system, and it installs nothing and writes no driver.
///
/// What this type carries is the port: which device is held, and what may be asked of it.
/// Creating a device and taking it down is <see cref="IscsiDevice"/>'s.
///
/// WHAT IT BUILDS: a device with a partition table, a file system when the scenario
/// names one, and the faults <see cref="FaultArming"/> can carry out. What it does NOT build
/// is content.
///
/// It also READS the device back, bypassing the system cache, because silent-corruption
/// succeeds at every operation and can only be proven by comparing what
/// comes back with what went in.
///
/// Writing to the device is not optional, for a reason that took a probe run to find:
/// a device nobody wrote to appears to Windows as a disk that already carries a
/// layout.
///
/// Windows only, declared on the type rather than the assembly. The pure half of
/// this adapter - the bytes a device answers with - is platform neutral and its
/// tests depend on staying that way.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class IscsiDeviceExecutor : IDeviceExecutor, IDeviceReadings, IReconnectCheck, IDisposable
{
    /// <summary>ERROR_ACCESS_DENIED, which .NET throws as a type of its own instead of carrying the number.</summary>
    private const int AccessDeniedError = 5;

    /// <summary>The device of the latest attempt. Before the first one, a device nobody asked for anything.</summary>
    private IscsiDevice _device = new();

    /// <summary>An executor that holds nothing yet.</summary>
    public IscsiDeviceExecutor() => ByHand = new ControlByHand(() => _device);

    /// <summary>What a manual session changes the device through - ADR-78.</summary>
    public IManualControl ByHand { get; }

    public CreateOutcome Create(DeviceProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        // 🔴 ASKED FIRST OF ALL, BECAUSE THE ANSWER DECIDES WHETHER ANY OF THE REST MAY
        // RUN AT ALL. Without it a second call overwrote the server, the disk and the
        // target of the first one, leaving the earlier server running with nothing
        // holding a reference to it - a device attached that nothing could release.
        //
        // ⚠️ IT IS REACHABLE AND WAS NOT THEORETICAL. The create screen keeps one
        // executor and reuses it, so a failed attempt followed by a second press of the
        // button went straight down this path. The second attempt then failed with "the
        // port is already in use", which was true and maximally misleading: the port was
        // held by the first attempt of the same window.
        if (_device.Target is not null)
        {
            return CreateOutcome.Failed(AdapterMessageKeys.ExecutorAlreadyHolds, ExitCode.Runtime);
        }

        _device = new IscsiDevice();
        return _device.Create(properties);
    }

    /// <summary>Whether this process holds the rights creating a device needs.</summary>
    /// <remarks>
    /// The very question creating asks first, public so that a screen can say so before anybody
    /// presses Run - from the same check that would refuse the creation, never from a second one
    /// that could disagree with it.
    /// </remarks>
    public static bool HasCreationRights() => CreationRights.Held();

    public WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data) =>
        OnOurDevice(
            target,
            drive =>
            {
                PhysicalDrive.Write(drive, offset, data.ToArray());
                return WriteOutcome.Success();
            },
            AdapterMessageKeys.WriteFailed,
            WriteOutcome.Failed);

    /// <summary>Acts on this run's device, or answers why that was not possible.</summary>
    /// <param name="target">The device the caller means.</param>
    /// <param name="act">What to do with it, given its disk.</param>
    /// <param name="refusedKey">The sentence for a device that refused the operation.</param>
    /// <param name="failed">Builds the answer from the system's error code, the sentence and the exit code.</param>
    private T OnOurDevice<T>(DeviceId target, Func<OurDrive, T> act, string refusedKey, Func<int, string, ExitCode, T> failed)
    {
        if (!_device.Drive.Appeared || !string.Equals(target.Value, _device.Serial, StringComparison.Ordinal))
        {
            // Not ours. The guard above should already have refused, and this says so
            // again rather than acting on a guess.
            return failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }

        try
        {
            return act(_device.Drive);
        }
        catch (NotOurDriveException)
        {
            // The number no longer holds our device, so this is the refusal above arriving
            // late rather than an operation our device turned down - W16.
            return failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }
        catch (IOException exception)
        {
            return failed(exception.HResult & 0xFFFF, refusedKey, ExitCode.Io);
        }
        catch (UnauthorizedAccessException)
        {
            return failed(AccessDeniedError, refusedKey, ExitCode.Io);
        }
    }

    /// <summary>How many operations the injected fault has actually refused.</summary>
    /// <remarks>
    /// Zero until a fault is armed AND something asks the device to do the thing it
    /// refuses. That gap is the point: a run may only report a fault as injected on
    /// the strength of this number, never on the strength of having armed one.
    /// </remarks>
    public long RefusedOperations => _device.Target?.RefusedOperations ?? 0;

    /// <inheritdoc/>
    /// <remarks>
    /// 🔴 READ IT BEFORE RELEASING, like every other number this executor carries. The
    /// release tears the target down and this then answers zero, which is the same
    /// answer as "the application never touched the device" - the one reading a report
    /// must never confuse with the other.
    /// </remarks>
    public long ServedOperations => _device.Target?.ServedOperations ?? 0;

    /// <inheritdoc/>
    public long AlteredBytes => _device.Target?.AlteredBytes ?? 0;

    /// <inheritdoc />
    public long DelayedOperations => _device.Target?.DelayedOperations ?? 0;

    public long FrequencyCandidates => _device.Target?.FrequencyCandidates ?? 0;

    public long FrequencyStrikes => _device.Target?.FrequencyStrikes ?? 0;

    /// <inheritdoc />
    public long UnflushedBytes => _device.Target?.UnflushedBytes ?? 0;

    /// <inheritdoc />
    public long FlushedBytes => _device.Target?.FlushedBytes ?? 0;

    /// <inheritdoc />
    public long FlushRequests => _device.Target?.FlushRequests ?? 0;

    /// <summary>The drive letter this device really got, or null when it has none.</summary>
    /// <remarks>
    /// Read from the partition after the assignment rather than remembered from the
    /// request. With "auto" nobody knows the answer in advance, and with a named letter
    /// the assignment can have failed - so echoing the request would put the wrong value
    /// in the one field an application is going to be pointed at.
    ///
    /// 🔴 READ IT BEFORE RELEASING, like every other fact this executor carries. The
    /// release tears the partition down and this then answers null, which is the same
    /// answer as "no letter was ever assigned".
    /// </remarks>
    public char? AssignedDriveLetter =>
        _device.Drive is { Appeared: true } drive ? WindowsStorage.ReadDriveLetter(drive) : null;

    /// <inheritdoc/>
    /// <remarks>Read back from the partition, never echoed from the profile: the mount can have failed.</remarks>
    public string? MountPath => _device.Folder.ReadBack(_device.Drive);

    /// <inheritdoc/>
    public uint? LastDriveLetterStatus => _device.Letter.LastStatus;

    /// <inheritdoc/>
    public uint? LastDriveLetterRemovalStatus => _device.Letter.LastRemovalStatus;

    /// <inheritdoc/>
    /// <remarks>Found the way every other reading of the volume is, by disk number and this run's serial (W16).</remarks>
    public string? VolumeDeviceName =>
        _device.Volume is { } volume ? WindowsVolume.DeviceNameOf(volume) : null;

    /// <inheritdoc />
    /// <remarks>
    /// Asked of the partition table code, which is the one place that knows what this tool
    /// declared - the reading port only carries the question to it.
    /// </remarks>
    public bool? LayoutAdopted(DeviceProperties planned) =>
        PartitionTableBytes.LayoutAdopted(planned, ObservedLayout);

    /// <inheritdoc />
    /// <remarks>Named after the technology here and after the role on the port.</remarks>
    string IDeviceReadings.CreationTranscript => _device.Transcript;

    /// <inheritdoc />
    public long MediumBytesWritten => _device.Target?.MediumBytesWritten ?? 0;

    /// <inheritdoc />
    public IReadOnlyList<long> FaultFiredAtBytes => _device.Target?.FiredAtBytes ?? [];

    /// <inheritdoc />
    /// <remarks>
    /// The schedule's record and the counters come from one lock in the switchboard. The two
    /// facts kept here - whether the system holds the medium read only, and what stopped a
    /// deferred switch - are read right after it, once.
    ///
    /// ⚠️ A SYSTEM CALL STILL IN FLIGHT WHEN THE EVIDENCE CLOSES IS NOT WAITED FOR, with one exception
    /// that <see cref="FaultArming.WaitForTheRemoval"/> explains. It may come
    /// back later and set either fact, but its switch can no longer complete - the schedule is
    /// stopped - so the record says that step reached its threshold and did not switch, which is
    /// what happened before the evidence closed. Waiting instead would make the moment the
    /// evidence closes depend on how long that call takes - the machine's speed again (D24).
    /// </remarks>
    public ClosedEvidence CloseEvidence()
    {
        if (_device.Target is not { } target)
        {
            return ClosedEvidence.Nothing;
        }

        FaultArming.WaitForTheRemoval(target);
        SwitchboardRecord record = target.CloseSchedule();

        var evidence = new ClosedEvidence(
            record.Counters,
            record.MediumBytesWritten,
            record.FiredAtBytes,
            record.CountersAtSwitch,
            FaultState,
            DeferredArmingProblem)
        {
            FiredAt = [.. record.FiredAtTicks.Select(ticks => ticks < 0 ? (RunInstant?)null : new RunInstant(ticks))],
        };

        // 🔴 THE BALLAST GOES WITH THE EVIDENCE - ADR-65 point 4. The period of no-space ends where
        // every fault's period ends (ADR-59), and the space goes back now, while the volume is
        // still mounted and well before it is dismounted - an open handle on it at that moment is
        // how a volume refuses to let its device go (OBS-107). Its deletion writes to the device,
        // after the record above was taken, so none of it reaches the report.
        _device.Ballast.GiveBack();

        return evidence;
    }

    public InjectOutcome ArmSchedule(DeviceId target, FaultSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        // Nothing to arm is reported rather than treated as a harmless no-op, because
        // a run that silently skipped the injection would go on to say no fault was
        // injected without ever saying it never tried.
        return _device.Target is { } held
            ? _device.Arming.ArmSchedule(held, schedule)
            : InjectOutcome.NotSupported(AdapterMessageKeys.NoDeviceToFault);
    }

    /// <inheritdoc />
    public string? DeferredArmingProblem => _device.Arming.DeferredArmingProblem;

    /// <inheritdoc />
    public FaultStateReading FaultState => new(
        _device.Arming.MediumReportedProtected, _device.Ballast.FreeBytes, _device.Arming.DeviceReportedGone);

    /// <summary>Reads bytes back from the device, bypassing the system cache.</summary>
    /// <remarks>
    /// 🔴 THE ROUTE IS STATED WHERE THE FLAG IS SET, never assumed by the caller. This
    /// method can claim DeviceDirect because the handle underneath it carries
    /// FILE_FLAG_NO_BUFFERING - if that ever changes, the claim has to change in the
    /// same edit, which is the only reason it is safe to make at all.
    /// </remarks>
    public ReadOutcome Read(DeviceId target, long offset, int length) =>
        OnOurDevice(
            target,
            drive => ReadOutcome.Success(
                PhysicalDrive.Read(drive, offset, length), ReadPath.DeviceDirect),
            AdapterMessageKeys.ReadFailed,
            ReadOutcome.Failed);

    /// <summary>Sends a flush request to the device the same way an application's Flush does.</summary>
    /// <remarks>
    /// A fresh handle rather than the one the write used, because the write's handle is
    /// gone by the time a proof asks for this - and measured 2026-09-22, a
    /// FlushFileBuffers on a freshly opened handle to the physical drive reached the
    /// device as SYNCHRONIZE CACHE just as the writing handle's did, 4214 ms into the
    /// arm. It does so only on a device that advertises a write cache, which is why the
    /// plan carries that bit.
    /// </remarks>
    public FlushOutcome Flush(DeviceId target) =>
        OnOurDevice(
            target,
            drive =>
            {
                PhysicalDrive.Flush(drive);
                return FlushOutcome.Success();
            },
            AdapterMessageKeys.FlushFailed,
            FlushOutcome.Failed);

    /// <inheritdoc/>
    public ReadOutcome ReadAfterLoss(DeviceId target, long offset, int length)
    {
        if (string.Equals(target.Value, _device.Serial, StringComparison.Ordinal))
        {
            _device.Target?.Disarm();
            _device.Disk?.LoseWhatWasGivenUp();
        }

        // A device this executor does not hold is refused here, with the sentence every read has for it.
        return Read(target, offset, length);
    }

    /// <inheritdoc/>
    public ReconnectReading Check(DeviceId target, CancellationToken stop) =>
        string.Equals(target.Value, _device.Serial, StringComparison.Ordinal)
            ? ReconnectCheck.Of(_device, stop)
            : throw new InvalidOperationException("The check was asked about a device this executor does not hold.");

    /// <inheritdoc/>
    public long MediumBytesRead => _device.Disk?.BytesRead ?? 0;

    public ReleaseOutcome Release(DeviceId target) =>
        string.Equals(target.Value, _device.Serial, StringComparison.Ordinal)
            ? _device.Release()
            : ReleaseOutcome.Failed(AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);

    public void Dispose() => _device.Dispose();

    /// <inheritdoc />
    public long HighestSectorWritten => _device.Disk?.HighestSectorWritten ?? -1;

    /// <inheritdoc />
    public MediumDivergence? MediumDivergence => _device.Divergence;

    /// <inheritdoc />
    /// <remarks>Read from the volume rather than copied from the request, so it can differ from it.</remarks>
    public string? CreatedFileSystem => _device.CreatedFileSystem;

    /// <inheritdoc />
    public Exception? CreationFailure => _device.CreationFailure;

    /// <inheritdoc />
    public ObservedLayout ObservedLayout => _device.ObservedLayout;
}
