namespace Vpl.Adapters.Observation;

/// <summary>The names of the files on our volume, by the addresses the kernel's events call them by.</summary>
/// <remarks>
/// 🔴 A NAME FROM ANOTHER VOLUME IS NEVER KEPT - threat model 8.4. It is compared where it lies in
/// the event and dropped, so this holds names from our volume only, and its memory grows with the
/// files on the device rather than with the machine.
/// </remarks>
internal sealed class VolumeNames
{
    /// <summary>FILE_DELETE_ON_CLOSE: how most programs keep a temporary file.</summary>
    private const uint DeleteOnClose = 0x1000;

    /// <summary>The kernel's name of our volume, or null when the device has none.</summary>
    /// <remarks>Volatile, because a manual session changes it while the events are being read.</remarks>
    private volatile string? volume;

    /// <summary>Open files, by file object, from create to close.</summary>
    private readonly Dictionary<ulong, string> byObject = [];

    /// <summary>Files, by file key, from the name's creation to its deletion.</summary>
    private readonly Dictionary<ulong, string> byKey = [];

    /// <summary>Open files that go when they are closed. Only their open says so, and no event of a deletion follows.</summary>
    private readonly HashSet<ulong> deletedOnClose = [];

    /// <summary>Starts with no file seen yet.</summary>
    /// <param name="volumeDeviceName">The kernel's name of our volume, without a trailing separator, or null.</param>
    public VolumeNames(string? volumeDeviceName) => Follow(volumeDeviceName);

    /// <summary>Our volume has another name from now on. Files opened under the one before keep theirs.</summary>
    /// <param name="volumeDeviceName">The new name, or null when there is none.</param>
    public void Follow(string? volumeDeviceName) =>
        volume = string.IsNullOrEmpty(volumeDeviceName) ? null : volumeDeviceName.TrimEnd('\\');

    /// <summary>The path on our volume, from its root with the leading separator, or null for any other place.</summary>
    /// <remarks>Compared where it lies, so a name from elsewhere never becomes a string.</remarks>
    public string? OnOurVolume(ReadOnlySpan<char> name)
    {
        if (volume is not { } ours
            || !name.StartsWith(ours, StringComparison.OrdinalIgnoreCase)
            || (name.Length > ours.Length && name[ours.Length] != '\\'))
        {
            return null;
        }

        return name.Length == ours.Length ? "\\" : name[ours.Length..].ToString();
    }

    /// <summary>The name of the file an operation touches, if it is on our volume and was seen.</summary>
    /// <remarks>
    /// By the file object first, the handle the application holds. By the file key when the
    /// system writes from its cache with an object of its own (M1). A key learns its name from an
    /// object that has one, so a later write of the system finds it.
    /// </remarks>
    public string? Of(scoped in KernelRecord record)
    {
        if (record.FileObject != 0 && byObject.TryGetValue(record.FileObject, out string? name))
        {
            if (record.FileKey != 0)
            {
                byKey.TryAdd(record.FileKey, name);
            }

            return name;
        }

        return record.FileKey != 0 ? byKey.GetValueOrDefault(record.FileKey) : null;
    }

    /// <summary>A file was opened under this path, or somewhere else when it is null.</summary>
    public void Opened(scoped in KernelRecord record, string? path)
    {
        Remember(byObject, record.FileObject, path);

        if (path is not null && (record.CreateOptions & DeleteOnClose) != 0)
        {
            deletedOnClose.Add(record.FileObject);
        }
        else
        {
            deletedOnClose.Remove(record.FileObject);
        }
    }

    /// <summary>The last handle to a file object is closed.</summary>
    /// <returns>The path of a file that goes with it, or null when the file stays.</returns>
    public string? GoneWith(scoped in KernelRecord record) =>
        deletedOnClose.Remove(record.FileObject) ? Of(record) : null;

    /// <summary>The system let go of a file object, whose address now belongs to nobody.</summary>
    public void Closed(ulong fileObject) => byObject.Remove(fileObject);

    /// <summary>The system gave a file key a name.</summary>
    public void Named(scoped in KernelRecord record) => Remember(byKey, record.FileKey, OnOurVolume(record.Name));

    /// <summary>The system took a file key's name away.</summary>
    public void Unnamed(ulong fileKey) => byKey.Remove(fileKey);

    /// <summary>A file or a folder got another name.</summary>
    /// <returns>The name it had, or null when it was never seen on our volume.</returns>
    public string? Renamed(ulong fileObject, ulong fileKey, string? to)
    {
        string? from = fileObject != 0 ? byObject.GetValueOrDefault(fileObject) : null;

        Remember(byObject, fileObject, to);
        Remember(byKey, fileKey, to);
        return from;
    }

    /// <summary>A folder got another name, and so did everything in it.</summary>
    /// <remarks>A file closed inside the folder still has what it wrote on its way to the device.</remarks>
    public void FolderRenamed(string from, string to)
    {
        Follow(byObject, from, to);
        Follow(byKey, from, to);
    }

    /// <summary>What this path is called once a folder was renamed, or null when it does not lie in it.</summary>
    public static string? Inside(string? path, string from, string to) =>
        path is not null && path.StartsWith(from + '\\', StringComparison.OrdinalIgnoreCase) ? to + path[from.Length..] : null;

    private static void Follow(Dictionary<ulong, string> names, string from, string to)
    {
        foreach ((ulong address, string path) in names.ToArray())
        {
            if (Inside(path, from, to) is { } now)
            {
                names[address] = now;
            }
        }
    }

    /// <summary>Keeps a name for an address, or forgets the address when the new name is not ours.</summary>
    /// <remarks>Forgetting matters as much as keeping: the address now belongs to another file.</remarks>
    private static void Remember(Dictionary<ulong, string> names, ulong address, string? path)
    {
        if (address == 0)
        {
            return;
        }

        if (path is null)
        {
            names.Remove(address);
        }
        else
        {
            names[address] = path;
        }
    }
}
