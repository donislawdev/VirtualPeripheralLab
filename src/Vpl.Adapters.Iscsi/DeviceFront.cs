using ISCSI.Server;

namespace Vpl.Adapters.Iscsi;

/// <summary>What Windows logs in to: the device, admitting one session at a time.</summary>
/// <remarks>
/// ONE SESSION PER DEVICE (ADR-28). Not authentication - D30 settled that the target authenticates nobody,
/// because the library has no CHAP and adding it would mean forking. This closes the likeliest case instead:
/// the tool logs in straight away, so for almost the whole life of the device a session already exists, and
/// a comer who learned the target name from discovery is turned away. Discovery DOES hand out that name -
/// measured 2026-08-29.
/// </remarks>
/// <param name="targetName">The name to log in with.</param>
/// <param name="device">What is behind it.</param>
internal sealed class DeviceFront(string targetName, VplScsiTarget device)
{
    private PullableTarget? _last;

    /// <summary>A new way in to the same device, which closes the one before it.</summary>
    /// <remarks>
    /// A server that is made again (<see cref="DeviceServer"/>) needs all of it new. The library carries
    /// commands out on one thread per target, and a failure on that thread ends it for good. The admission is
    /// new because the old server may never say that its session ended. And the old way in is closed because
    /// commands may still wait there: Windows sends them again, and one written late would undo what Windows
    /// has written since.
    ///
    /// 🔴 THE HANDLERS HOLD THE ADMISSION ITSELF, NEVER A FIELD. A field would be read at the moment the event
    /// arrives, on one of the library's threads. Logging a session out is a step of putting the device down,
    /// so a session does end in that window.
    /// </remarks>
    public ISCSITarget Open()
    {
        _last?.Close();
        _last = new PullableTarget(device, device.Presence);

        var target = new ISCSITarget(targetName, _last);
        var admission = new DeviceAdmission();
        target.OnAuthorizationRequest += (_, e) => e.Accept = admission.Admit(e.ISID);
        target.OnSessionTermination += (_, e) => admission.Release(e.ISID);
        return target;
    }
}
