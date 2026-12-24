using ISCSI.Server;
using SCSI;

namespace Vpl.Adapters.Iscsi;

/// <summary>What Windows logs in to: the device, admitting one session at a time.</summary>
/// <remarks>
/// ONE SESSION PER DEVICE (ADR-28). Not authentication - D30 settled that the target authenticates nobody,
/// because the library has no CHAP and adding it would mean forking. This closes the likeliest case instead:
/// the tool logs in straight away, so for almost the whole life of the device a session already exists, and
/// a comer who learned the target name from discovery is turned away. Discovery DOES hand out that name -
/// measured 2026-08-29.
/// </remarks>
internal static class DeviceFront
{
    /// <param name="targetName">The name to log in with.</param>
    /// <param name="device">What is behind it.</param>
    public static ISCSITarget For(string targetName, SCSITargetInterface device)
    {
        var target = new ISCSITarget(targetName, device);
        var admission = new DeviceAdmission();
        target.OnAuthorizationRequest += (_, e) => e.Accept = admission.Admit(e.ISID);
        target.OnSessionTermination += (_, e) => admission.Release(e.ISID);
        return target;
    }
}
