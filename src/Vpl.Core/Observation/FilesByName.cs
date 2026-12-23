namespace Vpl.Core.Observation;

/// <summary>The record of every file seen on our volume, each under the name it has now.</summary>
internal sealed class FilesByName(FlushLog volumeFlushes)
{
    private readonly Dictionary<string, FileRecord> files = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<FileRecord> All => files.Values;

    /// <summary>The record of the file with this name, a new one when it was not seen before.</summary>
    public FileRecord At(string devicePath)
    {
        string path = Normalised(devicePath);

        if (!files.TryGetValue(path, out FileRecord? file))
        {
            file = new FileRecord(path, volumeFlushes);
            files[path] = file;
        }

        return file;
    }

    /// <summary>Gives a file or a folder its new name. The old one is null when the monitor never saw it.</summary>
    /// <remarks>
    /// The history follows the file to its new name, so a program that writes to a temporary file
    /// and renames it over the real one is reported under the name a person will look for. A rename
    /// onto an existing file adds the two histories together, since the old file is gone - all but
    /// what was left unflushed, because the bytes of the old file are gone with it.
    ///
    /// Renaming a folder gives every file inside it another name, and the system reports the folder alone.
    /// ⚠️ Files inside are what makes it a folder here, not only how it was opened: a program that renames
    /// one need not say it opens a folder, and one opened before the monitor started was never seen.
    /// </remarks>
    /// <returns>The record under its new name.</returns>
    public FileRecord Rename(string? fromDevicePath, string toDevicePath, out bool folder)
    {
        string to = Normalised(toDevicePath);
        folder = false;

        if (fromDevicePath is null)
        {
            return OfUnknownContent(to);
        }

        string from = Normalised(fromDevicePath);
        FileRecord[] within = [.. files.Values.Where(file => IsInside(file.Path, from))];

        foreach (FileRecord file in within)
        {
            files.Remove(file.Path);
            PutAt(file, to + file.Path[from.Length..]);
        }

        FileRecord renamed = files.Remove(from, out FileRecord? moved) ? PutAt(moved, to) : OfUnknownContent(to);
        renamed.Folder |= within.Length > 0;
        folder = renamed.Folder;
        return renamed;
    }

    /// <summary>The files somebody else was seen writing and none of these processes was.</summary>
    public HashSet<string> OfOthers(HashSet<long> members) =>
        files.Values.Where(file => file.OnlyOthersWrote(members))
            .Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a file lies in this folder, at any depth.</summary>
    /// <remarks>The separator first: most files fail on it, and this runs over all of them on every rename.</remarks>
    private static bool IsInside(string path, string folder) =>
        path.Length > folder.Length && path[folder.Length] == '\\'
        && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

    /// <summary>A file that got its name from one the monitor never saw, so what it holds is not known.</summary>
    private FileRecord OfUnknownContent(string path)
    {
        FileRecord file = At(path);
        file.ForgetContent();
        return file;
    }

    /// <summary>Keeps a record under another name, together with whatever was kept there.</summary>
    private FileRecord PutAt(FileRecord moved, string path)
    {
        if (files.TryGetValue(path, out FileRecord? existing))
        {
            existing.Absorb(moved);
            existing.Deleted = moved.Deleted;
            return existing;
        }

        moved.Path = path;
        files[path] = moved;
        return moved;
    }

    /// <summary>A path from the root of our volume, as the report writes it.</summary>
    private static string Normalised(string devicePath)
    {
        string trimmed = devicePath.Trim('\\');
        return trimmed.Length == 0 ? "\\" : trimmed;
    }
}
