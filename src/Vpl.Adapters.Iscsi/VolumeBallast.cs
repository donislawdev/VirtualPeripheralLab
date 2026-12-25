using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Keeps this run's volume as full as no-space asked, and gives the space back - ADR-65.</summary>
/// <remarks>
/// One per attempt to create a device. How the ballast is laid is <see cref="NoSpaceBallast"/>'s. Two
/// threads meet here: the one that arms the fault lays it, and the run's own gives it back.
/// </remarks>
/// <param name="drive">This run's disk at the moment of asking, so that nothing acts on one already let go of.</param>
[SupportedOSPlatform("windows")]
internal sealed class VolumeBallast(Func<OurDrive> drive)
{
    /// <summary>Guards the ballast and the free space read with it - two threads touch them.</summary>
    private readonly Lock _gate = new();

    /// <summary>The ballast held while no-space is armed, or null.</summary>
    private NoSpaceBallast? _ballast;

    /// <summary>Set once the ballast was given back, so that one laid afterwards is not kept.</summary>
    private bool _givenBack;

    /// <summary>The volume the ballast sits on, so that its deletion can be flushed there.</summary>
    private string? _volume;

    private long? _freeBytes;

    /// <summary>Whether the file still sits on a medium that was pulled out before it could be deleted.</summary>
    private bool _leftOnTheMedium;

    /// <summary>The free space read back once no-space was armed, or null when it never was.</summary>
    /// <remarks>
    /// Kept after the ballast is given back, because it is read after the evidence closed, and by
    /// `device create` after the teardown began.
    /// </remarks>
    public long? FreeBytes
    {
        get
        {
            lock (_gate)
            {
                return _freeBytes;
            }
        }
    }

    /// <summary>Lets go of the ballast of a device that was pulled out while it was full.</summary>
    /// <remarks>
    /// Closing the file is what deletes it, and the volume it was on is gone, so the file stays on the medium and
    /// comes back with it. It is remembered here, because only a file this device laid may be deleted by its name.
    /// </remarks>
    public void LeaveOnTheMedium()
    {
        lock (_gate)
        {
            _leftOnTheMedium |= _ballast is not null;
        }

        GiveBack();
    }

    /// <summary>Gives the space back, the one left on the medium included, and is ready to be laid again.</summary>
    /// <remarks>For a session, where the device goes on after the fault. No switch may still be in flight.</remarks>
    /// <param name="volume">This device's volume as it is now, or null when it has none.</param>
    public void PutRight(string? volume)
    {
        GiveBack();

        lock (_gate)
        {
            if (_leftOnTheMedium && volume is not null && NoSpaceBallast.DeleteLeftBehind(volume))
            {
                _ = WindowsVolume.Flush(volume, drive().Serial);
                _leftOnTheMedium = false;
            }

            _givenBack = false;
            _freeBytes = null;
        }
    }

    /// <summary>
    /// Takes the volume's free space down to what the scenario asked for, and reads it back.
    /// </summary>
    /// <remarks>
    /// 🔴 ON THIS RUN'S VOLUME AND NO OTHER - inviolable rule 17. The volume is found by this run's
    /// disk number AND its serial, asked of the volume's own handle (W16), never by a letter: a
    /// letter can belong to another disk by now, and a ballast on somebody else's volume would
    /// fill their disk.
    ///
    /// Made on the deferred arming thread, or on the run's thread before the device is handed
    /// over when the step is due at load - never on the hot path, because laying the ballast
    /// writes to this very device (ADR-65 point 3).
    ///
    /// ⚠️ THE EVIDENCE MAY HAVE CLOSED WHILE THE BALLAST WAS BEING LAID. Then nothing is kept: the
    /// ballast is closed at once and no free space is recorded, and the switch that would have
    /// completed finds the schedule stopped - the step reached its threshold and did not switch,
    /// which is what happened before the evidence closed (ADR-59).
    /// </remarks>
    public InjectOutcome Lay(long wantedFreeBytes)
    {
        OurDrive ours = drive();

        if (!ours.Appeared || WindowsVolume.FindPath(ours) is not { } volume)
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.VolumeToFillNotFound);
        }

        BallastLaying laid = NoSpaceBallast.Lay(volume, wantedFreeBytes);

        if (!laid.Succeeded)
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.VolumeCouldNotBeFilled);
        }

        lock (_gate)
        {
            if (!_givenBack)
            {
                _ballast = laid.Ballast;
                _volume = volume;
                _freeBytes = laid.FreeBytes;
                return InjectOutcome.Success();
            }
        }

        if (laid.Ballast is { } late)
        {
            // Given straight back, and flushed for the reason GiveBack gives.
            late.Dispose();
            _ = WindowsVolume.Flush(volume, drive().Serial);
        }

        return InjectOutcome.Success();
    }

    /// <summary>Gives the volume's space back, once, and refuses any ballast laid after it.</summary>
    /// <remarks>
    /// Called when the evidence closes and again in the teardown before the volume is dismounted,
    /// where the second call finds nothing. Closing the handle deletes the ballast (delete on close), so
    /// there is no separate delete to forget.
    /// </remarks>
    public void GiveBack()
    {
        NoSpaceBallast? ballast;
        string? volume;

        lock (_gate)
        {
            _givenBack = true;
            ballast = _ballast;
            volume = _volume;
            _ballast = null;
            _volume = null;
        }

        if (ballast is null)
        {
            return;
        }

        ballast.Dispose();

        // 🔴 THE DELETION'S METADATA GOES TO THE DEVICE NOW, NOT WHEN THE LAZY WRITER GETS TO IT -
        // measured 2026-12-01 on NTFS. Left to the cache, it kept the volume busy for the System
        // process through the dismount, the volume vetoed the device's removal and the release failed
        // in two runs out of three (WindowsVolume.Flush). A failed flush is not a sentence of
        // its own: the release that follows verifies whether the device went away, and that check
        // tells the truth either way.
        if (volume is not null)
        {
            _ = WindowsVolume.Flush(volume, drive().Serial);
        }
    }
}
