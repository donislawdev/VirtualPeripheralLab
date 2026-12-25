using Vpl.Core.Devices;

namespace Vpl.Core.Sessions;

/// <summary>The device a manual session makes when nobody described another one.</summary>
public static class SessionDevice
{
    /// <summary>
    /// A USB stick of 512 MB. Smaller ones are full before a person who watches a copy has reached the button, and
    /// a fixed disk is encrypted by Windows as soon as it appears (OBS-73), which writes to it before anybody does.
    /// </summary>
    public static DeviceProperties Usual { get; } = new()
    {
        SizeBytes = 512L * 1024 * 1024,
        SectorSize = SectorSizeKind.Native512,
        FileSystem = "exFAT",
        VolumeLabel = "VPL",
        Removable = true,
        DriveLetter = RequestedDriveLetter.Auto,
    };
}
