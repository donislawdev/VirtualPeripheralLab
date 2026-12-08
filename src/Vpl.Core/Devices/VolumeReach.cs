namespace Vpl.Core.Devices;

/// <summary>Whether a program that saves files can find the device at all.</summary>
/// <remarks>
/// 🔴 A DEVICE THAT IS PERFECTLY FINE CAN STILL BE ONE NO SUCH PROGRAM EVER TOUCHES. A scenario
/// with no file system gets a device without a volume, and so without a drive letter: an
/// application under test saving files carries on working somewhere else, and the run looks as if
/// the application coped with every fault (found by the owner trying every scenario, 2026-12-01).
/// The same happens to a volume nobody gave a letter or a folder. Both are legal devices - a
/// program that writes to the disk directly is a real target - so this is said, never refused.
///
/// DERIVED FROM WHAT WAS ASKED, NOT FROM WHAT WINDOWS DID. It is a forecast made before the device
/// exists. Where the device really stands is read from its partition once the run holds it.
/// </remarks>
public enum VolumeReach
{
    /// <summary>No file system, or RAW: no volume, so no drive letter and no folder either.</summary>
    NoVolume,

    /// <summary>A volume with neither a drive letter nor a folder to find it by.</summary>
    NoPath,

    /// <summary>A volume with a drive letter, a folder, or both.</summary>
    ByPath,
}
