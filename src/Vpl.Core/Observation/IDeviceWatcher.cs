namespace Vpl.Core.Observation;

/// <summary>Tells a manual session who uses its device. Carried out by the adapter that listens to Windows.</summary>
public interface IDeviceWatcher
{
    /// <summary>Begins, beside the caller, whatever a start would otherwise wait for. Returns at once.</summary>
    void Prepare();

    /// <summary>Starts watching. Never throws: a watch that could not start says so when it is read.</summary>
    /// <param name="volumeDeviceName">The kernel's name of our volume, or null when the device has none.</param>
    IDeviceWatch Watch(string? volumeDeviceName);
}

/// <summary>One watch, from its start until it is disposed.</summary>
public interface IDeviceWatch : IDisposable
{
    /// <summary>Goes on with the same device under another name. Windows gives the volume a new one each time it is plugged in.</summary>
    /// <param name="volumeDeviceName">The new name, or null when there is none.</param>
    void Follow(string? volumeDeviceName);

    /// <summary>What is known so far. Up to two seconds behind, and cheap enough to ask several times a second.</summary>
    DeviceUseReading Read();

    /// <summary>Waits, usually a quarter of a second, until everything that has happened until now is known.</summary>
    void CatchUp();

    /// <summary>The files programs wrote to and nobody deleted, as far as is known.</summary>
    /// <remarks>Null when something was not heard, because then a deleted file could be among them.</remarks>
    IReadOnlyList<string>? FilesThatShouldBeThere();

    /// <summary>These files are known to be gone.</summary>
    /// <param name="gone">Their paths, as this gave them.</param>
    void Forget(IReadOnlyCollection<string> gone);
}
