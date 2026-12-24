namespace Vpl.Core.Devices;

/// <summary>What the system said, asked back, about the faults that are a state rather than an event.</summary>
/// <remarks>
/// 🔴 THREE FAULTS MOVE NO COUNTER ON THE DEVICE, HOWEVER HARD AN APPLICATION PUSHES, and this is the only
/// evidence they leave. Under write-protect Windows turns a write away before any command leaves the
/// machine - measured, twelve writes before arming and twelve after. Under no-space the file system does
/// (ADR-65). After abrupt-disconnect there is no device to count anything (ADR-76).
///
/// 🔴 READ BACK, NEVER REMEMBERED AND NEVER COMPUTED. Arming asks for something and gets a return code, and
/// a report resting on that would describe the tool's own intention - the shape of defect this project
/// already paid for, where a release said it had succeeded without asking. These are what the system
/// answered afterwards.
///
/// The default is the honest answer when no such fault was armed: an ordinary medium is not protected,
/// nobody read its free space, and its disk is there.
/// </remarks>
/// <param name="MediumReadOnly">Whether the system holds the medium read only. The report's mediumReportedProtected.</param>
/// <param name="FreeBytes">
/// The free space on the volume once no-space was armed, or null when it never was. The report's
/// faultFreeBytes. Null is "not armed", never "zero bytes free".
/// </param>
/// <param name="DiskGone">
/// Whether the system no longer showed this device's disk once abrupt-disconnect was due. The report's
/// deviceReportedGone.
/// </param>
public readonly record struct FaultStateReading(
    bool MediumReadOnly = false, long? FreeBytes = null, bool DiskGone = false);
