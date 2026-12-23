using Vpl.Core.Devices;

namespace Vpl.Application.Runs;

/// <summary>Where Windows put the device, which is what the application was pointed at.</summary>
/// <param name="DriveLetter">Its drive letter, or null when it has none.</param>
/// <param name="MountPath">The folder it is mounted in, or null when it is mounted in none.</param>
internal readonly record struct DevicePlace(char? DriveLetter, string? MountPath)
{
    /// <summary>Reads both back from the partition, so only while the device is there.</summary>
    public static DevicePlace ReadFrom(IDeviceReadings readings) =>
        new(readings.AssignedDriveLetter, readings.MountPath);
}
